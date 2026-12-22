import AppKit
import PomoCatCore
import QuartzCore

private final class CatPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

private final class CatView: NSView {
    var onDoubleClick: () -> Void = {}
    var onPointer: () -> Void = {}

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    /// Called with where the button went down and where the pointer is now, in screen points.
    var onDrag: (CGPoint, CGPoint) -> Void = { _, _ in }
    var onRelease: () -> Void = {}
    /// Where a press on him started, as opposed to something being dragged past.
    var pressedAt: CGPoint?

    override func mouseDown(with event: NSEvent) {
        pressedAt = onScreen(event)
        if event.clickCount == 2 { onDoubleClick() }
    }
    override func mouseDragged(with event: NSEvent) { if let pressedAt { onDrag(pressedAt, onScreen(event)) } }
    override func mouseUp(with event: NSEvent) {
        if let pressedAt { onDrag(pressedAt, onScreen(event)) }
        onRelease()
        onPointer()
    }
    private func onScreen(_ event: NSEvent) -> CGPoint { window?.convertPoint(toScreen: event.locationInWindow) ?? .zero }
    override func mouseMoved(with event: NSEvent) { onPointer() }
    override func mouseExited(with event: NSEvent) { onPointer() }

    override func updateTrackingAreas() {
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.activeAlways, .mouseMoved, .mouseEnteredAndExited], owner: self))
        super.updateTrackingAreas()
    }
}

/// The cat on screen: draws what `CatBrain` decides, and wakes up only when the next frame is due.
///
/// The window covers his whole area and stays put; only a small layer moves inside it. Moving a window
/// makes macOS do about ten times more work per step. Clicks pass through except over his visible pixels.
final class CatWindow: NSObject {
    var onDoubleClick: () -> Void = {}
    /// Where he is, for placing the timer panel beside him.
    var frame: CGRect { CGRect(origin: CGPoint(x: brain.origin.x.rounded(), y: brain.origin.y.rounded()), size: brain.size) }
    private(set) var screen: NSScreen

    private let sprites: Sprites
    private let settings: Settings
    private let panel: CatPanel
    private let view: CatView
    private let art = CALayer()
    private(set) var brain: CatBrain

    private var screenID: String
    private var pausedFor: Set<String> = []
    private var lastTick = CACurrentMediaTime()
    private var lastAreaCheck = CACurrentMediaTime()
    private var frameTimer: DispatchSourceTimer?
    private var fallLink: CADisplayLink?
    private var mouseMonitor: Any?
    private var pointerOver = false
    private var pointerLeft: CFTimeInterval?
    #if POMO_DEBUG
    private var fakeMouse: CGPoint?
    private var fakeButtons: Int?
    var pointerChecks = 0
    #endif

    init?(sprites: Sprites, settings: Settings) {
        guard let screen = Self.homeScreen(settings) else { return nil }
        self.sprites = sprites
        self.settings = settings
        self.screen = screen
        screenID = screen.stableID
        brain = CatBrain(sheet: sprites.sheet, scale: settings.catSize.scale, area: screen.catArea)

        panel = CatPanel(contentRect: brain.area,
                         styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        view = CatView(frame: CGRect(origin: .zero, size: brain.area.size))
        super.init()

        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .statusBar
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.animationBehavior = .none
        panel.ignoresMouseEvents = true

        view.wantsLayer = true
        view.setAccessibilityElement(true)
        view.setAccessibilityRole(.image)
        view.setAccessibilityLabel("PomoCat")
        art.contents = sprites.image
        art.magnificationFilter = .nearest
        art.minificationFilter = .nearest
        view.layer?.addSublayer(art)
        panel.contentView = view
        view.onDoubleClick = { [weak self] in self?.onDoubleClick() }
        view.onPointer = { [weak self] in self?.pointerMoved() }
        view.onDrag = { [weak self] in self?.dragged(from: $0, to: $1) }
        view.onRelease = { [weak self] in self?.released() }

        observeSystem()
        setPaused(settings.catHidden, for: "hidden")
        if !settings.catHidden { appear() }
    }

    // MARK: Requests

    /// Changes what he's up to, then redraws.
    func tell(_ change: (inout CatBrain) -> Void) {
        catchUp()
        change(&brain)
        draw()
        scheduleNext()
    }

    func setHidden(_ hidden: Bool) {
        guard hidden != settings.catHidden else { return }
        settings.catHidden = hidden
        if hidden {
            setPaused(true, for: "hidden")
            panel.orderOut(nil)
        } else {
            brain.dropIn(to: screen.catArea)
            setPaused(false, for: "hidden")
            appear()
        }
    }

    func setSize(_ size: CatSize) {
        settings.catSize = size
        tell { $0.setScale(size.scale) }
    }

    /// Goes to the chosen display, or adapts if the current one changed.
    func refreshDisplay() {
        guard let home = Self.homeScreen(settings) else { return }
        let moved = home.stableID != screenID
        screen = home
        screenID = home.stableID
        lastAreaCheck = CACurrentMediaTime()
        guard moved || home.catArea != brain.area else { return }
        tell { moved ? $0.dropIn(to: home.catArea) : $0.setArea(home.catArea) }
    }

    private static func homeScreen(_ settings: Settings) -> NSScreen? {
        let screens = NSScreen.screens
        let displays = screens.enumerated().map { ScreenGeometry.Display(id: $1.stableID, isMain: $0 == 0) }
        let home = ScreenGeometry.home(chosen: settings.display, displays: displays)
        return screens.first { $0.stableID == home?.id }
    }

    // MARK: Animation

    private func appear() {
        draw()
        panel.orderFrontRegardless()
    }

    private func catchUp() {
        let now = CACurrentMediaTime()
        if pausedFor.isEmpty { brain.tick(now - lastTick) }
        lastTick = now
    }

    @objc private func step() {
        if CACurrentMediaTime() - lastAreaCheck > 2 { refreshDisplay() }
        catchUp()
        pointerMoved()
        draw()
        scheduleNext()
    }

    private func scheduleNext() {
        guard pausedFor.isEmpty else { return stopTimers() }
        if brain.movesBetweenFrames {
            frameTimer?.cancel()
            frameTimer = nil
            if fallLink == nil {
                fallLink = view.displayLink(target: self, selector: #selector(step))
                fallLink?.add(to: .main, forMode: .common)
            }
            return
        }
        fallLink?.invalidate()
        fallLink = nil
        let wait = brain.timeToNextFrame
        if frameTimer == nil {
            let timer = DispatchSource.makeTimerSource(queue: .main)
            timer.setEventHandler { [weak self] in self?.step() }
            timer.activate()
            frameTimer = timer
        }
        // A little slack lets macOS bundle this wakeup with others.
        frameTimer?.schedule(deadline: .now() + wait, leeway: .milliseconds(Int(wait * 100)))
    }

    private func stopTimers() {
        frameTimer?.cancel()
        frameTimer = nil
        fallLink?.invalidate()
        fallLink = nil
        watchMouse(false)
        panel.ignoresMouseEvents = true // nothing updates it while he's paused
    }

    private func draw() {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        var part = sprites.sheet.unitRect(brain.anim, frame: brain.frame)
        part.origin.y = 1 - part.maxY // layers count from the bottom, the sheet from the top
        if art.contentsRect != part { art.contentsRect = part }
        let mirror = CATransform3DMakeScale(brain.flipped ? -1 : 1, 1, 1)
        if art.transform.m11 != mirror.m11 { art.transform = mirror }
        if panel.frame != brain.area { panel.setFrame(brain.area, display: false) }
        if art.bounds.size != brain.size { art.bounds.size = brain.size }
        let place = CGPoint(x: frame.midX - panel.frame.minX, y: frame.midY - panel.frame.minY)
        if art.position != place { art.position = place }
        CATransaction.commit()
    }

    // MARK: Pointer

    /// Lets clicks through except over his visible pixels, and tells him when he's being petted.
    /// macOS would otherwise treat his whole square as clickable.
    private func pointerMoved() {
        guard pausedFor.isEmpty else { return }
        // While something is dragged, movement isn't reported, so stay out of its way.
        if pressedButtons != 0 {
            if view.pressedAt == nil { panel.ignoresMouseEvents = true }
            return
        }
        // The button is up. Usually `mouseUp` already said so, but macOS can swallow it.
        if view.pressedAt != nil {
            if brain.isHeld { tell { $0.carry(to: pointer) } }
            released()
        }
        let mouse = pointer
        #if POMO_DEBUG
        pointerChecks += 1
        #endif
        watchMouse(frame.insetBy(dx: -250, dy: -250).contains(mouse))

        let point = CGPoint(x: (mouse.x - frame.minX) / brain.scale, y: (frame.maxY - mouse.y) / brain.scale)
        let onCat = sprites.mask.isVisible(sprites.sheet, brain.anim, frame: brain.frame, point: point, flipped: brain.flipped)
        if panel.ignoresMouseEvents == onCat { panel.ignoresMouseEvents = !onCat }

        let near = onCat || (brain.isHovering && sprites.mask.isInOutline(sprites.sheet, brain.anim, point: point, flipped: brain.flipped))
        if near {
            pointerLeft = nil
            if !pointerOver { setPointerOver(true) }
        } else if pointerOver {
            let now = CACurrentMediaTime()
            if let left = pointerLeft { if now - left > 0.15 { setPointerOver(false) } } else { pointerLeft = now }
        }
    }

    private var pointer: CGPoint {
        #if POMO_DEBUG
        if let fakeMouse { return fakeMouse }
        #endif
        return NSEvent.mouseLocation
    }

    private var pressedButtons: Int {
        #if POMO_DEBUG
        if let fakeButtons { return fakeButtons }
        #endif
        return NSEvent.pressedMouseButtons
    }

    /// A press becomes a drag once it has moved more than 4 points, so clicks still work.
    private func dragged(from start: CGPoint, to mouse: CGPoint) {
        if !brain.isHeld {
            guard hypot(mouse.x - start.x, mouse.y - start.y) > 4 else { return }
            tell { $0.pickUp(at: mouse) }
        } else {
            tell { $0.carry(to: mouse) }
        }
        NSCursor.closedHand.set()
    }

    /// The press ended, or can't be followed any longer.
    private func released() {
        view.pressedAt = nil
        guard brain.isHeld else { return }
        tell { $0.letGo() }
        NSCursor.arrow.set()
    }

    private func setPointerOver(_ over: Bool) {
        pointerOver = over
        pointerLeft = nil
        tell { $0.setPointerOver(over) }
    }

    /// Mouse movement is only followed while it's near him.
    private func watchMouse(_ on: Bool) {
        if on, mouseMonitor == nil {
            mouseMonitor = NSEvent.addGlobalMonitorForEvents(matching: .mouseMoved) { [weak self] _ in self?.pointerMoved() }
        } else if !on, let monitor = mouseMonitor {
            NSEvent.removeMonitor(monitor)
            mouseMonitor = nil
        }
    }

    // MARK: System

    private func setPaused(_ paused: Bool, for reason: String) {
        if paused { released() }
        catchUp()
        if paused { pausedFor.insert(reason) } else { pausedFor.remove(reason) }
        scheduleNext()
    }

    private func observeSystem() {
        func on(_ center: NotificationCenter, _ name: Notification.Name, _ action: @escaping (CatWindow) -> Void) {
            center.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in self.map(action) }
        }
        let workspace = NSWorkspace.shared.notificationCenter
        let system = DistributedNotificationCenter.default()
        on(.default, NSApplication.didChangeScreenParametersNotification) { $0.refreshDisplay() }
        on(workspace, NSWorkspace.activeSpaceDidChangeNotification) { $0.refreshDisplay() }
        on(workspace, NSWorkspace.willSleepNotification) { $0.released() }
        on(workspace, NSWorkspace.screensDidSleepNotification) { $0.setPaused(true, for: "display asleep") }
        on(workspace, NSWorkspace.screensDidWakeNotification) { $0.setPaused(false, for: "display asleep") }
        on(system, .init("com.apple.screenIsLocked")) { $0.setPaused(true, for: "locked") }
        on(system, .init("com.apple.screenIsUnlocked")) { $0.setPaused(false, for: "locked") }
    }
}

#if POMO_DEBUG
extension CatWindow {
    var windowNumber: Int { panel.windowNumber }

    /// Imagines the pointer at spots all over his square, and asks macOS whether a click there would reach him.
    func hitMap() -> String {
        var wrong = 0, visible = 0, total = 0, slowest = 0.0
        for y in stride(from: 1.0, to: frame.height, by: 14) {
            for x in stride(from: 1.0, to: frame.width, by: 14) {
                let mouse = CGPoint(x: frame.minX + x, y: frame.maxY - y)
                let onCat = sprites.mask.isVisible(sprites.sheet, brain.anim, frame: brain.frame,
                                                   point: CGPoint(x: x / brain.scale, y: y / brain.scale), flipped: brain.flipped)
                fakeMouse = mouse
                pointerMoved()
                let start = CACurrentMediaTime()
                var hit = !onCat
                while hit != onCat, CACurrentMediaTime() - start < 0.3 {
                    RunLoop.current.run(until: Date() + 0.002)
                    hit = NSWindow.windowNumber(at: mouse, belowWindowWithWindowNumber: 0) == panel.windowNumber
                }
                slowest = max(slowest, CACurrentMediaTime() - start)
                total += 1
                if onCat { visible += 1 }
                if hit != onCat { wrong += 1 }
            }
        }
        fakeMouse = nil
        pointerMoved()
        return "hits: \(total) spots, \(visible) on the cat, \(wrong) wrong, slowest change \(Int(slowest * 1000)) ms"
    }

    /// Sends his window the same events a real mouse would, at a point on the screen.
    func mouse(_ kind: String, _ point: CGPoint, clicks: Int = 1) {
        let type: NSEvent.EventType = ["down": .leftMouseDown, "drag": .leftMouseDragged, "up": .leftMouseUp][kind]!
        fakeMouse = point
        fakeButtons = kind == "up" ? 0 : 1
        guard let event = NSEvent.mouseEvent(with: type, location: panel.convertPoint(fromScreen: point), modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                                             windowNumber: panel.windowNumber, context: nil, eventNumber: 0, clickCount: clicks, pressure: 1) else { return }
        panel.sendEvent(event)
    }

    /// The button came up but nobody told the window.
    func loseMouseUp() { fakeButtons = 0 }
    func realMouse() { (fakeMouse, fakeButtons) = (nil, nil) }
    var takesClicks: Bool { !panel.ignoresMouseEvents }
    var followsPress: Bool { view.pressedAt != nil }

    /// Photographs only this app's own window, which needs no permission.
    func snapshot(to path: String) {
        typealias Capture = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
        guard let symbol = dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage") else { return print("no capture") }
        let capture = unsafeBitCast(symbol, to: Capture.self)
        guard let image = capture(CGRect(x: frame.minX, y: NSScreen.screens[0].frame.maxY - frame.maxY, width: frame.width, height: frame.height), 1 << 3, UInt32(panel.windowNumber), 1 | 8)?.takeRetainedValue() else { return print("no capture") }
        try? NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path))
    }
}
#endif

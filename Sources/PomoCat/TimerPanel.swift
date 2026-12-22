import AppKit
import PomoCatCore

/// What the panel needs from the app.
protocol TimerPanelOwner: AnyObject {
    var settings: Settings { get }
    var timer: PomodoroTimer { get }
    var deniedBrowsers: Set<String> { get }
    var catScreen: NSScreen? { get }
    func startOrPause()
    func skip()
    func reset()
    func setLengths(_ lengths: PomodoroTimer.Lengths)
    func setWatching(_ on: Bool)
    func setBlocking(_ on: Bool)
    func setSites(_ lines: [String])
    func chooseDisplay(_ screen: NSScreen)
    func setCatHidden(_ hidden: Bool)
    func setCatSize(_ size: CatSize)
}

private final class KeyPanel: NSPanel {
    var onCancel: () -> Void = {}
    override var canBecomeKey: Bool { true }
    override func cancelOperation(_ sender: Any?) { onCancel() }
}

private final class PanelBackground: NSView {
    static let bar: CGFloat = 28
    override var isFlipped: Bool { true }
    override func draw(_ dirtyRect: NSRect) {
        Pixel.sharp {
            let u = Pixel.unit
            Pixel.box(bounds, fill: Palette.cream)
            Palette.red.setFill()
            CGRect(x: u, y: u * 2, width: bounds.width - u * 2, height: Self.bar - u * 3).fill()
            CGRect(x: u * 2, y: u, width: bounds.width - u * 4, height: u).fill()
            Palette.outline.setFill()
            CGRect(x: 0, y: Self.bar - u, width: bounds.width, height: u).fill()
        }
    }
}

final class TimerPanel: NSObject, NSWindowDelegate {
    enum Page { case timer, settings, sites, permission }

    private static let width: CGFloat = 304
    private static let margin: CGFloat = 16
    private static let inner = width - margin * 2

    private unowned let owner: TimerPanelOwner
    private let panel: KeyPanel
    private let content = PanelBackground()
    private(set) var page = Page.timer
    private var outsideClicks: Any?
    private var closedAt = Date.distantPast
    /// Block Sites was the switch that led to the explanation.
    private var wantsBlocking = false

    private var phaseLabel: PixelLabel?
    private var timeLabel: PixelLabel?
    private var bar: PixelBar?
    private var tomatoes: TomatoRow?
    private var startButton: PixelButton?
    private var sitesText: NSTextView?

    init(owner: TimerPanelOwner) {
        self.owner = owner
        panel = KeyPanel(contentRect: CGRect(x: 0, y: 0, width: Self.width, height: 300),
                         styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
        super.init()
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.level = NSWindow.Level(rawValue: NSWindow.Level.statusBar.rawValue + 1)
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.animationBehavior = .none
        panel.contentView = content
        panel.delegate = self
        panel.title = "PomoCat"
        panel.appearance = NSAppearance(named: .aqua)
        panel.onCancel = { [weak self] in self?.close() }
    }

    var isOpen: Bool { panel.isVisible }

    // MARK: Opening and closing

    func toggle(beside cat: CGRect, on screen: NSScreen) {
        if closeIfOpen() { return }
        show(.timer)
        panel.setFrameOrigin(ScreenGeometry.place(panel.frame.size, beside: cat, in: screen.visibleFrame))
        open()
    }

    func toggle(below item: CGRect) {
        if closeIfOpen() { return }
        show(.timer)
        let screen = NSScreen.screens.first { $0.frame.intersects(item) } ?? NSScreen.screens[0]
        let bounds = screen.visibleFrame
        let x = min(max(item.midX - Self.width / 2, bounds.minX + 8), bounds.maxX - Self.width - 8)
        panel.setFrameOrigin(CGPoint(x: x.rounded(), y: min(item.minY, bounds.maxY) - panel.frame.height - 4))
        open()
    }

    private func closeIfOpen() -> Bool {
        // The click that toggles the panel may already have closed it by taking focus away.
        if isOpen { close(); return true }
        return Date().timeIntervalSince(closedAt) < 0.25
    }

    private func open() {
        panel.makeKeyAndOrderFront(nil)
        outsideClicks = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in self?.close() }
    }

    func close() {
        guard isOpen else { return }
        saveSites()
        if let outsideClicks { NSEvent.removeMonitor(outsideClicks) }
        outsideClicks = nil
        closedAt = Date()
        panel.orderOut(nil)
    }

    func windowDidResignKey(_ notification: Notification) { close() }

    // MARK: Pages

    func show(_ new: Page) {
        saveSites()
        page = new
        panel.makeFirstResponder(nil)
        content.subviews.forEach { $0.removeFromSuperview() }
        (phaseLabel, timeLabel, bar, tomatoes, startButton) = (nil, nil, nil, nil, nil)

        add(PixelLabel("POMOCAT", color: Palette.paw, frame: CGRect(x: 12, y: 10, width: 200, height: 10)))
        let close = PixelButton("X", fill: Palette.cream, frame: CGRect(x: Self.width - 28, y: 4, width: 20, height: 18)) { [weak self] in self?.close() }
        close.setAccessibilityLabel("Close")
        add(close)

        let bottom = switch new {
        case .timer: timerPage()
        case .settings: settingsPage()
        case .sites: sitesPage()
        case .permission: permissionPage()
        }
        // Keep the top edge still when the height changes, unless that runs off the screen.
        let height = bottom + Self.margin
        var frame = panel.frame
        frame.origin.y = frame.maxY - height
        frame.size = CGSize(width: Self.width, height: height)
        if let bounds = panel.screen?.visibleFrame, isOpen { frame.origin.y = max(frame.origin.y, bounds.minY + 8) }
        panel.setFrame(frame, display: true)
        panel.invalidateShadow()
        refresh()
    }

    /// Updates the live parts. Cheap when closed.
    func refresh() {
        guard let timeLabel else { return }
        let timer = owner.timer, now = Date()
        let color = Self.color(of: timer.phase)
        phaseLabel?.string = Self.name(of: timer.phase)
        phaseLabel?.color = color
        timeLabel.string = timer.text(at: now)
        bar?.color = color
        bar?.fraction = 1 - timer.remaining(at: now) / timer.total
        tomatoes?.filled = timer.finished
        startButton?.title = timer.isRunning ? "PAUSE" : timer.state == .ready ? "START" : "RESUME"
        startButton?.fill = timer.isRunning ? Palette.red : Palette.leaf
    }

    /// Redraws the settings page after something changed elsewhere, e.g. a permission.
    func settingsChanged() { if isOpen, page == .settings { show(.settings) } }

    static func name(of phase: PomodoroTimer.Phase) -> String {
        switch phase { case .focus: "FOCUS"; case .shortBreak: "BREAK"; case .longBreak: "LONG BREAK" }
    }

    private static func color(of phase: PomodoroTimer.Phase) -> NSColor {
        switch phase { case .focus: Palette.red; case .shortBreak: Palette.leaf; case .longBreak: Palette.blue }
    }

    private func add(_ view: NSView) { content.addSubview(view) }

    private func button(_ title: String, x: CGFloat = margin, y: CGFloat, width: CGFloat = inner, height: CGFloat = 28,
                        fill: NSColor = Palette.tan, action: @escaping () -> Void) {
        add(PixelButton(title, fill: fill, frame: CGRect(x: x, y: y, width: width, height: height), action: action))
    }

    private func pair(_ left: (String, () -> Void), _ right: (String, () -> Void), y: CGFloat) {
        let width = (Self.inner - 8) / 2
        button(left.0, y: y, width: width, action: left.1)
        button(right.0, x: Self.margin + width + 8, y: y, width: width, action: right.1)
    }

    private func paragraph(_ text: String, y: CGFloat, color: NSColor = Palette.outline) -> CGFloat {
        let height = Pixel.text(text, size: 8, color: color)
            .boundingRect(with: CGSize(width: Self.inner, height: 1000), options: .usesLineFragmentOrigin).height.rounded(.up)
        add(PixelLabel(text, color: color, frame: CGRect(x: Self.margin, y: y, width: Self.inner, height: height)))
        return y + height
    }

    private func timerPage() -> CGFloat {
        let x = Self.margin, width = Self.inner
        let phase = PixelLabel("", size: 16, align: .center, frame: CGRect(x: x, y: 44, width: width, height: 20))
        let time = PixelLabel("", size: 40, align: .center, frame: CGRect(x: x, y: 74, width: width, height: 44))
        let bar = PixelBar(frame: CGRect(x: x, y: 128, width: width, height: 14))
        add(phase); add(time); add(bar)
        (phaseLabel, timeLabel, self.bar) = (phase, time, bar)

        var y: CGFloat = 156
        if owner.settings.lengths.longBreaksOn {
            let count = PomodoroTimer.sessionsPerLongBreak
            let row = TomatoRow(count: count, origin: CGPoint(x: (Self.width - TomatoRow.size(count).width) / 2, y: y))
            add(row)
            tomatoes = row
            y += 30
        }
        let start = PixelButton("START", fill: Palette.leaf, frame: CGRect(x: x, y: y, width: width, height: 36)) { [weak self] in self?.owner.startOrPause() }
        add(start)
        startButton = start
        y += 44
        pair(("SKIP", { [weak self] in self?.owner.skip() }), ("RESET", { [weak self] in self?.owner.reset() }), y: y)
        y += 36
        pair(("SETTINGS", { [weak self] in self?.show(.settings) }), ("SITES", { [weak self] in self?.show(.sites) }), y: y)
        y += 36
        let hidden = owner.settings.catHidden
        pair((hidden ? "SHOW CAT" : "HIDE CAT", { [weak self] in
            self?.owner.setCatHidden(!hidden)
            self?.show(.timer)
        }), ("QUIT", { NSApp.terminate(nil) }), y: y)
        return y + 28
    }

    private func settingsPage() -> CGFloat {
        let right = Self.width - Self.margin
        var y: CGFloat = 42

        func row(_ name: String) { add(PixelLabel(name, frame: CGRect(x: Self.margin, y: y + 7, width: 200, height: 10))) }
        func stepper(_ name: String, _ key: WritableKeyPath<PomodoroTimer.Lengths, Int>) {
            row(name)
            let value = PixelLabel("", align: .center, frame: CGRect(x: right - 98, y: y + 7, width: 70, height: 10))
            func showValue() { value.string = "\(owner.settings.lengths[keyPath: key]) MIN" }
            func change(_ by: Int) {
                var lengths = owner.settings.lengths
                let range = PomodoroTimer.Lengths.range
                lengths[keyPath: key] = min(max(lengths[keyPath: key] + by, range.lowerBound), range.upperBound)
                owner.setLengths(lengths)
                showValue()
            }
            let minus = PixelButton("-", frame: CGRect(x: right - 124, y: y, width: 24, height: 24), repeats: true) { change(-1) }
            let plus = PixelButton("+", frame: CGRect(x: right - 24, y: y, width: 24, height: 24), repeats: true) { change(1) }
            minus.setAccessibilityLabel("Shorter \(name.lowercased())")
            plus.setAccessibilityLabel("Longer \(name.lowercased())")
            [minus, value, plus].forEach(add)
            showValue()
            y += 32
        }
        func toggle(_ name: String, _ on: Bool, _ action: @escaping (Bool) -> Void) {
            row(name)
            add(PixelSwitch(name, on: on, frame: CGRect(x: right - 44, y: y, width: 44, height: 24), action: action))
            y += 32
        }

        let settings = owner.settings
        stepper("FOCUS", \.focus)
        stepper("BREAK", \.shortBreak)
        stepper("LONG BREAK", \.longBreak)
        toggle("LONG AFTER EVERY 4TH", settings.lengths.longBreaksOn) { [weak self] on in
            guard let self else { return }
            var lengths = self.owner.settings.lengths
            lengths.longBreaksOn = on
            self.owner.setLengths(lengths)
        }
        toggle("ANGRY CAT", settings.watchesSites == true) { [weak self] in self?.setWatching($0) }
        toggle("BLOCK SITES", settings.blocksSites && settings.watchesSites == true) { [weak self] in self?.setBlocking($0) }

        if settings.watchesSites == true, !owner.deniedBrowsers.isEmpty {
            y = paragraph("OFF - NO PERMISSION: \(owner.deniedBrowsers.sorted().joined(separator: ", ").uppercased())", y: y + 4, color: Palette.darkRed) + 8
            button("OPEN SYSTEM SETTINGS", y: y) {
                NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Automation")!)
            }
            y += 36
        }

        y += 4
        row("CAT SIZE")
        y += 24
        let third = (Self.inner - 16) / 3
        for (i, size) in CatSize.allCases.enumerated() {
            let chosen = settings.catSize == size
            let choice = PixelButton(size.rawValue.uppercased(), fill: chosen ? Palette.leaf : Palette.tan,
                                     frame: CGRect(x: Self.margin + CGFloat(i) * (third + 8), y: y, width: third, height: 28)) { [weak self] in
                self?.owner.setCatSize(size)
                self?.show(.settings)
            }
            choice.setAccessibilityLabel("Cat size \(size.rawValue)\(chosen ? ", chosen" : "")")
            add(choice)
        }
        y += 38
        row("CAT LIVES ON")
        y += 24
        let screens = NSScreen.screens
        let current = owner.catScreen.flatMap { cat in screens.firstIndex { $0.stableID == cat.stableID } } ?? 0
        let name = String((screens.indices.contains(current) ? screens[current].localizedName : "NO DISPLAY").uppercased().prefix(30))
        let picker = PixelButton(name, fill: Palette.paw, frame: CGRect(x: Self.margin, y: y, width: Self.inner, height: 28)) { [weak self] in
            guard screens.count > 1 else { return }
            self?.owner.chooseDisplay(screens[(current + 1) % screens.count])
            self?.show(.settings)
        }
        picker.setAccessibilityLabel("Cat lives on \(name). Press for the next display.")
        add(picker)
        y += 40
        button("BACK", y: y) { [weak self] in self?.show(.timer) }
        return y + 28
    }

    private func sitesPage() -> CGFloat {
        var y = paragraph("DISTRACTING SITES, ONE PER LINE.", y: 42) + 10
        let box = SitesBox(frame: CGRect(x: Self.margin, y: y, width: Self.inner, height: 180))
        let scroll = NSScrollView(frame: box.bounds.insetBy(dx: 6, dy: 6))
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = true
        scroll.scrollerStyle = .overlay
        let text = NSTextView(frame: CGRect(origin: .zero, size: scroll.contentSize))
        text.isRichText = false
        text.allowsUndo = true
        text.drawsBackground = false
        text.insertionPointColor = Palette.red
        let style = NSMutableParagraphStyle()
        style.lineSpacing = 8
        text.defaultParagraphStyle = style
        text.typingAttributes = [.font: Pixel.font(8), .foregroundColor: Palette.outline, .paragraphStyle: style, .ligature: 0]
        text.isAutomaticQuoteSubstitutionEnabled = false
        text.isAutomaticDashSubstitutionEnabled = false
        text.isAutomaticTextReplacementEnabled = false
        text.isAutomaticSpellingCorrectionEnabled = false
        text.isContinuousSpellCheckingEnabled = false
        text.isAutomaticLinkDetectionEnabled = false
        text.autoresizingMask = .width
        text.isVerticallyResizable = true
        text.setAccessibilityLabel("Distracting sites, one per line")
        text.textStorage?.setAttributedString(NSAttributedString(string: owner.settings.blocklist.lines.joined(separator: "\n"), attributes: text.typingAttributes))
        scroll.documentView = text
        box.addSubview(scroll)
        add(box)
        sitesText = text
        panel.makeFirstResponder(text)
        y += 190
        button("DONE", y: y, fill: Palette.leaf) { [weak self] in self?.show(.timer) }
        return y + 28
    }

    private func saveSites() {
        guard let text = sitesText else { return }
        sitesText = nil
        owner.setSites(text.string.components(separatedBy: .newlines))
    }

    private func permissionPage() -> CGFloat {
        let texts = ["YOUR CAT CAN GET ANGRY WHEN YOU OPEN A DISTRACTING SITE DURING FOCUS.",
                     "TO DO THAT, HE NEEDS TO SEE THE ADDRESS OF THE TAB YOU'RE ON. MACOS WILL ASK IF POMOCAT MAY \"CONTROL\" SAFARI OR CHROME.",
                     "HE ONLY READS THE ADDRESS. IF YOU TURN ON BLOCK SITES, HE ALSO REPLACES LISTED SITES WITH A BLOCKED PAGE.",
                     "NOTHING IS SAVED OR SENT. SAY NO AND EVERYTHING ELSE STILL WORKS."]
        var y: CGFloat = 42
        for (i, text) in texts.enumerated() { y = paragraph(text, y: y, color: i == 3 ? Palette.darkRed : Palette.outline) + 12 }
        button("CONTINUE", y: y, fill: Palette.leaf) { [weak self] in self?.answerPermission(true) }
        y += 36
        button("NOT NOW", y: y) { [weak self] in self?.answerPermission(false) }
        return y + 28
    }

    private func answerPermission(_ yes: Bool) {
        if yes { owner.settings.permissionExplained = true }
        owner.setWatching(yes)
        if wantsBlocking { owner.setBlocking(yes) }
        wantsBlocking = false
        show(.timer)
    }

    private func setWatching(_ on: Bool) {
        if on, !owner.settings.permissionExplained { return show(.permission) }
        owner.setWatching(on)
        show(.settings)
    }

    private func setBlocking(_ on: Bool) {
        if on, !owner.settings.permissionExplained {
            wantsBlocking = true
            return show(.permission)
        }
        if on { owner.setWatching(true) }
        owner.setBlocking(on)
        show(.settings)
    }

    #if POMO_DEBUG
    func snapshot(to path: String) {
        guard let rep = content.bitmapImageRepForCachingDisplay(in: content.bounds) else { return }
        content.cacheDisplay(in: content.bounds, to: rep)
        try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path))
    }
    #endif
}

private final class SitesBox: NSView {
    override var isFlipped: Bool { true }
    override func draw(_ dirtyRect: NSRect) { Pixel.sharp { Pixel.box(bounds, fill: Palette.paw) } }
}

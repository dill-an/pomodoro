import AppKit
import PomoCatCore

final class AppDelegate: NSObject, NSApplicationDelegate, TimerPanelOwner {
    private(set) var settings = Settings()
    private(set) var timer = PomodoroTimer()
    private var cat: CatWindow?
    private var status: StatusItem?
    private var panel: TimerPanel?
    private var watcher: BrowserWatcher?
    private var ticker: DispatchSourceTimer?
    private var awake: NSObjectProtocol?

    func applicationDidFinishLaunching(_ notification: Notification) {
        #if POMO_DEBUG
        if let suite = ProcessInfo.processInfo.environment["POMO_SUITE"], let store = UserDefaults(suiteName: suite) { settings = Settings(store: store) }
        #endif
        guard let resources = Bundle.main.resourceURL else { return fail("The app is incomplete.") }
        Pixel.registerFont(in: resources)
        do {
            let sprites = try Sprites.load(from: resources)
            cat = CatWindow(sprites: sprites, settings: settings)
            status = StatusItem(face: sprites.face())
        } catch {
            return fail("The cat's sprites couldn't be loaded.\n\n\(error)")
        }
        timer = PomodoroTimer(lengths: settings.lengths, finished: settings.finished, day: settings.day)
        let watcher = BrowserWatcher(blockedPage: Bundle.main.url(forResource: "blocked", withExtension: "html"))
        watcher.sites = settings.blocklist
        watcher.blocks = settings.blocksSites
        watcher.onDistracted = { [weak self] on in self?.cat?.tell { $0.setAngry(on) } }
        watcher.onBlocked = { [weak self] in self?.cat?.tell { $0.angryOnce() } }
        watcher.onPermission = { [weak self] in self?.panel?.settingsChanged() }
        self.watcher = watcher

        let panel = TimerPanel(owner: self)
        self.panel = panel
        cat?.onDoubleClick = { [weak self] in self?.openBesideCat() }
        status?.onClick = { [weak self] in
            guard let self, let frame = self.status?.frame else { return }
            self.prepareToOpen()
            self.panel?.toggle(below: frame)
        }
        installEditMenu()

        let workspace = NSWorkspace.shared.notificationCenter
        workspace.addObserver(self, selector: #selector(macWillSleep), name: NSWorkspace.willSleepNotification, object: nil)
        workspace.addObserver(self, selector: #selector(tick), name: NSWorkspace.didWakeNotification, object: nil)
        timerChanged()
        // Opening the app shouldn't take the keyboard from whatever you were typing in.
        NSApp.deactivate()
        #if POMO_DEBUG
        listenForDebugCommands()
        #endif
    }

    /// Opening the app again while it runs: bring the cat back and show the timer.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        setCatHidden(false)
        if panel?.isOpen == false { openBesideCat() }
        return false
    }

    private func fail(_ message: String) {
        let alert = NSAlert()
        alert.messageText = "PomoCat can't start"
        alert.informativeText = message
        NSApp.activate()
        alert.runModal()
        NSApp.terminate(nil)
    }

    private func openBesideCat() {
        guard let cat else { return }
        prepareToOpen()
        panel?.toggle(beside: cat.frame, on: cat.screen)
    }

    private func prepareToOpen() {
        timer.startNewDay(at: Date())
        timerChanged()
    }

    /// Never shown, but without it Copy, Paste and Undo don't work in the site list.
    private func installEditMenu() {
        let edit = NSMenu(title: "Edit")
        edit.addItem(withTitle: "Undo", action: Selector(("undo:")), keyEquivalent: "z")
        edit.addItem(withTitle: "Redo", action: Selector(("redo:")), keyEquivalent: "Z")
        edit.addItem(withTitle: "Cut", action: #selector(NSText.cut), keyEquivalent: "x")
        edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Paste", action: #selector(NSText.paste), keyEquivalent: "v")
        edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll), keyEquivalent: "a")
        let item = NSMenuItem()
        item.submenu = edit
        let menu = NSMenu()
        menu.addItem(item)
        NSApp.mainMenu = menu
    }

    // MARK: Timer

    @objc private func tick() {
        let event = timer.update(at: Date())
        if event == .focusFinished { cat?.tell { $0.celebrate() } }
        timerChanged()
    }

    @objc private func macWillSleep() {
        timer.macWillSleep(at: Date())
        timerChanged()
    }

    private func timerChanged() {
        if settings.finished != timer.finished { settings.finished = timer.finished }
        if settings.day != timer.day { settings.day = timer.day }
        let now = Date()
        status?.show(timer.text(at: now), label: TimerPanel.name(of: timer.phase).lowercased())
        panel?.refresh()
        let resting = timer.isBreak && timer.state != .ready
        cat?.tell { $0.setSleeping(resting) }
        watcher?.isOn = timer.isFocusRunning && settings.watchesSites == true
        scheduleTick(now)
    }

    /// Wakes when the shown second changes, and not at all unless running.
    private func scheduleTick(_ now: Date) {
        ticker?.cancel()
        ticker = nil
        guard timer.isRunning else {
            if let awake { ProcessInfo.processInfo.endActivity(awake) }
            awake = nil
            return
        }
        if awake == nil { // keeps macOS from slowing the countdown; the Mac can still sleep
            awake = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "Pomodoro timer")
        }
        let remaining = timer.remaining(at: now)
        let wait = remaining - (remaining.rounded(.up) - 1) + 0.005
        let next = DispatchSource.makeTimerSource(queue: .main)
        next.schedule(deadline: .now() + wait, leeway: .milliseconds(80))
        next.setEventHandler { [weak self] in self?.tick() }
        next.activate()
        ticker = next
    }

    // MARK: TimerPanelOwner

    var deniedBrowsers: Set<String> { watcher?.denied ?? [] }
    var catScreen: NSScreen? { cat?.screen }

    func startOrPause() {
        if timer.isRunning { timer.pause(at: Date()) } else { timer.start(at: Date()) }
        timerChanged()
        if timer.isFocusRunning, settings.watchesSites == nil { panel?.show(.permission) }
    }

    func skip() {
        timer.skip(at: Date())
        timerChanged()
    }

    func reset() {
        timer.reset()
        timerChanged()
    }

    func setLengths(_ lengths: PomodoroTimer.Lengths) {
        settings.lengths = lengths
        timer.lengths = lengths
        timerChanged()
    }

    func setWatching(_ on: Bool) {
        settings.watchesSites = on
        if !on { setBlocking(false) }
        timerChanged()
    }

    func setBlocking(_ on: Bool) {
        settings.blocksSites = on
        watcher?.blocks = on
    }

    func setSites(_ lines: [String]) {
        settings.blocklist = Blocklist(lines: lines)
        watcher?.sites = settings.blocklist
    }

    func chooseDisplay(_ screen: NSScreen) {
        settings.display = screen.stableID
        cat?.refreshDisplay()
    }

    func setCatHidden(_ hidden: Bool) { cat?.setHidden(hidden) }
    func setCatSize(_ size: CatSize) { cat?.setSize(size) }

    // MARK: Debugging

    #if POMO_DEBUG
    private static var cpu = (0.0, 0.0)
    private var cpuUsed: Double { get { Self.cpu.0 } set { Self.cpu.0 = newValue } }
    private var cpuTime: Double { get { Self.cpu.1 } set { Self.cpu.1 = newValue } }

    /// Test builds take commands on standard input. Not in the real app.
    private func listenForDebugCommands() {
        Thread.detachNewThread {
            while let line = readLine() {
                DispatchQueue.main.sync { self.debug(line.split(separator: " ").map(String.init)) }
            }
        }
    }

    private func debug(_ words: [String]) {
        guard let first = words.first, let cat, let panel else { return }
        let argument = words.count > 1 ? words[1] : ""
        switch first {
        case "until": // fast-forward until he's doing something, optionally on one side
            let side = words.count > 2 ? words[2] == "left" : nil
            var steps = 0
            cat.tell { brain in
                while steps < 2_000_000, brain.anim.rawValue != argument || (side != nil && brain.flipped != side) {
                    brain.tick(max(brain.timeToNextFrame, 0.001))
                    steps += 1
                }
            }
        case "angry": cat.tell { $0.setAngry(argument == "on") }
        case "sleep": cat.tell { $0.setSleeping(argument == "on") }
        case "celebrate": cat.tell { $0.celebrate() }
        case "hover": cat.tell { $0.setPointerOver(argument == "on") }
        case "hide": setCatHidden(argument == "on")
        case "start": startOrPause()
        case "skip": skip()
        case "finish":
            _ = timer.update(at: Date() + 100_000)
            cat.tell { $0.celebrate() }
            timerChanged()
        case "panel": openBesideCat()
        case "page": panel.show(["timer": .timer, "settings": .settings, "sites": .sites, "permission": .permission][argument]!)
        case "snap": panel.snapshot(to: argument)
        case "cat": cat.snapshot(to: argument)
        case "menu": status?.snapshot(to: argument); print("item", status?.frame as Any)
        case "only": // stay in one state, for measuring
            cat.tell { brain in
                brain.tuning.climbTrip = 0
                brain.tuning.climbAtWall = 0
                if argument == "walk" { brain.tuning.walk = 9999...9999 } else { brain.tuning.idle = 9999...9999 }
            }
        case "size": setCatSize(CatSize(rawValue: argument)!)
        case "cpu": // since the last time
            var r = rusage()
            getrusage(RUSAGE_SELF, &r)
            let used = Double(r.ru_utime.tv_sec + r.ru_stime.tv_sec) + Double(r.ru_utime.tv_usec + r.ru_stime.tv_usec) / 1e6
            let now = CACurrentMediaTime()
            print(String(format: "cpu %.2f%% over %.0f s, %d pointer checks", (used - cpuUsed) / (now - cpuTime) * 100, now - cpuTime, cat.pointerChecks))
            (cpuUsed, cpuTime, cat.pointerChecks) = (used, now, 0)
        case "down", "drag", "up": // x y in screen points; "down" with no point presses his middle
            let here = CGPoint(x: cat.frame.midX, y: cat.frame.minY + cat.frame.height * 0.45)
            cat.mouse(first, words.count > 2 ? CGPoint(x: Double(words[1])!, y: Double(words[2])!) : here, clicks: words.count == 2 ? Int(argument)! : 1)
        case "lose": cat.loseMouseUp()
        case "real": cat.realMouse()
        case "cursor":
            func same(_ a: NSCursor?, _ b: NSCursor) -> Bool { a?.image.tiffRepresentation == b.image.tiffRepresentation }
            print("cursor closedHand=\(same(NSCursor.currentSystem, .closedHand)) arrow=\(same(NSCursor.currentSystem, .arrow))")
        case "hits": print(cat.hitMap())
        case "quit": NSApp.terminate(nil)
        default: break
        }
        let b = cat.brain
        print("held=\(b.isHeld) clicks=\(cat.takesClicks) press=\(cat.followsPress) panel=\(panel.isOpen) anim=\(b.anim.rawValue) frame=\(b.frame) flipped=\(b.flipped) origin=\(b.origin) window=\(cat.frame) id=\(cat.windowNumber) phase=\(timer.phase) time=\(timer.text(at: Date())) active=\(NSApp.isActive) front=\(NSWorkspace.shared.frontmostApplication?.bundleIdentifier ?? "-")")
        fflush(stdout)
    }
    #endif
}

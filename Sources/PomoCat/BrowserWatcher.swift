import AppKit
import PomoCatCore

/// Looks at the active tab's address while a focus session runs.
/// Addresses are compared in memory and dropped: never logged, stored, sent, or put in an error.
final class BrowserWatcher {
    private struct Browser {
        let name: String
        let currentTab: String
        let address: String
    }

    private static let browsers = [
        "com.apple.Safari": Browser(name: "Safari", currentTab: "cTab", address: "pURL"),
        "com.google.Chrome": Browser(name: "Chrome", currentTab: "acTa", address: "URL "),
    ]
    private static let interval: TimeInterval = 1.5

    /// Called on the main thread when the answer changes.
    var onDistracted: (Bool) -> Void = { _ in }
    /// A listed site was just replaced with the blocked page.
    var onBlocked: () -> Void = {}
    /// A browser's permission changed.
    var onPermission: () -> Void = {}

    var sites = Blocklist(lines: [])
    var blocks = false
    var isOn = false { didSet { if isOn != oldValue { isOn ? start() : stop() } } }
    private(set) var denied: Set<String> = []

    private let blockedPage: URL?
    private let queue = DispatchQueue(label: "browser", qos: .utility)
    private var observer: NSObjectProtocol?
    private var timer: DispatchSourceTimer?
    private var busy = false
    private var distracted = false

    init(blockedPage: URL?) { self.blockedPage = blockedPage }

    private func start() {
        observer = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] _ in self?.appChanged() }
        appChanged()
    }

    private func stop() {
        if let observer { NSWorkspace.shared.notificationCenter.removeObserver(observer) }
        observer = nil
        timer?.cancel()
        timer = nil
        report(false)
    }

    private func front() -> (id: String, browser: Browser, pid: pid_t)? {
        guard let app = NSWorkspace.shared.frontmostApplication, let id = app.bundleIdentifier,
              let browser = Self.browsers[id] else { return nil }
        return (id, browser, app.processIdentifier)
    }

    private func appChanged() {
        timer?.cancel()
        timer = nil
        guard front() != nil else { return report(false) }
        let timer = DispatchSource.makeTimerSource(queue: .main)
        timer.schedule(deadline: .now(), repeating: Self.interval, leeway: .milliseconds(300))
        timer.setEventHandler { [weak self] in self?.check() }
        timer.activate()
        self.timer = timer
    }

    private enum Outcome { case fine, distracted, blocked, denied, unknown }

    private func check() {
        guard isOn, !busy, let (id, browser, pid) = front() else { return }
        busy = true
        let sites = sites
        let page = blocks ? blockedPage : nil
        queue.async { [weak self] in
            let outcome = Self.look(browser, pid: pid, sites: sites, blockedPage: page)
            DispatchQueue.main.async { self?.finish(outcome, id: id, name: browser.name) }
        }
    }

    private func finish(_ outcome: Outcome, id: String, name: String) {
        busy = false
        let wasDenied = denied.contains(name)
        if outcome == .denied { denied.insert(name) } else if outcome != .unknown { denied.remove(name) }
        if wasDenied != denied.contains(name) { onPermission() }
        // The answer is stale if focus ended or another app came forward meanwhile.
        guard isOn, front()?.id == id else { return }
        switch outcome {
        case .distracted: report(true)
        case .blocked: onBlocked(); report(false)
        case .fine, .unknown: report(false)
        case .denied:
            report(false)
            timer?.cancel() // asked again next time the browser comes forward
            timer = nil
        }
    }

    private func report(_ now: Bool) {
        guard now != distracted else { return }
        distracted = now
        onDistracted(now)
    }

    // MARK: Apple events (off the main thread)

    private static func look(_ browser: Browser, pid: pid_t, sites: Blocklist, blockedPage: URL?) -> Outcome {
        let target = NSAppleEventDescriptor(processIdentifier: pid)
        // Shows the macOS prompt the first time, and waits for the answer.
        let status = AEDeterminePermissionToAutomateTarget(target.aeDesc, AEEventClass(typeWildCard), AEEventID(typeWildCard), true)
        if status == OSStatus(errAEEventNotPermitted) { return .denied }
        guard status == noErr else { return .unknown }

        let address = property(browser.address, of: property(browser.currentTab, of: frontWindow))
        func isListed() -> Bool? {
            send("getd", about: address, to: target)?.stringValue.map(sites.matches)
        }
        guard let listed = isListed() else { return .unknown }
        guard listed else { return .fine }
        guard let blockedPage, isListed() == true else { return .distracted }
        return send("setd", about: address, value: blockedPage.absoluteString, to: target) == nil ? .distracted : .blocked
    }

    private static func send(_ event: String, about object: NSAppleEventDescriptor, value: String? = nil,
                             to target: NSAppleEventDescriptor) -> NSAppleEventDescriptor? {
        let message = NSAppleEventDescriptor(eventClass: code("core"), eventID: code(event), targetDescriptor: target,
                                             returnID: AEReturnID(kAutoGenerateReturnID), transactionID: AETransactionID(kAnyTransactionID))
        message.setParam(object, forKeyword: code("----"))
        if let value { message.setParam(NSAppleEventDescriptor(string: value), forKeyword: code("data")) }
        guard let reply = try? message.sendEvent(options: [.waitForReply, .neverInteract], timeout: 1),
              (reply.paramDescriptor(forKeyword: code("errn"))?.int32Value ?? 0) == 0 else { return nil }
        return reply.paramDescriptor(forKeyword: code("----")) ?? .null()
    }

    private static var frontWindow: NSAppleEventDescriptor {
        object("cwin", form: "indx", NSAppleEventDescriptor(int32: 1), of: .null())
    }

    private static func property(_ name: String, of parent: NSAppleEventDescriptor) -> NSAppleEventDescriptor {
        object("prop", form: "prop", NSAppleEventDescriptor(typeCode: code(name)), of: parent)
    }

    private static func object(_ kind: String, form: String, _ which: NSAppleEventDescriptor,
                               of parent: NSAppleEventDescriptor) -> NSAppleEventDescriptor {
        let record = NSAppleEventDescriptor.record()
        record.setDescriptor(NSAppleEventDescriptor(typeCode: code(kind)), forKeyword: code("want"))
        record.setDescriptor(NSAppleEventDescriptor(enumCode: code(form)), forKeyword: code("form"))
        record.setDescriptor(which, forKeyword: code("seld"))
        record.setDescriptor(parent, forKeyword: code("from"))
        return record.coerce(toDescriptorType: code("obj ")) ?? record
    }

    private static func code(_ text: String) -> FourCharCode { text.utf8.reduce(0) { $0 << 8 | FourCharCode($1) } }
}

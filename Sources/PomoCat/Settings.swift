import Foundation
import PomoCatCore

enum CatSize: String, CaseIterable {
    case small, medium, large

    /// Points per sprite pixel. Each gives whole screen pixels on a Retina display, so he stays sharp.
    var scale: CGFloat {
        switch self { case .small: 1; case .medium: 1.5; case .large: 2 }
    }
}

/// Everything the app remembers. Lives only in this Mac's preferences.
final class Settings {
    private let store: UserDefaults
    init(store: UserDefaults = .standard) { self.store = store }

    var lengths: PomodoroTimer.Lengths {
        get {
            func number(_ key: String, _ fallback: Int) -> Int { store.object(forKey: key) as? Int ?? fallback }
            return .init(focus: number("focusMinutes", 25), shortBreak: number("breakMinutes", 5),
                         longBreak: number("longBreakMinutes", 15), longBreaksOn: store.object(forKey: "longBreaks") as? Bool ?? true)
        }
        set {
            store.set(newValue.focus, forKey: "focusMinutes")
            store.set(newValue.shortBreak, forKey: "breakMinutes")
            store.set(newValue.longBreak, forKey: "longBreakMinutes")
            store.set(newValue.longBreaksOn, forKey: "longBreaks")
        }
    }

    var finished: Int {
        get { store.integer(forKey: "finishedSessions") }
        set { store.set(newValue, forKey: "finishedSessions") }
    }

    var day: Date? {
        get { store.object(forKey: "finishedDay") as? Date }
        set { store.set(newValue, forKey: "finishedDay") }
    }

    var blocklist: Blocklist {
        get { Blocklist(lines: store.stringArray(forKey: "sites") ?? Blocklist.suggested) }
        set { store.set(newValue.lines, forKey: "sites") }
    }

    /// nil until the permission has been explained and answered.
    var watchesSites: Bool? {
        get { store.object(forKey: "watchesSites") as? Bool }
        set { store.set(newValue, forKey: "watchesSites") }
    }

    /// True once "Continue" was chosen, so the explanation isn't repeated.
    var permissionExplained: Bool {
        get { store.bool(forKey: "permissionExplained") }
        set { store.set(newValue, forKey: "permissionExplained") }
    }

    var blocksSites: Bool {
        get { store.bool(forKey: "blocksSites") }
        set { store.set(newValue, forKey: "blocksSites") }
    }

    var display: String? {
        get { store.string(forKey: "display") }
        set { store.set(newValue, forKey: "display") }
    }

    var catSize: CatSize {
        get { store.string(forKey: "catSize").flatMap(CatSize.init) ?? .medium }
        set { store.set(newValue.rawValue, forKey: "catSize") }
    }

    var catHidden: Bool {
        get { store.bool(forKey: "catHidden") }
        set { store.set(newValue, forKey: "catHidden") }
    }
}

import Foundation

public struct PomodoroTimer {
    public enum Phase: String, Sendable { case focus, shortBreak, longBreak }
    public enum Event: Equatable, Sendable { case focusFinished, breakFinished }
    public enum State: Equatable, Sendable {
        case ready
        case running(until: Date)
        case paused(remaining: TimeInterval)
    }

    public struct Lengths: Equatable, Sendable {
        public static let range = 1...180
        public var focus: Int
        public var shortBreak: Int
        public var longBreak: Int
        public var longBreaksOn: Bool
        public init(focus: Int = 25, shortBreak: Int = 5, longBreak: Int = 15, longBreaksOn: Bool = true) {
            func clamp(_ n: Int) -> Int { min(max(n, Self.range.lowerBound), Self.range.upperBound) }
            self.focus = clamp(focus)
            self.shortBreak = clamp(shortBreak)
            self.longBreak = clamp(longBreak)
            self.longBreaksOn = longBreaksOn
        }
    }

    public static let sessionsPerLongBreak = 4

    /// A change applies to the current phase only if it hasn't started yet.
    public var lengths: Lengths {
        didSet { if state == .ready { total = length(of: phase) } }
    }
    public private(set) var phase: Phase = .focus
    public private(set) var state: State = .ready
    /// Finished focus sessions since the last long break, today.
    public private(set) var finished: Int
    public private(set) var day: Date?
    /// Full length of the current phase, fixed once it starts.
    public private(set) var total: TimeInterval
    private let calendar: Calendar

    public init(lengths: Lengths = .init(), finished: Int = 0, day: Date? = nil, calendar: Calendar = .current) {
        self.lengths = lengths
        self.finished = (0..<Self.sessionsPerLongBreak).contains(finished) ? finished : 0
        self.day = day
        self.calendar = calendar
        total = TimeInterval(lengths.focus * 60)
    }

    public var isRunning: Bool { if case .running = state { true } else { false } }
    public var isBreak: Bool { phase != .focus }
    public var isFocusRunning: Bool { phase == .focus && isRunning }

    public func remaining(at now: Date) -> TimeInterval {
        switch state {
        case .ready: total
        case .running(let until): min(total, max(0, until.timeIntervalSince(now)))
        case .paused(let remaining): remaining
        }
    }

    public func text(at now: Date) -> String {
        let seconds = Int(remaining(at: now).rounded(.up))
        return String(format: "%02d:%02d", seconds / 60, seconds % 60)
    }

    public mutating func start(at now: Date) {
        guard !isRunning else { return }
        startNewDay(at: now)
        state = .running(until: now.addingTimeInterval(remaining(at: now)))
    }

    public mutating func pause(at now: Date) {
        guard isRunning else { return }
        state = .paused(remaining: remaining(at: now))
    }

    public mutating func reset() {
        total = length(of: phase)
        state = .ready
    }

    public mutating func skip(at now: Date) {
        if phase == .focus { enter(.shortBreak, runningFrom: now) } else { finishBreak() }
    }

    /// Call when time has passed. Returns what ended, if anything.
    public mutating func update(at now: Date) -> Event? {
        guard case .running(let until) = state, now >= until else { return nil }
        guard phase == .focus else {
            finishBreak()
            return .breakFinished
        }
        startNewDay(at: now)
        if lengths.longBreaksOn { finished += 1 }
        enter(finished >= Self.sessionsPerLongBreak ? .longBreak : .shortBreak, runningFrom: now)
        return .focusFinished
    }

    /// Time with the lid closed isn't focus, but it is a break.
    public mutating func macWillSleep(at now: Date) {
        if phase == .focus { pause(at: now) }
    }

    public mutating func startNewDay(at now: Date) {
        if let day, calendar.isDate(day, inSameDayAs: now) { return }
        day = now
        if phase != .longBreak { finished = 0 }
    }

    private mutating func finishBreak() {
        if phase == .longBreak { finished = 0 }
        phase = .focus
        reset()
    }

    private mutating func enter(_ new: Phase, runningFrom now: Date) {
        phase = new
        total = length(of: new)
        state = .running(until: now.addingTimeInterval(total))
    }

    private func length(of phase: Phase) -> TimeInterval {
        let minutes = switch phase {
        case .focus: lengths.focus
        case .shortBreak: lengths.shortBreak
        case .longBreak: lengths.longBreak
        }
        return TimeInterval(minutes * 60)
    }
}

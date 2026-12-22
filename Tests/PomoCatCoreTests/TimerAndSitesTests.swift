import CoreGraphics
import Foundation
import Testing
@testable import PomoCatCore

private let noon = Date(timeIntervalSince1970: 1_800_014_400) // 12:00 UTC
private let utc: Calendar = { var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC")!; return c }()
private func makeTimer(_ lengths: PomodoroTimer.Lengths = .init()) -> PomodoroTimer { PomodoroTimer(lengths: lengths, calendar: utc) }

@Suite struct PomodoroTimerTests {
    @Test func focusThenBreakThenWait() {
        var t = makeTimer()
        #expect(t.text(at: noon) == "25:00" && !t.isRunning)
        t.start(at: noon)
        #expect(t.text(at: noon + 0.4) == "25:00" && t.text(at: noon + 61) == "23:59")
        #expect(t.update(at: noon + 1499) == nil)
        #expect(t.update(at: noon + 1500) == .focusFinished)
        #expect(t.phase == .shortBreak && t.isRunning && t.text(at: noon + 1500) == "05:00")
        #expect(t.update(at: noon + 1800) == .breakFinished)
        #expect(t.phase == .focus && t.state == .ready && t.text(at: noon + 1800) == "25:00")
    }

    @Test func pauseKeepsTheRemainingTime() {
        var t = makeTimer()
        t.start(at: noon)
        t.pause(at: noon + 100)
        #expect(t.update(at: noon + 9999) == nil)
        #expect(t.remaining(at: noon + 9999) == 1400)
        t.start(at: noon + 10_000)
        #expect(t.update(at: noon + 11_399) == nil)
        #expect(t.update(at: noon + 11_400) == .focusFinished)
    }

    @Test func skipAndReset() {
        var t = makeTimer()
        t.start(at: noon)
        t.skip(at: noon + 10)
        #expect(t.phase == .shortBreak && t.isRunning && t.finished == 0)
        t.reset()
        #expect(t.phase == .shortBreak && t.state == .ready && t.text(at: noon) == "05:00")
        t.skip(at: noon + 20)
        #expect(t.phase == .focus && t.state == .ready)
    }

    @Test func everyFourthBreakIsLong() {
        var t = makeTimer()
        var now = noon
        var breaks: [PomodoroTimer.Phase] = []
        for _ in 1...8 {
            t.start(at: now); now += 1500
            #expect(t.update(at: now) == .focusFinished)
            breaks.append(t.phase)
            if t.phase == .longBreak { #expect(t.finished == 4 && t.text(at: now) == "15:00") }
            now += 900
            #expect(t.update(at: now) == .breakFinished)
        }
        #expect(breaks == [.shortBreak, .shortBreak, .shortBreak, .longBreak, .shortBreak, .shortBreak, .shortBreak, .longBreak])
        #expect(t.finished == 0)
    }

    @Test func longBreaksCanBeOff() {
        var t = makeTimer(.init(longBreaksOn: false))
        for i in 0..<6 {
            let now = noon + Double(i) * 3000
            t.start(at: now)
            _ = t.update(at: now + 1500)
            #expect(t.phase == .shortBreak)
            _ = t.update(at: now + 1800)
        }
    }

    @Test func countStartsFreshEachDay() {
        var t = PomodoroTimer(finished: 3, day: noon, calendar: utc)
        t.start(at: noon + 86_400)
        #expect(t.finished == 0)
        var sameDay = PomodoroTimer(finished: 3, day: noon, calendar: utc)
        sameDay.start(at: noon + 60)
        #expect(sameDay.finished == 3)
    }

    @Test func newLengthsWaitForTheNextPhase() {
        var t = makeTimer()
        t.lengths.focus = 50
        #expect(t.text(at: noon) == "50:00")
        t.start(at: noon)
        t.lengths.focus = 10
        #expect(t.remaining(at: noon) == 3000)
        #expect(PomodoroTimer.Lengths(focus: 0, shortBreak: 999).focus == 1)
        #expect(PomodoroTimer.Lengths(focus: 0, shortBreak: 999).shortBreak == 180)
    }

    @Test func macSleepPausesFocusButNotBreaks() {
        var t = makeTimer()
        t.start(at: noon)
        t.macWillSleep(at: noon + 60)
        #expect(t.state == .paused(remaining: 1440))
        t.skip(at: noon + 60)
        t.macWillSleep(at: noon + 70)
        #expect(t.isRunning)
        #expect(t.update(at: noon + 7200) == .breakFinished)
    }
}

@Suite struct BlocklistTests {
    let list = Blocklist(lines: ["https://www.YouTube.com/", "reddit.com/r/all", "", "not a site", "hello", "youtube.com"])

    @Test func tidiesLines() { #expect(list.lines == ["youtube.com", "reddit.com/r/all"]) }

    @Test(arguments: ["https://youtube.com", "http://www.youtube.com/watch?v=1", "https://m.youtube.com/x", "https://YOUTUBE.com:443/a",
                      "https://youtube.com./", "https://old.reddit.com/r/all/top", "https://reddit.com/r/all?x=1"])
    func matches(url: String) { #expect(list.matches(url)) }

    @Test(arguments: ["https://notyoutube.com", "https://youtube.com.evil.org", "https://example.com/?u=youtube.com", "https://reddit.com/r/allies",
                      "https://reddit.com/", "file:///youtube.com", "chrome://newtab", "about:blank", "", "https://"])
    func ignores(url: String) { #expect(!list.matches(url)) }
}

@Suite struct ScreenGeometryTests {
    let frame = CGRect(x: 0, y: 0, width: 1512, height: 982)

    @Test func dockAndNotch() {
        // Hidden Dock, notched display.
        #expect(ScreenGeometry.area(frame: frame, visibleFrame: CGRect(x: 0, y: 0, width: 1512, height: 949), notchHeight: 32)
            == CGRect(x: 0, y: 0, width: 1512, height: 949))
        // Dock at the bottom, left and right.
        for visible in [CGRect(x: 0, y: 80, width: 1512, height: 869), CGRect(x: 80, y: 0, width: 1432, height: 949), CGRect(x: 0, y: 0, width: 1432, height: 949)] {
            #expect(ScreenGeometry.area(frame: frame, visibleFrame: visible, notchHeight: 32) == visible)
        }
        // Menu bar hidden: still below the notch.
        #expect(ScreenGeometry.area(frame: frame, visibleFrame: frame, notchHeight: 32).maxY == 950)
        // A second display, below and to the left of the main one.
        let second = CGRect(x: -1920, y: -200, width: 1920, height: 1080)
        #expect(ScreenGeometry.area(frame: second, visibleFrame: second, notchHeight: 0) == second)
    }

    @Test func homeDisplay() {
        let a = ScreenGeometry.Display(id: "a", isMain: true), b = ScreenGeometry.Display(id: "b", isMain: false)
        #expect(ScreenGeometry.home(chosen: "b", displays: [a, b]) == b)
        #expect(ScreenGeometry.home(chosen: "b", displays: [a]) == a)
        #expect(ScreenGeometry.home(chosen: nil, displays: [b, a]) == a)
        #expect(ScreenGeometry.home(chosen: nil, displays: []) == nil)
    }

    @Test func panelStaysOnScreen() {
        let size = CGSize(width: 300, height: 400)
        for x in stride(from: 0.0, through: 1384, by: 173) {
            for y in stride(from: 0.0, through: 821, by: 91) {
                let anchor = CGRect(x: x, y: y, width: 128, height: 128)
                let placed = CGRect(origin: ScreenGeometry.place(size, beside: anchor, in: frame), size: size)
                #expect(frame.contains(placed) && !placed.intersects(anchor))
            }
        }
    }
}

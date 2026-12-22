import CoreGraphics
import Foundation
import Testing
@testable import PomoCatCore

@Suite struct CatBrainTests {
    @Test func arrivesByFallingAndLanding() {
        var cat = makeCat()
        #expect(cat.story(until: .idle) == [.fall, .land, .idle])
        #expect(cat.origin.y == screen.minY)
    }

    @Test(arguments: 1...20 as ClosedRange<UInt64>)
    func fullTripAroundTheScreen(seed: UInt64) {
        var cat = makeCat(seed: seed)
        cat.run { $0.anim == .floorToWall }
        let left = cat.flipped
        let wall = left ? screen.minX : screen.maxX - 128
        #expect(cat.origin == CGPoint(x: wall, y: 0))
        cat.run { $0.anim == .climb }
        #expect(cat.flipped == left && cat.origin.x == wall)
        cat.run { $0.anim == .wallToCeiling }
        #expect(cat.flipped == left && cat.origin == CGPoint(x: wall, y: screen.maxY - 128))
        cat.run { $0.anim == .hang }
        #expect(cat.flipped != left && cat.origin.x == wall)
        cat.run { $0.anim != .hang }
        #expect(cat.anim == .fall)
        #expect(left ? cat.origin.x > wall : cat.origin.x < wall)
        #expect(cat.story(until: .idle) == [.fall, .land, .idle])
    }

    @Test(arguments: 1...10 as ClosedRange<UInt64>)
    func neverLeavesHisArea(seed: UInt64) {
        let area = CGRect(x: -1200, y: 340, width: 700, height: 410)
        var cat = CatBrain(sheet: realSheet, scale: 2, area: area, random: Seeded(state: seed))
        var time = 0.0
        while time < 1800 {
            let step = cat.isFalling ? 1.0 / 120 : cat.timeToNextFrame
            cat.tick(step)
            time += max(step, 0.001)
            #expect(area.contains(CGRect(origin: cat.origin, size: cat.size)))
            if [.idle, .walk, .hover, .land, .floorToWall].contains(cat.anim) { #expect(cat.origin.y == area.minY) }
            if [.hang, .wallToCeiling].contains(cat.anim) { #expect(cat.origin.y == area.maxY - 128) }
        }
    }

    @Test func turnsAroundWhenNotClimbing() {
        var cat = makeCat(climbs: false)
        var directions = Set<Bool>()
        cat.run(for: 3600) { cat in
            if cat.anim == .walk { directions.insert(cat.flipped) }
            #expect(cat.anim != .floorToWall)
            return false
        }
        #expect(directions.count == 2)
    }

    @Test func stepsMatchMovePerFrameTimesScale() throws {
        for step in [2, 5] as [CGFloat] {
            let sheet = try SpriteSheet(json: editedJSON("walk", ["movePerFrame": [Double(step), 0]]))
            var cat = makeCat(sheet: sheet, area: CGRect(x: 0, y: 0, width: 5000, height: 600))
            cat.run { $0.anim == .walk }
            let x = cat.origin.x
            cat.tick(cat.timeToNextFrame)
            #expect(abs(cat.origin.x - x) == step * 2)
        }
    }

    @Test func timingComesFromTheJSON() throws {
        let sheet = try SpriteSheet(json: editedJSON("land", ["durationsMs": [500, 90, 110, 120]]))
        var cat = makeCat(sheet: sheet)
        cat.run { $0.anim == .land }
        #expect(abs(cat.timeToNextFrame - 0.5) < 0.001)
        cat.tick(0.49)
        #expect(cat.frame == 0)
        cat.tick(0.02)
        #expect(cat.frame == 1)
    }

    @Test func nextComesFromTheJSON() throws {
        let sheet = try SpriteSheet(json: editedJSON("wall_to_ceiling", ["next": "hang"]))
        var cat = makeCat(sheet: sheet)
        cat.run { $0.anim == .wallToCeiling }
        let side = cat.flipped
        cat.run { $0.anim == .hang }
        #expect(cat.flipped == side)
    }

    // MARK: Hover

    @Test(arguments: [(Anim.idle, Anim.hover), (.walk, .hover), (.climb, .hoverClimb), (.hang, .hoverHang)])
    func hoverPlaysHeartsOnceThenResumes(doing: Anim, reaction: Anim) {
        var cat = makeCat()
        cat.run { $0.anim == doing && $0.frame == 3 }
        let before = cat
        cat.setPointerOver(true)
        #expect(cat.anim == reaction && cat.frame == 0)
        var frames: [Int] = []
        for _ in 0..<80 { frames.append(cat.frame); cat.tick(cat.timeToNextFrame) }
        let a = realSheet[reaction]
        #expect(Array(frames.prefix(a.frames)) == Array(0..<a.frames))
        #expect(frames.dropFirst(a.frames).allSatisfy { $0 >= a.loopFrom })
        #expect(cat.origin == before.origin)
        cat.setPointerOver(false)
        #expect(cat.anim == doing && cat.frame == 3 && cat.origin == before.origin && cat.flipped == before.flipped)
    }

    @Test func hoverDuringACornerWaitsForIt() {
        var cat = makeCat()
        cat.run { $0.anim == .floorToWall }
        cat.setPointerOver(true)
        #expect(cat.anim == .floorToWall)
        cat.run(for: 5) { $0.isHovering }
        #expect(cat.anim == .hoverClimb)
    }

    @Test func pettingASleepingCat() {
        var cat = makeCat()
        cat.run { $0.anim == .idle }
        cat.setSleeping(true)
        cat.run { $0.anim == .sleep && $0.frame > realSheet[.sleep].loopFrom }
        cat.setPointerOver(true)
        #expect(cat.anim == .hover)
        cat.run(for: 5) { _ in false }
        #expect(cat.anim == .hover)
        cat.setPointerOver(false)
        #expect(cat.anim == .sleep && cat.frame == realSheet[.sleep].loopFrom)
        cat.setPointerOver(true)
        cat.setSleeping(false)
        #expect(cat.anim == .idle)
    }

    // MARK: Moods

    static let places: [Anim] = [.idle, .walk, .floorToWall, .climb, .wallToCeiling, .hang]

    @Test(arguments: places, [Anim.angry, .sleep, .celebrate])
    func moodsHappenOnTheFloor(place: Anim, mood: Anim) {
        for hovered in [false, true] {
            var cat = makeCat()
            cat.run { $0.anim == place }
            if hovered { cat.setPointerOver(true) }
            switch mood {
            case .angry: cat.setAngry(true)
            case .sleep: cat.setSleeping(true)
            default: cat.celebrate()
            }
            let offFloor = [.climb, .wallToCeiling, .hang].contains(place)
            #expect(cat.story(until: mood) == (offFloor ? [.fall, .land, mood] : [mood]))
            #expect(cat.origin.y == screen.minY)
        }
    }

    @Test func angryLastsUntilTheSiteIsLeft() {
        var cat = makeCat()
        cat.run { $0.anim == .idle }
        cat.setAngry(true)
        cat.setPointerOver(true)
        cat.run(for: 60) { $0.anim != .angry }
        #expect(cat.anim == .angry && cat.frame >= realSheet[.angry].loopFrom)
        cat.setAngry(false)
        #expect(cat.anim == .idle)
    }

    @Test func angryOncePlaysAllTheWayThrough() {
        var cat = makeCat()
        cat.run { $0.anim == .hang }
        cat.angryOnce()
        cat.setAngry(true)
        cat.setAngry(false)
        #expect(cat.story(until: .angry) == [.fall, .land, .angry])
        var frames: [Int] = []
        cat.run { if $0.anim == .angry { frames.append($0.frame) }; return $0.anim != .angry }
        #expect(frames == Array(0..<realSheet[.angry].frames))
        #expect(cat.anim == .idle)
    }

    @Test func celebratesThenSleepsThenWakes() {
        var cat = makeCat()
        cat.run { $0.anim == .climb }
        cat.celebrate()
        cat.setSleeping(true)
        #expect(cat.story(until: .sleep) == [.fall, .land, .celebrate, .sleep])
        cat.run(for: 60) { $0.anim != .sleep }
        #expect(cat.anim == .sleep)
        cat.setSleeping(false)
        #expect(cat.anim == .idle)
    }

    @Test func angryBeatsSleep() {
        var cat = makeCat()
        cat.run { $0.anim == .idle }
        cat.setSleeping(true)
        cat.setAngry(true)
        #expect(cat.anim == .angry)
        cat.setAngry(false)
        #expect(cat.anim == .sleep)
    }

    // MARK: Surroundings

    @Test func followsTheDock() {
        var cat = makeCat()
        cat.run { $0.anim == .idle }
        cat.setArea(CGRect(x: 0, y: 80, width: 800, height: 520))
        #expect(cat.origin.y == 80 && cat.anim == .idle)
        cat.setArea(screen)
        #expect(cat.story(until: .idle) == [.fall, .land, .idle])
        #expect(cat.origin.y == 0)
    }

    @Test func staysOnTheWallAndCeilingWhenTheyMove() {
        let smaller = CGRect(x: 50, y: 0, width: 600, height: 400)
        for place in [Anim.climb, .hang] {
            var cat = makeCat()
            cat.run { $0.anim == place }
            cat.setArea(smaller)
            #expect(cat.anim == place && smaller.contains(CGRect(origin: cat.origin, size: cat.size)))
            if place == .climb { #expect(cat.origin.x == (cat.flipped ? smaller.minX : smaller.maxX - cat.size.width)) }
            if place == .hang { #expect(cat.origin.y == smaller.maxY - cat.size.height) }
        }
    }

    @Test(arguments: [1, 1.5] as [CGFloat], [Anim.idle, .walk, .sleep, .floorToWall, .climb, .hoverClimb, .wallToCeiling, .hang, .fall])
    func changingSizeKeepsHisGrip(scale: CGFloat, place: Anim) {
        for seed in 1...6 as ClosedRange<UInt64> {
            var cat = makeCat(seed: seed)
            if place == .sleep { cat.setSleeping(true) }
            cat.run { $0.anim == (place == .hoverClimb ? .climb : place) }
            if place == .hoverClimb { cat.setPointerOver(true) }
            let middle = cat.origin.x + cat.size.width / 2
            for new in [scale, 2, scale] {
                cat.setScale(new)
                #expect(cat.anim == place && cat.size.width == 64 * new)
                #expect(screen.contains(CGRect(origin: cat.origin, size: cat.size)))
                switch place {
                case .floorToWall, .climb, .hoverClimb, .wallToCeiling:
                    #expect(cat.origin.x == (cat.flipped ? screen.minX : screen.maxX - cat.size.width))
                case .hang: #expect(cat.origin.y == screen.maxY - cat.size.height)
                case .fall: break
                default: #expect(cat.origin.y == screen.minY && abs(cat.origin.x + cat.size.width / 2 - middle) <= 32)
                }
            }
            // Steps shrink with him, so his paws still don't slide.
            if place == .walk {
                let x = cat.origin.x
                cat.tick(cat.timeToNextFrame)
                if cat.anim == .walk { #expect(abs(cat.origin.x - x) <= realSheet[.walk].move.dx * scale) }
            }
        }
    }

    @Test func aLongGapDoesNotTeleportHim() {
        var cat = makeCat(area: CGRect(x: 0, y: 0, width: 5000, height: 600))
        cat.run { $0.anim == .walk }
        let x = cat.origin.x
        cat.tick(36_000)
        #expect(abs(cat.origin.x - x) <= 40)
    }
}

import CoreGraphics
import Foundation
import Testing
@testable import PomoCatCore

/// `makeCat` draws at 2x in an 800x600 area, so his cell is 128 and one sprite pixel is 2 points.
@Suite struct DraggingTests {
    static let rightWall = screen.maxX - 128, top = screen.maxY - 128

    /// Where the pointer is when he hangs with his cell's bottom left at `origin`.
    func hand(_ origin: CGPoint, scale: CGFloat = 2) -> CGPoint {
        CGPoint(x: origin.x + 32 * scale, y: origin.y + (64 - 22) * scale)
    }

    /// Picked up and settled in the hand with his cell at `origin`.
    func held(at origin: CGPoint, seed: UInt64 = 1, area: CGRect = screen) -> CatBrain {
        var cat = makeCat(seed: seed, area: area)
        cat.run { $0.anim == .idle }
        cat.pickUp(at: hand(origin))
        cat.tick(0.06)
        #expect(cat.isHeld && cat.origin == origin)
        return cat
    }

    func dropped(at origin: CGPoint, seed: UInt64 = 1) -> CatBrain {
        var cat = held(at: origin, seed: seed)
        cat.letGo()
        return cat
    }

    func setMood(_ mood: Anim, _ cat: inout CatBrain) {
        switch mood {
        case .angry: cat.setAngry(true)
        case .sleep: cat.setSleeping(true)
        default: cat.celebrate()
        }
    }

    /// Runs in small steps until `end`, checking he never jumps or leaves his area. Returns what he played.
    func smoothly(_ cat: inout CatBrain, until end: Anim) -> [Anim] {
        var seen = [cat.anim]
        for _ in 0..<20_000 where cat.anim != end {
            let before = cat
            cat.tick(0.002)
            #expect(abs(cat.origin.x - before.origin.x) <= 8 && abs(cat.origin.y - before.origin.y) <= 8, "\(before.anim) to \(cat.anim)")
            #expect(cat.area.contains(CGRect(origin: cat.origin, size: cat.size)))
            if seen.last != cat.anim { seen.append(cat.anim) }
        }
        #expect(cat.anim == end)
        return seen
    }

    static let edges: [(CGPoint, Anim)] = [
        (CGPoint(x: rightWall - 30, y: 250), .floorToWall), (CGPoint(x: 30, y: 250), .floorToWall),
        (CGPoint(x: 200, y: top - 30), .wallToCeiling), (CGPoint(x: 450, y: top - 30), .wallToCeiling),
    ]
    static let moods: [Anim] = [.angry, .sleep, .celebrate]

    // MARK: Picking him up

    @Test(arguments: [Anim.idle, .walk, .floorToWall, .climb, .wallToCeiling, .hang, .fall, .land, .angry, .sleep, .celebrate,
                      .hover, .hoverClimb, .hoverHang])
    func hangsByTheNeckFromAnywhere(place: Anim) {
        for seed in 1...6 as ClosedRange<UInt64> {
            var cat = makeCat(seed: seed)
            switch place {
            case .fall: cat.tick(0.1)
            case .angry, .sleep, .celebrate: setMood(place, &cat)
            case .hoverClimb: cat.run { $0.anim == .climb }; cat.setPointerOver(true)
            case .hoverHang: cat.run { $0.anim == .hang }; cat.setPointerOver(true)
            case .hover: cat.run { $0.anim == .idle }; cat.setPointerOver(true)
            default: break
            }
            cat.run { $0.anim == place }
            let start = cat.origin, pointer = CGPoint(x: 400, y: 300)
            let target = CGPoint(x: 400 - 64, y: 300 + 44 - 128)
            cat.pickUp(at: pointer)
            #expect(cat.anim == .fall && cat.isHeld && cat.origin == start)
            cat.tick(0.03)
            let left = hypot(cat.origin.x - target.x, cat.origin.y - target.y), whole = hypot(start.x - target.x, start.y - target.y)
            #expect(left > 0 && left < whole)
            cat.tick(0.031)
            #expect(cat.origin == target)

            // No gravity, and the fall frames keep looping.
            var frames = Set<Int>()
            for _ in 0..<100 {
                cat.tick(0.05)
                frames.insert(cat.frame)
                #expect(cat.anim == .fall && cat.origin == target)
            }
            #expect(frames.count == realSheet[.fall].frames)
        }
    }

    @Test func followsTheHand() {
        var cat = held(at: CGPoint(x: 300, y: 200))
        for place in [CGPoint(x: 310, y: 205), CGPoint(x: 500, y: 400), CGPoint(x: 5, y: 3)] {
            cat.carry(to: hand(place))
            #expect(cat.origin == place)
        }
    }

    @Test func staysInsideHisArea() {
        var cat = held(at: CGPoint(x: 300, y: 200))
        for (pointer, place) in [(CGPoint(x: -500, y: -500), CGPoint(x: 0, y: 0)), (CGPoint(x: 5000, y: 5000), CGPoint(x: Self.rightWall, y: Self.top))] {
            cat.carry(to: pointer)
            #expect(cat.origin == place)
        }
        // Also while he's still being eased over.
        var early = makeCat()
        early.run { $0.anim == .hang }
        early.pickUp(at: CGPoint(x: 5000, y: 5000))
        for _ in 0..<40 {
            early.tick(0.002)
            #expect(screen.contains(CGRect(origin: early.origin, size: early.size)))
        }
    }

    @Test func pickingUpTwiceOrLettingGoOfNothingIsHarmless() {
        var cat = makeCat()
        cat.run { $0.anim == .climb }
        let y = cat.origin.y
        cat.letGo()
        cat.carry(to: .zero)
        #expect(cat.anim == .climb && cat.origin.y == y)
        cat = held(at: CGPoint(x: 300, y: 200))
        cat.pickUp(at: .zero)
        #expect(cat.origin == CGPoint(x: 300, y: 200))
    }

    // MARK: Letting go

    @Test(arguments: 1...10 as ClosedRange<UInt64>)
    func inTheOpenHeFallsLandsAndCarriesOn(seed: UInt64) {
        var cat = dropped(at: CGPoint(x: 300, y: 300), seed: seed)
        #expect(!cat.isHeld)
        #expect(smoothly(&cat, until: .walk) == [.fall, .land, .walk])
        #expect(cat.origin == CGPoint(x: 300, y: 0))
        // Only that landing skips the rest.
        cat.run { $0.anim == .fall }
        #expect(cat.story(until: .idle) == [.fall, .land, .idle])
    }

    @Test func putDownOnTheFloor() {
        var cat = dropped(at: CGPoint(x: 300, y: 0))
        #expect(smoothly(&cat, until: .walk) == [.fall, .land, .walk])
    }

    @Test(arguments: [false, true])
    func grabsTheWall(left: Bool) {
        let wall = left ? 0 : Self.rightWall
        var cat = dropped(at: CGPoint(x: left ? 50 : Self.rightWall - 50, y: 250))
        #expect(cat.anim == .floorToWall && cat.frame == 3 && cat.flipped == left && cat.origin.y == 250)
        cat.tick(0.02)
        #expect(cat.origin.x != wall && cat.origin.y == 250)
        cat.tick(0.026)
        #expect(cat.origin.x == wall && cat.origin.y > 249)
        #expect(smoothly(&cat, until: .climb) == [.floorToWall, .climb])
        #expect(cat.flipped == left && cat.origin == CGPoint(x: wall, y: 250 - 14))
        #expect(smoothly(&cat, until: .hang) == [.climb, .wallToCeiling, .hang])
    }

    @Test func wallLimits() {
        for (x, y, grabs) in [(64, 250, true), (65, 250, false), (0, 41, true), (0, 40, false), (64, 41, true)] as [(CGFloat, CGFloat, Bool)] {
            #expect((dropped(at: CGPoint(x: x, y: y)).anim == .floorToWall) == grabs, "\(x) \(y)")
            #expect((dropped(at: CGPoint(x: Self.rightWall - x, y: y)).anim == .floorToWall) == grabs, "right \(x) \(y)")
        }
    }

    @Test(arguments: [200, 450] as [CGFloat])
    func grabsTheCeiling(x: CGFloat) {
        var cat = dropped(at: CGPoint(x: x, y: Self.top - 50))
        #expect(cat.anim == .wallToCeiling && cat.frame == 4)
        cat.tick(0.02)
        #expect(cat.origin.y > Self.top - 50 && cat.origin.y < Self.top)
        cat.tick(0.026)
        #expect(cat.origin == CGPoint(x: x, y: Self.top))
        #expect(smoothly(&cat, until: .hang) == [.wallToCeiling, .hang])
        #expect(cat.origin == CGPoint(x: x, y: Self.top))
        let goesLeft = x > Self.rightWall / 2
        #expect(cat.flipped == goesLeft)
        cat.run(for: 2) { _ in false }
        #expect(goesLeft ? cat.origin.x < x : cat.origin.x > x)
    }

    @Test func ceilingLimits() {
        #expect(dropped(at: CGPoint(x: 300, y: Self.top - 64)).anim == .wallToCeiling)
        #expect(dropped(at: CGPoint(x: 300, y: Self.top - 65)).anim == .fall)
    }

    @Test func ceilingDirectionFollowsTheJSON() throws {
        let sheet = try SpriteSheet(json: editedJSON("wall_to_ceiling", ["next": "hang"]))
        var cat = makeCat(sheet: sheet)
        cat.pickUp(at: hand(CGPoint(x: 450, y: Self.top)))
        cat.tick(0.06)
        cat.letGo()
        cat.run { $0.anim == .hang }
        #expect(cat.flipped)
    }

    @Test func inACornerTheNearerEdgeWins() {
        for (side, below, anim) in [(20, 40, .floorToWall), (40, 20, .wallToCeiling), (0, 0, .floorToWall), (64, 65, .floorToWall), (65, 64, .wallToCeiling)] as [(CGFloat, CGFloat, Anim)] {
            #expect(dropped(at: CGPoint(x: side, y: Self.top - below)).anim == anim, "left \(side) \(below)")
            #expect(dropped(at: CGPoint(x: Self.rightWall - side, y: Self.top - below)).anim == anim, "right \(side) \(below)")
        }
    }

    @Test func canBePickedUpAgainWhileGrabbing() {
        for (place, _) in Self.edges {
            var cat = dropped(at: place)
            cat.tick(0.03)
            cat.pickUp(at: hand(CGPoint(x: 300, y: 200)))
            cat.tick(0.06)
            #expect(cat.anim == .fall && cat.origin == CGPoint(x: 300, y: 200))
            cat.letGo()
            #expect(smoothly(&cat, until: .walk) == [.fall, .land, .walk])
        }
    }

    @Test func holdingHimDoesNotCountAsPetting() {
        var cat = makeCat()
        cat.run { $0.anim == .climb }
        cat.setPointerOver(true)
        cat.pickUp(at: hand(CGPoint(x: 0, y: 250)))
        cat.tick(0.1)
        cat.letGo()
        #expect(smoothly(&cat, until: .climb) == [.floorToWall, .climb])
        cat.tick(1)
        #expect(cat.anim == .climb)
    }

    // MARK: Moods

    @Test(arguments: moods, [CGPoint(x: 0, y: 250), CGPoint(x: 300, y: top), CGPoint(x: 300, y: 250), CGPoint(x: 300, y: 0)])
    func moodsWaitWhileHeldAndSkipTheGrab(mood: Anim, place: CGPoint) {
        var cat = held(at: place)
        setMood(mood, &cat)
        cat.tick(1)
        #expect(cat.isHeld && cat.anim == .fall && cat.origin == place)
        cat.letGo()
        #expect(cat.anim == .fall)
        #expect(smoothly(&cat, until: mood) == [.fall, .land, mood])
        #expect(cat.origin == CGPoint(x: place.x, y: 0))
    }

    @Test(arguments: moods)
    func moodHeHadWhenPickedUpComesBack(mood: Anim) {
        var cat = makeCat()
        cat.run { $0.anim == .idle }
        setMood(mood, &cat)
        #expect(cat.anim == mood)
        cat.pickUp(at: hand(CGPoint(x: 0, y: 250)))
        cat.tick(0.5)
        #expect(cat.anim == .fall && cat.isHeld)
        cat.letGo()
        #expect(smoothly(&cat, until: mood) == [.fall, .land, mood])
    }

    @Test func aMoodThatEndsWhileHeldIsForgotten() {
        var cat = held(at: CGPoint(x: 0, y: 250))
        cat.setAngry(true)
        cat.setSleeping(true)
        cat.setAngry(false)
        cat.setSleeping(false)
        #expect(cat.isHeld && cat.anim == .fall)
        cat.letGo()
        #expect(cat.anim == .floorToWall)
    }

    @Test(arguments: moods, edges.indices)
    func aMoodDuringAGrabMakesHimFallFirst(mood: Anim, edge: Int) {
        for delay in [0, 0.02, 0.1, 0.17] {
            var cat = dropped(at: Self.edges[edge].0)
            cat.tick(delay)
            #expect(cat.anim == Self.edges[edge].1)
            let y = cat.origin.y
            setMood(mood, &cat)
            #expect(cat.anim == .fall && cat.origin.y == y)
            #expect(smoothly(&cat, until: mood) == [.fall, .land, mood])
        }
    }

    // MARK: Area, display and size changes

    static let changes: [(inout CatBrain) -> Void] = [
        { $0.setArea(CGRect(x: 0, y: 80, width: 800, height: 520)) },
        { $0.setArea(CGRect(x: 0, y: -100, width: 900, height: 700)) },
        { $0.dropIn(to: CGRect(x: 0, y: -50, width: 1200, height: 900)) },
        { $0.setScale(1) },
        { $0.setScale(1.5) },
    ]

    @Test(arguments: changes.indices)
    func changesDoNotDropHimWhileHeld(change: Int) {
        for wait in [0.02, 0.5] {
            var cat = makeCat()
            cat.run { $0.anim == .idle }
            let pointer = CGPoint(x: 400, y: 300)
            cat.pickUp(at: pointer)
            cat.tick(wait)
            Self.changes[change](&cat)
            #expect(cat.isHeld && cat.anim == .fall)
            cat.tick(0.06)
            #expect(hand(cat.origin, scale: cat.scale) == pointer)
        }
    }

    @Test func carriedToADisplayElsewhereHeWaitsAtItsEdge() {
        var cat = held(at: CGPoint(x: 300, y: 200))
        let other = CGRect(x: 2000, y: 0, width: 800, height: 600)
        cat.dropIn(to: other)
        #expect(cat.isHeld && cat.origin == CGPoint(x: 2000, y: 200))
        cat.carry(to: hand(CGPoint(x: 2300, y: 250)))
        #expect(cat.origin == CGPoint(x: 2300, y: 250))
    }

    @Test(arguments: edges.indices)
    func areaAndSizeChangesDuringAGrabKeepHisPlace(edge: Int) {
        let (place, anim) = Self.edges[edge]
        for delay in [0, 0.02, 0.1] {
            for area in [CGRect(x: 0, y: 80, width: 800, height: 520), CGRect(x: 0, y: -100, width: 800, height: 700)] {
                var cat = dropped(at: place)
                cat.tick(delay)
                let before = cat.origin
                cat.setArea(area)
                #expect(cat.anim == anim && cat.origin == before)
                #expect(smoothly(&cat, until: anim == .floorToWall ? .climb : .hang).count == 2)
                #expect(cat.origin.y == (anim == .floorToWall ? 250 - 14 : Self.top))
            }
            for scale in [1, 1.5] as [CGFloat] {
                var cat = dropped(at: place)
                cat.tick(delay)
                let before = cat.origin.y
                cat.setScale(scale)
                #expect(cat.anim == anim)
                if anim == .floorToWall { #expect(cat.origin.y == before) }
                cat.tick(0.046)
                if anim == .floorToWall {
                    #expect(cat.origin.x == (cat.flipped ? 0 : screen.maxX - cat.size.width))
                } else {
                    #expect(cat.origin.y == screen.maxY - cat.size.height && abs(cat.origin.x + cat.size.width / 2 - place.x - 64) <= 1)
                }
                cat.run { $0.anim != anim }
                #expect(cat.anim == (anim == .floorToWall ? .climb : .hang))
            }
        }
    }

    @Test func movingWallAndCeilingAreStillCaught() {
        let smaller = CGRect(x: 0, y: 0, width: 700, height: 500)
        for (place, anim) in [Self.edges[0], Self.edges[2]] {
            var cat = dropped(at: place)
            cat.tick(0.02)
            cat.setArea(smaller)
            #expect(cat.anim == anim)
            cat.run { $0.anim != anim }
            if anim == .floorToWall { #expect(cat.origin == CGPoint(x: smaller.maxX - 128, y: 250 - 14)) }
            else { #expect(cat.origin == CGPoint(x: place.x, y: smaller.maxY - 128)) }
        }
    }

    @Test(arguments: 1...8 as ClosedRange<UInt64>)
    func handlingHimAtRandomNeverBreaksHim(seed: UInt64) {
        var random = Seeded(state: seed &* 977)
        var cat = makeCat(seed: seed)
        for _ in 0..<4000 {
            let point = CGPoint(x: .random(in: -100...900, using: &random), y: .random(in: -100...700, using: &random))
            switch Int.random(in: 0..<24, using: &random) {
            case 0...2: cat.pickUp(at: point)
            case 3...5: cat.carry(to: point)
            case 6...8: cat.letGo()
            case 9: cat.setAngry(.random(using: &random))
            case 10: cat.setSleeping(.random(using: &random))
            case 11: cat.celebrate()
            case 12: cat.angryOnce()
            case 13: cat.setPointerOver(.random(using: &random))
            case 14: cat.setScale([1, 1.5, 2].randomElement(using: &random)!)
            case 15: cat.setArea(CGRect(x: 0, y: .random(in: 0...80, using: &random), width: 800, height: 500))
            case 16: cat.dropIn(to: screen)
            default: cat.tick(.random(in: 0...0.4, using: &random))
            }
            #expect(cat.area.contains(CGRect(origin: cat.origin, size: cat.size)))
            if cat.isHeld { #expect(cat.anim == .fall) }
            if [.angry, .sleep, .celebrate, .idle, .walk, .land, .hover].contains(cat.anim) { #expect(cat.origin.y == cat.area.minY) }
        }
        cat.letGo()
        cat.setAngry(false)
        cat.setSleeping(false)
        #expect(cat.run { $0.anim == .hang })
    }
}

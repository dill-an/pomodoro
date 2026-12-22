import CoreGraphics
import Foundation

/// Decides what the cat does and where he is. Knows nothing about windows or clocks:
/// call `tick` with the time that passed, then draw `anim`, `frame`, `flipped` at `origin`.
public struct CatBrain {
    public struct Tuning {
        public var idle: ClosedRange<TimeInterval> = 5...20
        public var walk: ClosedRange<TimeInterval> = 3...8
        public var hang: ClosedRange<TimeInterval> = 5...20
        /// Chance that a walk is a trip to the wall for a climb.
        public var climbTrip = 0.35
        /// Chance of climbing when an ordinary walk happens to reach a wall.
        public var climbAtWall = 0.5
        /// Chance of turning around after each full walk cycle.
        public var turn = 0.1
        public var gravity: CGFloat = 2400
        public init() {}
    }

    private struct AnyRandom: RandomNumberGenerator {
        var base: any RandomNumberGenerator
        mutating func next() -> UInt64 { base.next() }
    }

    private struct Paused { let anim: Anim; let frame: Int; let elapsed: TimeInterval }

    public let sheet: SpriteSheet
    /// Points per sprite pixel.
    public private(set) var scale: CGFloat
    public var tuning: Tuning
    /// Where he may go, in screen points with y pointing up.
    public private(set) var area: CGRect

    public private(set) var anim: Anim = .fall
    public private(set) var frame = 0
    /// Art faces right and uses the right wall. Flipped means left.
    public private(set) var flipped = false
    /// Bottom-left corner of his cell.
    public private(set) var origin: CGPoint

    private var elapsed: TimeInterval = 0
    private var activityLeft: TimeInterval = 0
    private var headingForWall = false
    private var fallSpeed: CGFloat = 0

    private var wantsAngry = false
    private var angryPassOwed = false
    private var wantsSleep = false
    private var celebrationOwed = false
    private var pointerOver = false
    private var hoverOwed = false
    private var paused: Paused?
    private var random: AnyRandom

    public init(sheet: SpriteSheet, scale: CGFloat, area: CGRect, tuning: Tuning = .init(),
                random: any RandomNumberGenerator = SystemRandomNumberGenerator()) {
        self.sheet = sheet
        self.scale = scale
        self.area = area
        self.tuning = tuning
        self.random = AnyRandom(base: random)
        origin = .zero
        dropIn(to: area)
    }

    public var size: CGSize { CGSize(width: sheet.cell.width * scale, height: sheet.cell.height * scale) }
    public var isFalling: Bool { anim == .fall }
    public var isHovering: Bool { [.hover, .hoverClimb, .hoverHang].contains(anim) }
    public var timeToNextFrame: TimeInterval { max(0, sheet[anim].durations[frame] - elapsed) }

    private var floorY: CGFloat { area.minY }
    private var ceilingY: CGFloat { max(area.minY, area.maxY - size.height) }
    private var leftX: CGFloat { area.minX }
    private var rightX: CGFloat { max(area.minX, area.maxX - size.width) }

    // MARK: Requests

    public mutating func setAngry(_ on: Bool) {
        guard on != wantsAngry else { return }
        wantsAngry = on
        settle()
    }

    /// Plays angry through at least once, even if the site is already gone.
    public mutating func angryOnce() {
        angryPassOwed = true
        settle()
    }

    public mutating func setSleeping(_ on: Bool) {
        guard on != wantsSleep else { return }
        wantsSleep = on
        settle()
    }

    public mutating func celebrate() {
        celebrationOwed = true
        settle()
    }

    public mutating func setPointerOver(_ over: Bool) {
        guard over != pointerOver else { return }
        pointerOver = over
        hoverOwed = over
        if over { startHoverIfPossible() } else if isHovering { endHover() }
    }

    // MARK: Surroundings

    /// The same display changed shape, e.g. the Dock moved.
    public mutating func setArea(_ new: CGRect) {
        guard new != area else { return }
        area = new
        fitIntoArea()
    }

    /// Grows or shrinks around his middle, staying on whatever he's holding on to.
    public mutating func setScale(_ new: CGFloat) {
        guard new != scale else { return }
        origin.x += sheet.cell.width * (scale - new) / 2
        if anim == .fall { origin.y += sheet.cell.height * (scale - new) / 2 }
        scale = new
        origin.x.round()
        fitIntoArea()
    }

    private mutating func fitIntoArea() {
        origin.x = min(max(origin.x, leftX), rightX)
        switch anim {
        case .climb, .hoverClimb, .wallToCeiling, .floorToWall:
            origin.x = flipped ? leftX : rightX
            origin.y = anim == .floorToWall ? floorY : anim == .wallToCeiling ? ceilingY : min(max(origin.y, floorY), ceilingY)
        case .hang, .hoverHang:
            origin.y = ceilingY
        case .fall:
            origin.y = min(max(origin.y, floorY), ceilingY)
        default:
            if origin.y > floorY { startFall() } else { origin.y = floorY }
        }
    }

    /// He arrives on a display from the top.
    public mutating func dropIn(to new: CGRect) {
        area = new
        origin = CGPoint(x: (leftX + (rightX - leftX) * CGFloat.random(in: 0.2...0.8, using: &random)).rounded(), y: ceilingY)
        flipped = Bool.random(using: &random)
        startFall()
    }

    // MARK: Time

    public mutating func tick(_ dt: TimeInterval) {
        // After a long gap (Mac asleep, cat hidden) he carries on from where he was.
        var left = min(max(dt, 0), 1)
        while left > 0 {
            let step = min(left, timeToNextFrame)
            elapsed += step
            left -= step
            activityLeft -= isHovering ? 0 : step
            if anim == .fall, dropped(by: step) { continue }
            if timeToNextFrame <= 1e-6 { nextFrame() }
        }
    }

    private mutating func dropped(by step: TimeInterval) -> Bool {
        fallSpeed += tuning.gravity * step
        origin.y -= fallSpeed * step
        guard origin.y <= floorY else { return false }
        origin.y = floorY
        play(.land)
        return true
    }

    private mutating func nextFrame() {
        let a = sheet[anim]
        elapsed = 0
        origin.x += a.move.dx * scale * (flipped ? -1 : 1)
        origin.y -= a.move.dy * scale
        frame += 1
        let finished = frame == a.frames
        if finished {
            if anim == .angry { angryPassOwed = false }
            if a.loop {
                frame = a.loopFrom
            } else {
                if a.next?.flipped == true { flipped.toggle() }
                begin(a.next?.anim ?? .idle)
            }
        }
        reachEdges()
        if finished { settle() }
        roam(cycleEnded: finished)
        if hoverOwed { startHoverIfPossible() }
    }

    // MARK: Moving around

    private mutating func reachEdges() {
        let hitSide = flipped ? origin.x <= leftX : origin.x >= rightX
        switch anim {
        case .walk where hitSide:
            origin.x = flipped ? leftX : rightX
            if headingForWall || chance(tuning.climbAtWall) {
                play(.floorToWall)
            } else {
                flipped.toggle()
            }
        case .climb where origin.y >= ceilingY:
            origin.y = ceilingY
            play(.wallToCeiling)
        case .hang where hitSide:
            origin.x = flipped ? leftX : rightX
            startFall()
        default:
            break
        }
    }

    private mutating func roam(cycleEnded: Bool) {
        switch anim {
        case .idle where activityLeft <= 0:
            flipped = Bool.random(using: &random)
            begin(.walk)
        case .walk where headingForWall:
            break
        case .walk where activityLeft <= 0:
            begin(.idle)
        case .walk where cycleEnded && chance(tuning.turn):
            flipped.toggle()
        case .hang where activityLeft <= 0:
            startFall()
        default:
            break
        }
    }

    /// Starts an activity with a fresh random length.
    private mutating func begin(_ new: Anim) {
        play(new)
        switch new {
        case .idle: activityLeft = .random(in: tuning.idle, using: &random)
        case .walk:
            activityLeft = .random(in: tuning.walk, using: &random)
            headingForWall = chance(tuning.climbTrip)
        case .hang: activityLeft = .random(in: tuning.hang, using: &random)
        default: break
        }
    }

    private mutating func play(_ new: Anim) {
        anim = new
        frame = 0
        elapsed = 0
        paused = nil
    }

    private mutating func startFall() {
        play(.fall)
        fallSpeed = 0
    }

    private mutating func chance(_ p: Double) -> Bool { Double.random(in: 0..<1, using: &random) < p }

    // MARK: Moods

    /// Angry beats celebrate beats sleep. All three happen on the floor, so he falls and lands first.
    private mutating func settle() {
        if anim == .fall || anim == .land { return }
        let mood: Anim? = wantsAngry || angryPassOwed ? .angry : celebrationOwed || anim == .celebrate ? .celebrate : wantsSleep ? .sleep : nil

        guard let mood else {
            if anim == .angry || anim == .sleep || (isHovering && paused?.anim == .sleep) { begin(.idle) }
            return
        }
        if anim == mood && !(mood == .celebrate && celebrationOwed) { return }
        // Being petted in his sleep doesn't count as leaving it.
        if mood == .sleep && isHovering && paused?.anim == .sleep { return }
        switch anim {
        case .climb, .hoverClimb, .wallToCeiling, .hang, .hoverHang:
            startFall()
        default:
            if mood == .celebrate { celebrationOwed = false }
            hoverOwed = false
            play(mood)
        }
    }

    // MARK: Hover

    private mutating func startHoverIfPossible() {
        let reaction: Anim
        switch anim {
        case .idle, .walk, .sleep: reaction = .hover
        case .climb: reaction = .hoverClimb
        case .hang: reaction = .hoverHang
        default: return
        }
        hoverOwed = false
        let was = Paused(anim: anim, frame: frame, elapsed: elapsed)
        play(reaction)
        paused = was
    }

    private mutating func endHover() {
        guard let was = paused else { return begin(.idle) }
        play(was.anim)
        if was.anim == .sleep {
            frame = sheet[.sleep].loopFrom // straight back to sleep, without nodding off again
        } else {
            frame = was.frame
            elapsed = was.elapsed
        }
    }
}

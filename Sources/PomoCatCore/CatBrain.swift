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

    /// How he's picked up and how he catches an edge. Distances are in sprite pixels.
    private enum Handling {
        /// The back of his neck, from the top left of his cell.
        static let scruff = CGPoint(x: 32, y: 22)
        static let hangTime: TimeInterval = 0.06
        static let reachTime: TimeInterval = 0.045
        /// Lower than this, he drops to the floor instead of grabbing the wall.
        static let lowestGrab: CGFloat = 20
        static let slide: CGFloat = 7
        /// Where to join the corner animations, past the part that's on the other surface.
        static let wallFrame = 3
        static let ceilingFrame = 4
    }

    /// In someone's hand. `offset` is how far he still is from hanging under the pointer.
    private struct Hold { var pointer: CGPoint; let offset: CGPoint; var time: TimeInterval = 0 }

    /// Catching a wall or the ceiling in midair, using the end of a corner animation.
    private struct Grab { var from: CGPoint; let slide: CGFloat; let length: TimeInterval; var time: TimeInterval = 0 }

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
    private var hold: Hold?
    private var grab: Grab?
    /// Just put down, so he gets going instead of sitting.
    private var restless = false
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
    public var isHeld: Bool { hold != nil }
    /// He's moving between frames, so draw him at every screen refresh.
    public var movesBetweenFrames: Bool { isFalling || grab != nil }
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

    // MARK: Picking him up

    /// Picks him up from wherever he is. `pointer` is in the same points as `area`.
    public mutating func pickUp(at pointer: CGPoint) {
        guard hold == nil else { return }
        if anim == .celebrate { celebrationOwed = true } // he finishes it once he's put down
        play(.fall)
        hoverOwed = false
        let place = hangingPlace(under: pointer)
        hold = Hold(pointer: pointer, offset: CGPoint(x: origin.x - place.x, y: origin.y - place.y))
    }

    public mutating func carry(to pointer: CGPoint) {
        hold?.pointer = pointer
        followHand()
    }

    /// Near a wall or the ceiling he grabs it, unless a mood needs him on the floor. Otherwise he falls.
    public mutating func letGo() {
        guard hold != nil else { return }
        hold = nil
        fallSpeed = 0
        restless = true
        origin.x.round()
        guard mood == nil else { return }

        let reach = size.width / 2
        let left = origin.x - leftX, right = rightX - origin.x, top = ceilingY - origin.y
        let side = min(left, right)
        let canGrabWall = side <= reach && origin.y - floorY > Handling.lowestGrab * scale
        let canGrabCeiling = top <= reach
        if canGrabWall, !canGrabCeiling || side <= top {
            flipped = left < right
            startGrab(.floorToWall, from: Handling.wallFrame, slide: Handling.slide * scale)
        } else if canGrabCeiling {
            // Face so that he ends up moving toward the farther side.
            let headsLeft = left > right
            flipped = sheet[.wallToCeiling].next?.flipped == true ? !headsLeft : headsLeft
            startGrab(.wallToCeiling, from: Handling.ceilingFrame, slide: 0)
        }
    }

    private mutating func startGrab(_ new: Anim, from first: Int, slide: CGFloat) {
        let durations = sheet[new].durations
        play(new)
        frame = min(first, durations.count - 1)
        grab = Grab(from: origin, slide: slide, length: durations[frame...].reduce(0, +))
    }

    private func hangingPlace(under pointer: CGPoint) -> CGPoint {
        inArea(CGPoint(x: pointer.x - Handling.scruff.x * scale, y: pointer.y + Handling.scruff.y * scale - size.height))
    }

    private mutating func followHand() {
        guard let hold else { return }
        let place = hangingPlace(under: hold.pointer), left = 1 - Self.eased(hold.time / Handling.hangTime)
        origin = inArea(CGPoint(x: place.x + hold.offset.x * left, y: place.y + hold.offset.y * left))
    }

    /// Reaches the edge first, then slides down as his weight catches.
    private mutating func followGrab() {
        guard let grab else { return }
        let reached = Self.eased(grab.time / Handling.reachTime)
        var place = grab.from
        if anim == .floorToWall {
            place.x += ((flipped ? leftX : rightX) - place.x) * reached
            place.y -= grab.slide * Self.eased((grab.time - Handling.reachTime) / max(grab.length - Handling.reachTime, 0.001))
        } else {
            place.y += (ceilingY - place.y) * reached
        }
        origin = inArea(place)
    }

    /// Fast at first, then settling. 0 to 1.
    private static func eased(_ t: Double) -> CGFloat {
        let left = 1 - min(max(t, 0), 1)
        return 1 - left * left
    }

    private func inArea(_ point: CGPoint) -> CGPoint {
        CGPoint(x: min(max(point.x, leftX), rightX), y: min(max(point.y, floorY), ceilingY))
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
        let shift = sheet.cell.width * (scale - new) / 2
        origin.x += shift
        grab?.from.x += shift
        if anim == .fall { origin.y += sheet.cell.height * (scale - new) / 2 }
        scale = new
        origin.x.round()
        fitIntoArea()
    }

    private mutating func fitIntoArea() {
        // In someone's hand or grabbing in midair, he isn't on the surface his animation suggests.
        if hold != nil { return followHand() }
        if grab != nil { return followGrab() }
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

    /// He arrives on a display from the top, unless he's being carried there.
    public mutating func dropIn(to new: CGRect) {
        area = new
        if hold != nil { return followHand() }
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
            if hold != nil {
                hold?.time += step
                followHand()
            } else if grab != nil {
                grab?.time += step
                followGrab()
            } else if anim == .fall, dropped(by: step) { continue }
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
                if grab != nil {
                    grab?.time = .infinity
                    followGrab() // exactly on the edge
                }
                let next = a.next?.anim ?? .idle
                if a.next?.flipped == true { flipped.toggle() }
                if next == .idle, restless { flipped = Bool.random(using: &random) }
                begin(next == .idle && restless ? .walk : next)
                restless = false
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
        grab = nil
    }

    private mutating func startFall() {
        play(.fall)
        fallSpeed = 0
    }

    private mutating func chance(_ p: Double) -> Bool { Double.random(in: 0..<1, using: &random) < p }

    // MARK: Moods

    /// Angry beats celebrate beats sleep.
    private var mood: Anim? {
        wantsAngry || angryPassOwed ? .angry : celebrationOwed || anim == .celebrate ? .celebrate : wantsSleep ? .sleep : nil
    }

    /// Moods happen on the floor, so he falls and lands first. While he's held they wait.
    private mutating func settle() {
        if anim == .fall || anim == .land { return }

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
        case .floorToWall where grab != nil: // in midair, not on the floor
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

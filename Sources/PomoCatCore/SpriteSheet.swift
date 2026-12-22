import CoreGraphics
import Foundation

/// The animations the app asks for by name. Everything else about them comes from cat_sheet.json.
public enum Anim: String, CaseIterable, Sendable {
    case idle, walk, hover, climb, hang, fall, land, angry, sleep, celebrate
    case hoverClimb = "hover_climb"
    case hoverHang = "hover_hang"
    case floorToWall = "floor_to_wall"
    case wallToCeiling = "wall_to_ceiling"
}

public struct SpriteError: Error, CustomStringConvertible {
    public let description: String
    init(_ text: String) { description = text }
}

public struct SpriteSheet: Sendable {
    /// What plays after a one-shot animation, e.g. "climb" or "hang (flipped)".
    public struct Next: Equatable, Sendable {
        public let anim: Anim
        public let flipped: Bool
    }

    public struct Animation: Sendable {
        public let row: Int
        public let frames: Int
        public let durations: [TimeInterval]
        public let loop: Bool
        public let loopFrom: Int
        /// Movement per frame in 1x sprite pixels, y pointing down as in the sheet.
        public let move: CGVector
        public let next: Next?
    }

    public let imageName: String
    public let cell: CGSize
    public let columns: Int
    public let rows: Int
    private let animations: [Anim: Animation]

    public subscript(_ anim: Anim) -> Animation { animations[anim]! }

    public var pixelSize: CGSize {
        CGSize(width: cell.width * CGFloat(columns), height: cell.height * CGFloat(rows))
    }

    public init(json: Data) throws {
        struct File: Decodable {
            struct Entry: Decodable {
                let row: Int, frames: Int, durationsMs: [Double], loop: Bool, loopFrom: Int
                let movePerFrame: [Double], next: String?
            }
            let image: String, cell: [Double], columns: Int, rows: Int
            let animations: [String: Entry]
        }
        let file = try JSONDecoder().decode(File.self, from: json)
        guard file.cell.count == 2, file.cell.allSatisfy({ $0 > 0 }) else { throw SpriteError("cell must be [width, height]") }
        imageName = file.image
        cell = CGSize(width: file.cell[0], height: file.cell[1])
        columns = file.columns
        rows = file.rows

        var parsed: [Anim: Animation] = [:]
        for anim in Anim.allCases {
            let name = anim.rawValue
            guard let e = file.animations[name] else { throw SpriteError("animation '\(name)' is missing") }
            guard (0..<file.rows).contains(e.row) else { throw SpriteError("\(name): row is outside the sheet") }
            guard (1...max(1, file.columns)).contains(e.frames) else { throw SpriteError("\(name): too many frames for the sheet") }
            guard e.durationsMs.count == e.frames, e.durationsMs.allSatisfy({ $0 > 0 }) else {
                throw SpriteError("\(name): needs one positive duration per frame")
            }
            guard (0..<e.frames).contains(e.loopFrom) else { throw SpriteError("\(name): loopFrom is out of range") }
            guard e.movePerFrame.count == 2 else { throw SpriteError("\(name): movePerFrame must be [x, y]") }
            parsed[anim] = Animation(
                row: e.row, frames: e.frames, durations: e.durationsMs.map { $0 / 1000 },
                loop: e.loop, loopFrom: e.loopFrom,
                move: CGVector(dx: e.movePerFrame[0], dy: e.movePerFrame[1]),
                next: try e.next.map(Self.parseNext))
        }
        animations = parsed
    }

    static func parseNext(_ text: String) throws -> Next {
        var name = text.trimmingCharacters(in: .whitespaces)
        let suffix = "(flipped)"
        let flipped = name.hasSuffix(suffix)
        if flipped { name = String(name.dropLast(suffix.count)).trimmingCharacters(in: .whitespaces) }
        guard let anim = Anim(rawValue: name) else { throw SpriteError("unknown next animation '\(text)'") }
        return Next(anim: anim, flipped: flipped)
    }

    public func validate(imageWidth: Int, imageHeight: Int) throws {
        guard CGFloat(imageWidth) == pixelSize.width, CGFloat(imageHeight) == pixelSize.height else {
            throw SpriteError("\(imageName) is \(imageWidth)x\(imageHeight), but the JSON describes \(Int(pixelSize.width))x\(Int(pixelSize.height))")
        }
    }

    /// The part of the sheet holding one frame, as fractions of the image with a top-left origin.
    public func unitRect(_ anim: Anim, frame: Int) -> CGRect {
        CGRect(x: CGFloat(frame) / CGFloat(columns), y: CGFloat(self[anim].row) / CGFloat(rows),
               width: 1 / CGFloat(columns), height: 1 / CGFloat(rows))
    }

    public func pixelRect(_ anim: Anim, frame: Int) -> CGRect {
        CGRect(x: CGFloat(frame) * cell.width, y: CGFloat(self[anim].row) * cell.height,
               width: cell.width, height: cell.height)
    }
}

/// Which pixels of the sheet are visible. One byte per pixel.
public struct AlphaMask: Sendable {
    private let width: Int
    private let height: Int
    private let visible: [Bool]

    public init(image: CGImage) throws {
        width = image.width
        height = image.height
        var bytes = [UInt8](repeating: 0, count: width * height * 4)
        let ok = bytes.withUnsafeMutableBytes { buffer -> Bool in
            guard let context = CGContext(
                data: buffer.baseAddress, width: image.width, height: image.height, bitsPerComponent: 8,
                bytesPerRow: image.width * 4, space: CGColorSpaceCreateDeviceRGB(),
                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return false }
            context.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
            return true
        }
        guard ok else { throw SpriteError("could not read the sprite sheet's pixels") }
        visible = stride(from: 3, to: bytes.count, by: 4).map { bytes[$0] > 0 }
    }

    /// `x` and `y` are sheet pixels with a top-left origin.
    public func isVisible(x: Int, y: Int) -> Bool {
        guard x >= 0, y >= 0, x < width, y < height else { return false }
        return visible[y * width + x]
    }

    /// `point` is in cell pixels, top-left origin, as seen on screen (so mirrored when `flipped`).
    public func isVisible(_ sheet: SpriteSheet, _ anim: Anim, frame: Int, point: CGPoint, flipped: Bool) -> Bool {
        guard point.x >= 0, point.y >= 0, point.x < sheet.cell.width, point.y < sheet.cell.height else { return false }
        let rect = sheet.pixelRect(anim, frame: frame)
        let column = Int(point.x)
        let x = flipped ? Int(sheet.cell.width) - 1 - column : column
        return isVisible(x: Int(rect.minX) + x, y: Int(rect.minY) + Int(point.y))
    }

    /// Visible in any frame of the looping part. Steadier than a single frame, so hover doesn't flicker.
    public func isInOutline(_ sheet: SpriteSheet, _ anim: Anim, point: CGPoint, flipped: Bool) -> Bool {
        let a = sheet[anim]
        return (a.loopFrom..<a.frames).contains { isVisible(sheet, anim, frame: $0, point: point, flipped: flipped) }
    }
}

import CoreGraphics
import Foundation
import ImageIO
@testable import PomoCatCore

let spriteFolder = URL(fileURLWithPath: #filePath)
    .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
    .appendingPathComponent("cat_sprites")

let realJSON = try! Data(contentsOf: spriteFolder.appendingPathComponent("cat_sheet.json"))
let realSheet = try! SpriteSheet(json: realJSON)

let realImage: CGImage = {
    let source = CGImageSourceCreateWithURL(spriteFolder.appendingPathComponent(realSheet.imageName) as CFURL, nil)!
    return CGImageSourceCreateImageAtIndex(source, 0, nil)!
}()

/// The real JSON with some fields of one animation replaced.
func editedJSON(_ anim: String, _ changes: [String: Any]) -> Data {
    var root = try! JSONSerialization.jsonObject(with: realJSON) as! [String: Any]
    var anims = root["animations"] as! [String: Any]
    anims[anim] = (anims[anim] as! [String: Any]).merging(changes) { $1 }
    root["animations"] = anims
    return try! JSONSerialization.data(withJSONObject: root)
}

struct Seeded: RandomNumberGenerator {
    var state: UInt64
    mutating func next() -> UInt64 {
        state &+= 0x9E37_79B9_7F4A_7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
        z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
        return z ^ (z >> 31)
    }
}

let screen = CGRect(x: 0, y: 0, width: 800, height: 600)

func makeCat(seed: UInt64 = 1, sheet: SpriteSheet = realSheet, area: CGRect = screen, climbs: Bool = true) -> CatBrain {
    var tuning = CatBrain.Tuning()
    tuning.climbTrip = climbs ? 1 : 0
    tuning.climbAtWall = climbs ? 1 : 0
    return CatBrain(sheet: sheet, scale: 2, area: area, tuning: tuning, random: Seeded(state: seed))
}

extension CatBrain {
    /// Runs one frame at a time until the condition holds. False if it never did.
    @discardableResult
    mutating func run(for limit: TimeInterval = 300, until done: (CatBrain) -> Bool) -> Bool {
        var time = 0.0
        while !done(self) {
            guard time < limit else { return false }
            let step = max(timeToNextFrame, 0.001)
            tick(step)
            time += step
        }
        return true
    }

    /// The distinct animations played, in order, until `end` starts.
    mutating func story(until end: Anim) -> [Anim] {
        var seen = [anim]
        run { cat in
            if seen.last != cat.anim { seen.append(cat.anim) }
            return cat.anim == end
        }
        return seen
    }
}

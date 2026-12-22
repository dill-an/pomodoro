import CoreGraphics
import Foundation
import Testing
@testable import PomoCatCore

@Suite struct SpriteSheetTests {
    @Test func realSheetMatchesItsImage() throws {
        try realSheet.validate(imageWidth: realImage.width, imageHeight: realImage.height)
        #expect(throws: SpriteError.self) { try realSheet.validate(imageWidth: realImage.width - 1, imageHeight: realImage.height) }
    }

    @Test func parsesNext() throws {
        #expect(try SpriteSheet.parseNext("climb") == .init(anim: .climb, flipped: false))
        #expect(try SpriteSheet.parseNext("hang (flipped)") == .init(anim: .hang, flipped: true))
        #expect(throws: SpriteError.self) { try SpriteSheet.parseNext("moonwalk") }
    }

    @Test(arguments: [["frames": 7], ["loopFrom": 8], ["row": 99], ["movePerFrame": [1]], ["next": "nope"]] as [[String: any Sendable]])
    func rejectsInconsistentJSON(change: [String: any Sendable]) {
        #expect(throws: SpriteError.self) { try SpriteSheet(json: editedJSON("walk", change)) }
    }

    @Test func everyFrameHasPixelsAndCellsAfterTheLastAreEmpty() throws {
        let mask = try AlphaMask(image: realImage)
        func hasPixels(row: Int, column: Int) -> Bool {
            let w = Int(realSheet.cell.width), h = Int(realSheet.cell.height)
            return (0..<h).contains { y in (0..<w).contains { mask.isVisible(x: column * w + $0, y: row * h + y) } }
        }
        for anim in Anim.allCases {
            let a = realSheet[anim]
            for column in 0..<realSheet.columns {
                #expect(hasPixels(row: a.row, column: column) == (column < a.frames), "\(anim) \(column)")
            }
        }
    }

    @Test func maskIsMirroredWhenFlipped() throws {
        let mask = try AlphaMask(image: realImage)
        let w = realSheet.cell.width
        for y in stride(from: 0.5, to: realSheet.cell.height, by: 1) {
            for x in stride(from: 0.5, to: w, by: 1) {
                #expect(mask.isVisible(realSheet, .climb, frame: 0, point: CGPoint(x: x, y: y), flipped: false)
                    == mask.isVisible(realSheet, .climb, frame: 0, point: CGPoint(x: w - x, y: y), flipped: true))
            }
        }
        #expect(!mask.isVisible(realSheet, .idle, frame: 0, point: CGPoint(x: -1, y: 5), flipped: false))
        #expect(!mask.isVisible(realSheet, .idle, frame: 0, point: CGPoint(x: 5, y: 64), flipped: false))
    }
}

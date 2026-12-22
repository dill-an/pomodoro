import AppKit
import ImageIO
import PomoCatCore

/// The sheet, its image, and the mask of visible pixels, loaded once.
struct Sprites {
    let sheet: SpriteSheet
    let image: CGImage
    let mask: AlphaMask

    static func load(from folder: URL) throws -> Sprites {
        let sheet = try SpriteSheet(json: Data(contentsOf: folder.appendingPathComponent("cat_sheet.json")))
        let url = folder.appendingPathComponent(sheet.imageName)
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
            throw CocoaError(.fileReadCorruptFile, userInfo: [NSFilePathErrorKey: url.path])
        }
        try sheet.validate(imageWidth: image.width, imageHeight: image.height)
        return Sprites(sheet: sheet, image: image, mask: try AlphaMask(image: image))
    }

    /// The cat's face: the top part of his sitting pose, trimmed to its visible pixels.
    func face() -> CGImage? {
        let cell = sheet.pixelRect(.idle, frame: 0)
        func trim(_ rect: CGRect) -> CGRect {
            var box = CGRect.null
            for y in Int(rect.minY)..<Int(rect.maxY) {
                for x in Int(rect.minX)..<Int(rect.maxX) where mask.isVisible(x: x, y: y) {
                    box = box.union(CGRect(x: x, y: y, width: 1, height: 1))
                }
            }
            return box
        }
        var head = trim(cell)
        guard !head.isNull else { return nil }
        head.size.height = (head.height * 0.6).rounded()
        return image.cropping(to: trim(head))
    }
}

extension NSScreen {
    /// Stays the same when displays are unplugged and plugged back in.
    var stableID: String {
        let number = deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID ?? 0
        guard let uuid = CGDisplayCreateUUIDFromDisplayID(number)?.takeRetainedValue() else { return "display-\(number)" }
        return CFUUIDCreateString(nil, uuid) as String
    }

    var catArea: CGRect {
        ScreenGeometry.area(frame: frame, visibleFrame: visibleFrame, notchHeight: safeAreaInsets.top)
    }
}

// Draws the app icon from the first idle frame, scaled up with sharp pixels.
// Usage: swift make-icon.swift <folder with cat_sheet.json> <output.iconset>
import AppKit

let folder = URL(fileURLWithPath: CommandLine.arguments[1]), output = URL(fileURLWithPath: CommandLine.arguments[2])
let json = try JSONSerialization.jsonObject(with: Data(contentsOf: folder.appendingPathComponent("cat_sheet.json"))) as! [String: Any]
let cell = json["cell"] as! [Int]
let row = ((json["animations"] as! [String: Any])["idle"] as! [String: Any])["row"] as! Int
let sheet = NSBitmapImageRep(data: try Data(contentsOf: folder.appendingPathComponent(json["image"] as! String)))!.cgImage!
let frame = sheet.cropping(to: CGRect(x: 0, y: row * cell[1], width: cell[0], height: cell[1]))!

// Trim the empty space around him.
let probe = NSBitmapImageRep(cgImage: frame)
var box = CGRect.null
for y in 0..<cell[1] {
    for x in 0..<cell[0] where (probe.colorAt(x: x, y: y)?.alphaComponent ?? 0) > 0 { box = box.union(CGRect(x: x, y: y, width: 1, height: 1)) }
}
let cat = frame.cropping(to: box)!

func icon(_ size: Int) -> Data {
    let context = CGContext(data: nil, width: size, height: size, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let s = CGFloat(size), tile = CGRect(x: s * 0.1, y: s * 0.1, width: s * 0.8, height: s * 0.8)
    context.setFillColor(CGColor(srgbRed: 0.66, green: 0.83, blue: 0.87, alpha: 1))
    context.addPath(CGPath(roundedRect: tile, cornerWidth: s * 0.18, cornerHeight: s * 0.18, transform: nil))
    context.fillPath()
    // Whole pixels at large sizes; smoothed at tiny ones, where whole pixels wouldn't fit.
    let exact = tile.height * 0.8 / box.height, unit = size < 128 ? exact : exact.rounded(.down)
    context.interpolationQuality = size < 128 ? .high : .none
    let w = box.width * unit, h = box.height * unit
    context.draw(cat, in: CGRect(x: ((s - w) / 2).rounded(), y: ((s - h) / 2).rounded(), width: w, height: h))
    return NSBitmapImageRep(cgImage: context.makeImage()!).representation(using: .png, properties: [:])!
}

try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)
for size in [16, 32, 128, 256, 512] {
    try icon(size).write(to: output.appendingPathComponent("icon_\(size)x\(size).png"))
    try icon(size * 2).write(to: output.appendingPathComponent("icon_\(size)x\(size)@2x.png"))
}

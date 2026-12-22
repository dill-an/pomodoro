import AppKit

/// The menu bar item: the cat's face and the countdown.
final class StatusItem: NSObject {
    var onClick: () -> Void = {}
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    private let face: CGImage?
    private var shown = ""

    init(face: CGImage?) {
        self.face = face
        super.init()
        item.button?.target = self
        item.button?.action = #selector(clicked)
        item.button?.sendAction(on: [.leftMouseDown, .rightMouseDown])
        item.button?.imagePosition = .imageOnly
    }

    var frame: CGRect? { item.button?.window?.frame }

    @objc private func clicked() { onClick() }

    func show(_ time: String, label: String) {
        guard time + label != shown else { return }
        shown = time + label
        item.button?.setAccessibilityLabel("PomoCat, \(label), \(time)")
        item.button?.image = picture(time)
    }

    private func picture(_ time: String) -> NSImage {
        // Half a point per sprite pixel: one screen pixel each on a Retina display.
        let faceSize = CGSize(width: CGFloat(face?.width ?? 0) / 2, height: CGFloat(face?.height ?? 0) / 2)
        let gap: CGFloat = face == nil ? 0 : 5
        let size = CGSize(width: faceSize.width + gap + CGFloat(time.count * 8), height: 16)
        let face = face
        return NSImage(size: size, flipped: false) { _ in
            Pixel.sharp {
                if let face {
                    NSGraphicsContext.current?.cgContext.draw(face, in: CGRect(x: 0, y: ((size.height - faceSize.height) / 2).rounded(), width: faceSize.width, height: faceSize.height))
                }
                let text = Pixel.text(time, size: 8, color: .labelColor)
                text.draw(at: CGPoint(x: faceSize.width + gap, y: ((size.height - text.size().height) / 2).rounded()))
            }
            return true
        }
    }
}

#if POMO_DEBUG
extension StatusItem {
    /// The menu bar picture on a light and a dark bar.
    func snapshot(to path: String) {
        guard let image = item.button?.image else { return }
        let w = image.size.width + 16, h: CGFloat = 24
        guard let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(w * 2), pixelsHigh: Int(h * 4), bitsPerSample: 8, samplesPerPixel: 4,
                                         hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0) else { return }
        rep.size = CGSize(width: w, height: h * 2)
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        for (i, name) in [NSAppearance.Name.aqua, .darkAqua].enumerated() {
            NSAppearance(named: name)?.performAsCurrentDrawingAppearance {
                NSColor.windowBackgroundColor.setFill()
                CGRect(x: 0, y: CGFloat(i) * h, width: w, height: h).fill()
                picture(shown.prefix(while: { !$0.isLetter }).description).draw(at: CGPoint(x: 8, y: CGFloat(i) * h + 4), from: .zero, operation: .sourceOver, fraction: 1)
            }
        }
        NSGraphicsContext.restoreGraphicsState()
        try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path))
    }
}
#endif

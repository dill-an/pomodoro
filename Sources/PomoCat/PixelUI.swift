import AppKit
import CoreText

/// Colors taken from the cat's own palette.
enum Palette {
    static func hex(_ value: Int) -> NSColor {
        NSColor(srgbRed: CGFloat(value >> 16 & 255) / 255, green: CGFloat(value >> 8 & 255) / 255, blue: CGFloat(value & 255) / 255, alpha: 1)
    }
    static let outline = hex(0x4A2C2A), cream = hex(0xFFE9C9), tan = hex(0xF2C795), stripe = hex(0xD99A62)
    static let paw = hex(0xFFFAF0), red = hex(0xE5423B), darkRed = hex(0xB02A30), leaf = hex(0x4F9D4A), blue = hex(0x7F8FC9)
}

enum Pixel {
    /// One "pixel" of the interface, the same size as the cat's.
    static let unit: CGFloat = 2

    static func registerFont(in folder: URL) {
        CTFontManagerRegisterFontsForURL(folder.appendingPathComponent("PressStart2P-Regular.ttf") as CFURL, .process, nil)
    }

    /// Sharp only at multiples of 8.
    static func font(_ size: CGFloat) -> NSFont {
        NSFont(name: "PressStart2P-Regular", size: size) ?? .monospacedSystemFont(ofSize: size, weight: .bold)
    }

    /// A filled box with stepped corners.
    static func box(_ rect: CGRect, fill: NSColor, border: NSColor = Palette.outline) {
        func stepped(_ r: CGRect, _ color: NSColor) {
            color.setFill()
            NSBezierPath.fill(r.insetBy(dx: unit * 2, dy: 0))
            NSBezierPath.fill(r.insetBy(dx: unit, dy: unit))
            NSBezierPath.fill(r.insetBy(dx: 0, dy: unit * 2))
        }
        stepped(rect, border)
        stepped(rect.insetBy(dx: unit, dy: unit), fill)
    }

    static func text(_ string: String, size: CGFloat, color: NSColor, align: NSTextAlignment = .left, lineSpacing: CGFloat = 6) -> NSAttributedString {
        let style = NSMutableParagraphStyle()
        style.alignment = align
        style.lineSpacing = lineSpacing
        return NSAttributedString(string: string, attributes: [.font: font(size), .foregroundColor: color, .paragraphStyle: style])
    }

    static func centered(_ string: NSAttributedString, in rect: CGRect) {
        let size = string.size()
        string.draw(at: CGPoint(x: (rect.midX - size.width / 2).rounded(), y: (rect.midY - size.height / 2).rounded()))
    }

    static func sharp(_ draw: () -> Void) {
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current?.shouldAntialias = false
        NSGraphicsContext.current?.imageInterpolation = .none
        draw()
        NSGraphicsContext.restoreGraphicsState()
    }
}

final class PixelLabel: NSView {
    var string: String { didSet { if string != oldValue { needsDisplay = true; setAccessibilityValue(string) } } }
    var color: NSColor { didSet { if color != oldValue { needsDisplay = true } } }
    private let size: CGFloat
    private let align: NSTextAlignment

    init(_ string: String, size: CGFloat = 8, color: NSColor = Palette.outline, align: NSTextAlignment = .left, frame: CGRect) {
        self.string = string
        self.size = size
        self.color = color
        self.align = align
        super.init(frame: frame)
        setAccessibilityElement(true)
        setAccessibilityRole(.staticText)
        setAccessibilityValue(string)
    }

    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }

    override func draw(_ dirtyRect: NSRect) {
        Pixel.sharp { Pixel.text(string, size: size, color: color, align: align).draw(in: bounds) }
    }
}

final class PixelButton: NSButton {
    var fill: NSColor { didSet { needsDisplay = true } }
    private let action_: () -> Void
    override var title: String { didSet { needsDisplay = true } }

    init(_ title: String, fill: NSColor = Palette.tan, frame: CGRect, repeats: Bool = false, action: @escaping () -> Void) {
        self.fill = fill
        action_ = action
        super.init(frame: frame)
        self.title = title
        isBordered = false
        focusRingType = .none
        target = self
        self.action = #selector(run)
        if repeats {
            isContinuous = true
            setPeriodicDelay(0.4, interval: 0.07)
            sendAction(on: [.leftMouseDown, .periodic])
        }
    }

    required init?(coder: NSCoder) { fatalError() }
    @objc private func run() { action_() }
    override var isFlipped: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func draw(_ dirtyRect: NSRect) {
        Pixel.sharp {
            let u = Pixel.unit
            let dark = fill == Palette.red || fill == Palette.leaf || fill == Palette.blue
            Pixel.box(bounds, fill: fill)
            let inside = bounds.insetBy(dx: u * 2, dy: u)
            Palette.outline.withAlphaComponent(0.25).setFill()
            if isHighlighted {
                inside.fill(using: .sourceOver)
            } else {
                CGRect(x: inside.minX, y: inside.maxY - u * 1, width: inside.width, height: u).fill(using: .sourceOver)
            }
            let text = Pixel.text(title, size: 8, color: dark ? Palette.paw : Palette.outline)
            Pixel.centered(text, in: bounds.offsetBy(dx: 0, dy: isHighlighted ? u : 0))
            if window?.firstResponder === self && window?.isKeyWindow == true && NSApp.isFullKeyboardAccessEnabled {
                Palette.paw.setFill()
                bounds.insetBy(dx: u * 2, dy: u * 2).frame(withWidth: u)
            }
        }
    }
}

final class PixelSwitch: NSButton {
    private let action_: (Bool) -> Void

    init(_ name: String, on: Bool, frame: CGRect, action: @escaping (Bool) -> Void) {
        action_ = action
        super.init(frame: frame)
        setButtonType(.toggle)
        title = ""
        isBordered = false
        focusRingType = .none
        state = on ? .on : .off
        target = self
        self.action = #selector(run)
        setAccessibilityLabel(name)
        setAccessibilityRole(.checkBox)
    }

    required init?(coder: NSCoder) { fatalError() }
    @objc private func run() { needsDisplay = true; action_(state == .on) }
    override var isFlipped: Bool { true }

    override func draw(_ dirtyRect: NSRect) {
        Pixel.sharp {
            let on = state == .on
            Pixel.box(bounds, fill: on ? Palette.leaf : Palette.stripe)
            let knob = CGRect(x: on ? bounds.maxX - bounds.height : 0, y: 0, width: bounds.height, height: bounds.height)
            Pixel.box(knob, fill: Palette.paw)
        }
    }
}

final class PixelBar: NSView {
    var fraction: CGFloat = 0 { didSet { if fraction != oldValue { needsDisplay = true } } }
    var color = Palette.red { didSet { needsDisplay = true } }

    override func draw(_ dirtyRect: NSRect) {
        Pixel.sharp {
            Pixel.box(bounds, fill: Palette.paw)
            let inside = bounds.insetBy(dx: Pixel.unit * 2, dy: Pixel.unit * 2)
            let width = (inside.width * min(max(fraction, 0), 1) / Pixel.unit).rounded() * Pixel.unit
            color.setFill()
            CGRect(x: inside.minX, y: inside.minY, width: width, height: inside.height).fill()
        }
    }
}

/// One small tomato per focus session, filled in once it's finished.
final class TomatoRow: NSView {
    private static let shape = ["..gg.g..", "..ggg...", ".rrgrrr.", "rhrrrrrr", "rhrrrrrR", "rrrrrrrR", ".rrrrrR.", "..RRRR.."]
    private let count: Int
    var filled = 0 { didSet { if filled != oldValue { needsDisplay = true; describe() } } }

    init(count: Int, origin: CGPoint) {
        self.count = count
        super.init(frame: CGRect(origin: origin, size: Self.size(count)))
        setAccessibilityElement(true)
        setAccessibilityRole(.staticText)
        describe()
    }

    required init?(coder: NSCoder) { fatalError() }
    static func size(_ count: Int) -> CGSize { CGSize(width: count * 24 - 8, height: 16) }
    override var isFlipped: Bool { true }
    private func describe() { setAccessibilityValue("\(filled) of \(count) sessions until a long break") }

    override func draw(_ dirtyRect: NSRect) {
        Pixel.sharp {
            for tomato in 0..<count {
                for (y, line) in Self.shape.enumerated() {
                    for (x, key) in line.enumerated() where key != "." {
                        let on = tomato < filled
                        (on ? ["g": Palette.leaf, "r": Palette.red, "R": Palette.darkRed, "h": Palette.paw][key]! : Palette.stripe).setFill()
                        CGRect(x: CGFloat(tomato * 24 + x * 2), y: CGFloat(y * 2), width: 2, height: 2).fill()
                    }
                }
            }
        }
    }
}

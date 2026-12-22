import CoreGraphics

public enum ScreenGeometry {
    public struct Display: Equatable, Sendable {
        public let id: String
        public let isMain: Bool
        public init(id: String, isMain: Bool) { self.id = id; self.isMain = isMain }
    }

    /// Where the cat may go on a display: above a visible Dock, beside a side Dock, below the menu bar and notch.
    public static func area(frame: CGRect, visibleFrame: CGRect, notchHeight: CGFloat) -> CGRect {
        let top = min(visibleFrame.maxY, frame.maxY - notchHeight)
        return CGRect(x: visibleFrame.minX, y: visibleFrame.minY, width: visibleFrame.width, height: max(0, top - visibleFrame.minY))
    }

    /// The display he was told to live on, or the main one while that is unplugged.
    public static func home(chosen: String?, displays: [Display]) -> Display? {
        displays.first { $0.id == chosen } ?? displays.first(where: \.isMain) ?? displays.first
    }

    /// Puts a panel next to an anchor, fully inside `bounds`.
    public static func place(_ size: CGSize, beside anchor: CGRect, in bounds: CGRect, gap: CGFloat = 8) -> CGPoint {
        let fitsRight = anchor.maxX + gap + size.width <= bounds.maxX
        let x = fitsRight ? anchor.maxX + gap : anchor.minX - gap - size.width
        return CGPoint(x: min(max(x, bounds.minX + gap), bounds.maxX - size.width - gap),
                       y: min(max(anchor.midY - size.height / 2, bounds.minY + gap), bounds.maxY - size.height - gap))
    }
}

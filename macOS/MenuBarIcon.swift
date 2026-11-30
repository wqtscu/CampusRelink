import AppKit

@MainActor
enum MenuBarIcon {
    static func make(for quality: Quality) -> NSImage {
        let fill: NSColor?
        switch quality {
        case .offline:
            fill = nil
        case .weak:
            fill = NSColor(srgbRed: 1, green: 0.75, blue: 0.29, alpha: 1)
        case .good:
            fill = NSColor(srgbRed: 0.24, green: 0.83, blue: 0.49, alpha: 1)
        }
        let image = NSImage(size: NSSize(width: 18, height: 18), flipped: false) { _ in
            let leaf = NSBezierPath()
            leaf.move(to: NSPoint(x: 9, y: 5))
            leaf.curve(to: NSPoint(x: 2.2, y: 9.8),
                       controlPoint1: NSPoint(x: 7.3, y: 7.2), controlPoint2: NSPoint(x: 3.7, y: 7.5))
            leaf.curve(to: NSPoint(x: 7, y: 15.4),
                       controlPoint1: NSPoint(x: 1, y: 11.7), controlPoint2: NSPoint(x: 4.8, y: 15.5))
            leaf.curve(to: NSPoint(x: 9, y: 13.3),
                       controlPoint1: NSPoint(x: 8.1, y: 15.4), controlPoint2: NSPoint(x: 8.4, y: 13.8))
            leaf.curve(to: NSPoint(x: 11, y: 15.4),
                       controlPoint1: NSPoint(x: 9.6, y: 13.8), controlPoint2: NSPoint(x: 9.9, y: 15.4))
            leaf.curve(to: NSPoint(x: 15.8, y: 9.8),
                       controlPoint1: NSPoint(x: 13.2, y: 15.5), controlPoint2: NSPoint(x: 17, y: 11.7))
            leaf.curve(to: NSPoint(x: 9, y: 5),
                       controlPoint1: NSPoint(x: 14.3, y: 7.5), controlPoint2: NSPoint(x: 10.7, y: 7.2))
            leaf.close()

            leaf.lineJoinStyle = .round
            if let fill {
                fill.setFill()
                leaf.fill()
                NSColor(white: 0.08, alpha: 0.55).setStroke()
                leaf.lineWidth = 0.85
            } else {
                NSColor.black.setStroke()
                leaf.lineWidth = 1.25
            }
            leaf.stroke()

            let stem = NSBezierPath()
            stem.move(to: NSPoint(x: 9, y: 5.2))
            stem.curve(to: NSPoint(x: 8, y: 2),
                       controlPoint1: NSPoint(x: 9, y: 4), controlPoint2: NSPoint(x: 8.7, y: 3))
            stem.lineCapStyle = .round
            if let fill {
                stem.lineWidth = 2.05
                stem.stroke()
                fill.setStroke()
            }
            stem.lineWidth = 1.35
            stem.stroke()
            return true
        }
        image.isTemplate = fill == nil
        return image
    }
}

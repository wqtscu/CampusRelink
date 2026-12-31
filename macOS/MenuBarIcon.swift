import AppKit

@MainActor
enum MenuBarIcon {
    static func make(for quality: Quality) -> NSImage {
        let url = Bundle.main.url(forResource: "tray-" + quality.rawValue, withExtension: "png")
        let image = url.flatMap { NSImage(contentsOf: $0) }
            ?? NSImage(systemSymbolName: "arrow.clockwise", accessibilityDescription: nil)
            ?? NSImage(size: NSSize(width: 18, height: 18))
        image.size = NSSize(width: 18, height: 18)
        image.isTemplate = quality == .offline
        return image
    }
}

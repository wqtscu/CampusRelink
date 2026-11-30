import AppKit
import SwiftUI

@main enum Preview {
    @MainActor static func main() throws {
        _ = NSApplication.shared
        let model = CampusModel()
        let output = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        for state in ["offline", "weak", "good"] {
            model.preview(state)
            let view = NSHostingView(rootView: HomeView(model: model, onUninstall: {}).environment(\.colorScheme, .light))
            let window = NSWindow(contentRect: .zero, styleMask: [.titled], backing: .buffered, defer: false)
            window.contentView = view
            window.setContentSize(view.fittingSize)
            view.layoutSubtreeIfNeeded()
            window.display()
            guard let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds) else {
                throw GuardError(message: "预览渲染失败")
            }
            view.cacheDisplay(in: view.bounds, to: bitmap)
            guard let png = bitmap.representation(using: .png, properties: [:]) else {
                throw GuardError(message: "预览导出失败")
            }
            try png.write(to: output.appendingPathComponent(state + ".png"))
        }
    }
}

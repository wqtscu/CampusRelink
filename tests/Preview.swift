import AppKit
import SwiftUI

private struct PreviewSecrets: SecretStorage {
    func read(_ id: UUID) -> [String: String] { [:] }
    func save(_ values: [String: String], id: UUID) { preconditionFailure("Read-only preview") }
    func remove(_ id: UUID) { preconditionFailure("Read-only preview") }
}

@main enum Preview {
    @MainActor static func main() async throws {
        _ = NSApplication.shared
        let output = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        let model = CampusModel(store: NetworkStore(root: output, secrets: PreviewSecrets()),
                                readWiFi: { WiFiSnapshot() })
        for quality in [Quality.offline, .weak, .good] {
            let icon = MenuBarIcon.make(for: quality)
            precondition(icon.isTemplate == (quality == .offline))
            precondition(icon.size == NSSize(width: 18, height: 18))
            precondition(icon.representations.contains { $0.pixelsWide == 54 && $0.pixelsHigh == 54 })
        }
        for state in ["offline", "weak", "good", "long", "unreachable", "paused"] {
            model.preview(state)
            try await render(HomeView(model: model, onUninstall: {}), to: output, name: state)
        }
        for state in ["add", "permission", "edit", "many-fields"] {
            model.preview(state)
            try await render(NetworkEditor(model: model, snapshot: model.wifi, close: {}), to: output, name: state)
        }
    }

    @MainActor static func render<V: View>(_ content: V, to output: URL, name: String) async throws {
        let view = NSHostingView(rootView: content.environment(\.colorScheme, .light))
        let window = NSWindow(contentRect: .zero, styleMask: [.titled], backing: .buffered, defer: false)
        window.contentView = view
        window.setContentSize(view.fittingSize)
        // Allow SwiftUI's task to load the in-memory profile before measuring the editor.
        try await Task.sleep(for: .milliseconds(120))
        window.setContentSize(view.fittingSize)
        view.layoutSubtreeIfNeeded()
        precondition(view.bounds.width == 336 && view.bounds.height > 100 && view.bounds.height < 540)
        window.display()
        guard let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds) else {
            throw GuardError(message: "预览渲染失败")
        }
        view.cacheDisplay(in: view.bounds, to: bitmap)
        guard let png = bitmap.representation(using: .png, properties: [:]) else {
            throw GuardError(message: "预览导出失败")
        }
        try png.write(to: output.appendingPathComponent(name + ".png"))
    }
}

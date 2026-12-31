import AppKit
import Carbon
import Darwin
import ServiceManagement
import SwiftUI

@MainActor
final class CampusApp: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private let model = CampusModel()
    private var window: NSWindow?
    private var lastWindowFrame: NSRect?
    private var statusItem: NSStatusItem?
    private var statusLine: NSMenuItem?
    private let offlineIcon = MenuBarIcon.make(for: .offline)
    private let weakIcon = MenuBarIcon.make(for: .weak)
    private let goodIcon = MenuBarIcon.make(for: .good)

    func applicationDidFinishLaunching(_ notification: Notification) {
        let login = NSAppleEventManager.shared().currentAppleEvent?
            .paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let menu = NSMenu()
        let status = menu.addItem(withTitle: "校园续连", action: nil, keyEquivalent: "")
        status.isEnabled = false
        menu.addItem(.separator())
        add("打开校园续连", #selector(show), to: menu)
        add("退出校园续连", #selector(quit), to: menu)
        item.menu = menu
        statusItem = item
        statusLine = status
        model.statusChanged = { [weak self] in self?.updateMenu() }
        updateMenu()

        let appMenu = NSMenu()
        let applicationMenu = NSMenu(title: "校园续连")
        applicationMenu.addItem(withTitle: "退出校园续连", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        let applicationItem = NSMenuItem()
        applicationItem.submenu = applicationMenu
        appMenu.addItem(applicationItem)
        let windowMenu = NSMenu(title: "窗口")
        windowMenu.addItem(withTitle: "关闭窗口", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        let windowItem = NSMenuItem()
        windowItem.submenu = windowMenu
        appMenu.addItem(windowItem)
        NSApp.mainMenu = appMenu

        #if LIGHTLINK_PREVIEW
        if let mode = CommandLine.arguments.dropFirst().first {
            model.preview(mode)
            show()
            return
        }
        #endif
        signal(SIGPIPE, SIG_IGN)
        model.start()
        if !login && !CommandLine.arguments.contains("--background") { show() }
    }

    private func add(_ title: String, _ action: Selector, to menu: NSMenu) {
        menu.addItem(withTitle: title, action: action, keyEquivalent: "").target = self
    }

    private func updateMenu() {
        let state = model.display
        let image: NSImage
        switch state.quality {
        case .offline: image = offlineIcon
        case .weak: image = weakIcon
        case .good: image = goodIcon
        }
        guard let button = statusItem?.button else { return }
        if button.image !== image { button.image = image }

        let label = "校园续连 · " + state.title
        guard statusLine?.title != label else { return }
        button.toolTip = label
        button.setAccessibilityLabel(label)
        statusLine?.title = label
    }

    @objc func show() {
        if window == nil {
            let view = NSHostingController(rootView: HomeView(model: model, onUninstall: { [weak self] in
                self?.confirmUninstall()
            }))
            let window = NSWindow(contentViewController: view)
            window.title = "校园续连"
            window.styleMask = [.titled, .closable, .miniaturizable]
            window.titleVisibility = .hidden
            window.isReleasedWhenClosed = false
            window.delegate = self
            if let frame = lastWindowFrame, NSScreen.screens.contains(where: { $0.visibleFrame.intersects(frame) }) {
                window.setFrameTopLeftPoint(NSPoint(x: frame.minX, y: frame.maxY))
            } else {
                window.center()
            }
            self.window = window
        }
        model.refreshStartup()
        model.checkWhenOpened()
        NSApp.activate(ignoringOtherApps: true)
        if window?.isMiniaturized == true { window?.deminiaturize(nil) }
        window?.makeKeyAndOrderFront(nil)
    }

    func windowWillClose(_ notification: Notification) {
        guard let closing = notification.object as? NSWindow, closing === window else { return }
        lastWindowFrame = closing.frame
        window = nil
        model.setEditing(false)

        // Give AppKit a turn to finish closing the window before returning unused allocator pages.
        DispatchQueue.main.async { [weak self] in
            guard let self, self.window == nil else { return }
            _ = malloc_zone_pressure_relief(nil, 0)
        }
    }

    @objc private func quit() { NSApp.terminate(nil) }

    private func confirmUninstall() {
        guard let window else { return }
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "卸载校园续连？"
        alert.informativeText = "校园续连会取消登录时启动、移到废纸篓并退出。校园网配置和登录信息会保留。"
        alert.addButton(withTitle: "取消").keyEquivalent = "\u{1b}"
        let remove = alert.addButton(withTitle: "移到废纸篓")
        remove.hasDestructiveAction = true
        remove.keyEquivalent = ""
        alert.beginSheetModal(for: window) { [weak self] response in
            if response == .alertSecondButtonReturn { self?.uninstall() }
        }
    }

    private func uninstall() {
        let bundle = Bundle.main.bundleURL
        guard bundle.pathExtension == "app",
              Bundle.main.object(forInfoDictionaryKey: "CFBundlePackageType") as? String == "APPL" else {
            showUninstallError("找不到可卸载的应用。")
            return
        }

        let startup = SMAppService.mainApp
        let previousStatus = startup.status
        let registered = previousStatus == .enabled || previousStatus == .requiresApproval
        do {
            if registered { try startup.unregister() }
        } catch {
            model.refreshStartup()
            showUninstallError("无法取消登录时启动。请在系统设置的登录项中关闭校园续连，再重试。")
            return
        }

        do {
            try FileManager.default.trashItem(at: bundle, resultingItemURL: nil)
        } catch {
            if registered { try? startup.register() }
            model.refreshStartup()
            let restoreNote = registered && model.startStatus != previousStatus ? " 请检查首页的「登录时启动」状态。" : ""
            showUninstallError("无法将应用移到废纸篓。请重试，或在访达中手动卸载。" + restoreNote, reveal: bundle)
            return
        }
        quit()
    }

    private func showUninstallError(_ message: String, reveal bundle: URL? = nil) {
        guard let window else { return }
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "卸载未完成"
        alert.informativeText = message
        alert.addButton(withTitle: "好")
        if bundle != nil { alert.addButton(withTitle: "在访达中显示") }
        alert.beginSheetModal(for: window) { response in
            if response == .alertSecondButtonReturn, let bundle {
                NSWorkspace.shared.activateFileViewerSelecting([bundle])
            }
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        show()
        return true
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
    func applicationWillTerminate(_ notification: Notification) { model.stop() }
}

@main
enum LightLink {
    @MainActor static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.regular)
        let delegate = CampusApp()
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}

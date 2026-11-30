import AppKit
import SwiftUI

private typealias ViewState<Value> = SwiftUI.State<Value>

private let accent = Color(red: 0.07, green: 0.36, blue: 0.25)
private let ink = Color(red: 0.08, green: 0.17, blue: 0.13)
private let paper = Color(red: 0.969, green: 0.977, blue: 0.965)
private let cardBorder = Color(red: 0.87, green: 0.91, blue: 0.87)

private struct CampusActionStyle: ButtonStyle {
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 12, weight: .semibold))
            .foregroundStyle(.white)
            .padding(.horizontal, 12)
            .frame(minHeight: 24)
            .background(accent.opacity(isEnabled ? 1 : 0.45), in: RoundedRectangle(cornerRadius: 6))
            .opacity(configuration.isPressed ? 0.82 : 1)
    }
}

private struct CampusSwitchStyle: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View {
        Button { configuration.isOn.toggle() } label: {
            HStack {
                configuration.label
                Spacer()
                Capsule()
                    .fill(configuration.isOn ? accent : cardBorder)
                    .frame(width: 42, height: 20)
                    .overlay(alignment: configuration.isOn ? .trailing : .leading) {
                        Circle().fill(.white).frame(width: 16, height: 16).padding(2)
                    }
                    .accessibilityHidden(true)
            }
            .padding(.horizontal, 12)
            .frame(height: 39)
            .contentShape(Rectangle())
        }
        .buttonStyle(SwitchPressStyle())
        .accessibilityRepresentation {
            Toggle(isOn: configuration.$isOn) { configuration.label }.toggleStyle(.switch)
        }
    }

    private struct SwitchPressStyle: ButtonStyle {
        func makeBody(configuration: Configuration) -> some View {
            configuration.label.opacity(configuration.isPressed ? 0.82 : 1)
        }
    }
}

extension Quality {
    var tint: Color {
        switch self {
        case .offline: return Color(red: 0.91, green: 0.93, blue: 0.91)
        case .weak: return Color(red: 0.99, green: 0.94, blue: 0.82)
        case .good: return Color(red: 0.89, green: 0.96, blue: 0.87)
        }
    }
}

private struct Art: View {
    let image: NSImage?
    let size: CGFloat
    var body: some View {
        Group {
            if let image { Image(nsImage: image).resizable() }
            else { Image(systemName: "leaf").resizable().padding(10) }
        }
        .aspectRatio(contentMode: .fit)
        .frame(width: size, height: size)
        .accessibilityHidden(true)
    }
}

struct HomeView: View {
    @ObservedObject var model: CampusModel
    let onUninstall: () -> Void
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @ViewState private var editing = false
    private let artwork = ["mark", "offline", "weak", "good"].reduce(into: [String: NSImage]()) { images, name in
        if let url = Bundle.main.url(forResource: name, withExtension: "png") {
            images[name] = NSImage(contentsOf: url)
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 13) {
            HStack(spacing: 8) {
                Art(image: artwork["mark"], size: 30)
                Text("银杏连").font(.system(size: 19, weight: .semibold))
                Spacer()
                Button {
                    model.setEditing(true)
                    editing = true
                } label: {
                    Image(systemName: "plus")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(.white)
                        .frame(width: 28, height: 28)
                        .background(accent, in: RoundedRectangle(cornerRadius: 7))
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .help("添加校园网或修改登录信息")
                .accessibilityLabel("添加校园网或修改登录信息")
            }

            let state = model.display
            HStack(spacing: 4) {
                VStack(alignment: .leading, spacing: 5) {
                    Text(state.title).font(.system(size: 24, weight: .semibold))
                    let detail = state.detail.isEmpty ? model.wifi.name : state.detail
                    if let detail, !detail.isEmpty {
                        Text(detail).font(.system(size: 12)).foregroundStyle(ink.opacity(0.72)).lineLimit(2)
                    }
                    if let latency = state.latency {
                        Text("\(latency) ms").font(.system(size: 11, weight: .medium, design: .monospaced))
                            .padding(.horizontal, 8).padding(.vertical, 3)
                            .background(.white.opacity(0.55), in: Capsule())
                    }
                }
                Spacer(minLength: 2)
                ZStack {
                    Circle().fill(.white.opacity(0.6)).frame(width: 82, height: 82)
                    Art(image: artwork[state.quality.rawValue], size: 82).id(state.quality)
                        .transition(.opacity.combined(with: .scale(scale: 0.91)))
                }
                .frame(width: 86)
            }
            .padding(14)
            .frame(height: 128)
            .background(state.quality.tint, in: RoundedRectangle(cornerRadius: 16))
            .animation(reduceMotion ? nil : .easeOut(duration: 0.24), value: state.quality)
            .accessibilityElement(children: .combine)

            VStack(spacing: 0) {
                switchRow("自动连接", isOn: Binding(get: { model.enabled }, set: model.setEnabled))
                Divider().padding(.horizontal, 12)
                switchRow("登录时启动", isOn: Binding(get: { model.startStatus == .enabled }, set: model.setStartup))
            }
            .font(.system(size: 13, weight: .medium))
            .background(.white, in: RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(cardBorder))

            if model.startStatus == .requiresApproval {
                Button("批准登录项", action: model.openStartupSettings).buttonStyle(CampusActionStyle())
            }
            if let issue = model.issue {
                Text(issue).font(.caption).foregroundStyle(.red)
            }

            Button("卸载银杏连…", action: onUninstall)
                .buttonStyle(.borderless)
                .font(.caption)
                .foregroundStyle(ink.opacity(0.72))
                .frame(maxWidth: .infinity)
        }
        .padding(16)
        .frame(width: 310)
        .foregroundStyle(ink)
        .background(paper)
        .tint(accent)
        .preferredColorScheme(.light)
        .sheet(isPresented: $editing, onDismiss: { model.setEditing(false) }) {
            NetworkEditor(model: model, snapshot: model.wifi) { editing = false }
        }
    }

    private func switchRow(_ label: String, isOn: Binding<Bool>) -> some View {
        Toggle(label, isOn: isOn).toggleStyle(CampusSwitchStyle())
    }
}

private struct NetworkEditor: View {
    @ObservedObject var model: CampusModel
    // Keep the discovery target fixed if the user changes Wi-Fi while entering credentials.
    @ViewState var snapshot: WiFiSnapshot
    let close: () -> Void
    @ViewState private var selectedID: UUID?
    @ViewState private var busy = false

    var body: some View {
        let current = snapshot.connected ? snapshot.name : nil
        let others = model.profiles.filter { $0.name != current }
        let profile = model.profiles.first { selectedID == nil ? $0.name == current : $0.id == selectedID }
        let name = profile?.name ?? current

        VStack(alignment: .leading, spacing: 14) {
            Text(profile == nil ? "添加校园网" : "登录信息").font(.title2.bold())
            if !others.isEmpty {
                Picker("校园网", selection: $selectedID) {
                    Text(current ?? "添加校园网").tag(nil as UUID?)
                    ForEach(others) { Text($0.name).tag(Optional($0.id)) }
                }
                .disabled(busy)
            } else if let name {
                Label(name, systemImage: "wifi").font(.subheadline)
            }
            if let name {
                ProfileEditor(model: model, name: name, snapshot: snapshot, existing: profile, busy: $busy, close: close)
                    .id(name)
            } else {
                HStack {
                    Button("取消", action: close).keyboardShortcut(.cancelAction)
                    Spacer()
                    Button(snapshot.connected ? "允许识别 Wi-Fi" : "加入 Wi-Fi") {
                        close()
                        if snapshot.connected { model.requestWiFiAccess() } else { model.openWiFi() }
                    }
                    .buttonStyle(CampusActionStyle())
                    .keyboardShortcut(.defaultAction)
                }
            }
        }
        .padding(20)
        .frame(width: 310)
        .background(paper)
        .tint(accent)
    }
}

private struct ProfileEditor: View {
    @ObservedObject var model: CampusModel
    let name: String
    let snapshot: WiFiSnapshot
    let existing: SavedNetwork?
    @Binding var busy: Bool
    let close: () -> Void
    @ViewState private var address = ""
    @ViewState private var portal: URL?
    @ViewState private var recipe: PortalRecipe?
    @ViewState private var credentials: [String: String] = [:]
    @ViewState private var issue: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            if existing != nil && recipe == nil {
                ProgressView().controlSize(.small).accessibilityLabel("正在读取登录信息")
            } else if let recipe {
                ScrollView {
                    VStack(alignment: .leading, spacing: 10) {
                        if let portal {
                            Text((portal.scheme == "http" ? "HTTP · " : "") + (portal.host ?? ""))
                                .font(.caption).foregroundStyle(.secondary)
                        }
                        ForEach(recipe.fields) { field in
                            let value = Binding(get: { credentials[field.id] ?? "" },
                                                set: { credentials[field.id] = $0 })
                            if !field.options.isEmpty {
                                Picker(field.label, selection: value) {
                                    Text("请选择").tag("")
                                    ForEach(field.options.keys.sorted(), id: \.self) { key in
                                        Text(field.options[key]!).tag(key)
                                    }
                                }
                            } else if field.secret { SecureField(field.label, text: value).textFieldStyle(.roundedBorder) }
                            else { TextField(field.label, text: value).textFieldStyle(.roundedBorder) }
                        }
                    }
                }.frame(maxHeight: 246)
            } else {
                TextField("登录地址（可留空）", text: $address).textFieldStyle(.roundedBorder)
            }
            if let issue { Text(issue).font(.caption).foregroundStyle(.red) }
            HStack {
                if let id = existing?.id {
                    Button("删除", role: .destructive) {
                        run {
                            try await model.remove(id)
                            credentials.removeAll()
                            close()
                        }
                    }
                    .foregroundStyle(.red)
                    .help("删除此校园网及保存的登录信息")
                }
                Spacer()
                Button("取消", action: close).keyboardShortcut(.cancelAction)
                if recipe == nil && existing == nil {
                    Button("识别登录页", action: identify).buttonStyle(CampusActionStyle())
                        .keyboardShortcut(.defaultAction)
                } else {
                    Button("保存并连接", action: save).buttonStyle(CampusActionStyle())
                        .disabled(recipe?.fields.contains { credentials[$0.id, default: ""].isEmpty } ?? true)
                        .keyboardShortcut(.defaultAction)
                }
            }.disabled(busy)
        }
        .task(id: existing?.id) {
            guard let profile = existing else { return }
            do {
                let values = try await model.credentials(for: profile)
                guard !Task.isCancelled else { return }
                credentials = values
            } catch {
                guard !Task.isCancelled else { return }
                issue = "无法读取钥匙串，请重新填写"
            }
            portal = profile.portal
            recipe = profile.recipe
        }
    }

    private func run(_ operation: @escaping @MainActor () async throws -> Void) {
        guard !busy else { return }
        busy = true
        issue = nil
        Task {
            defer { busy = false }
            do { try await operation() }
            catch let error as GuardError { issue = error.message }
            catch { issue = "操作暂未完成，请重试" }
        }
    }

    private func identify() {
        if !model.enabled { model.setEnabled(true) }
        run { (portal, recipe) = try await model.identify(address, on: snapshot) }
    }

    private func save() {
        guard let portal, let recipe else { return }
        run {
            let profile = SavedNetwork(id: existing?.id ?? UUID(), name: name,
                                       portal: portal, recipe: recipe, values: credentials)
            try await model.save(profile, addingOn: existing == nil ? snapshot : nil)
            credentials.removeAll()
            close()
        }
    }
}

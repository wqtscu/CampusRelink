import AppKit
import SwiftUI

typealias ViewState<Value> = SwiftUI.State<Value>

private extension Color {
    init(rgb: UInt32) {
        self.init(red: Double(rgb >> 16) / 255, green: Double((rgb >> 8) & 255) / 255, blue: Double(rgb & 255) / 255)
    }
}

private let panelWidth: CGFloat = 336
private let accent = Color(rgb: 0x245FDB)
private let ink = Color(rgb: 0x152540)
private let muted = Color(rgb: 0x566883)
private let paper = Color(rgb: 0xF4F7FC)
private let cardBorder = Color(rgb: 0xDCE5F1)
private let ice = Color(rgb: 0xE9F1FF)
private let danger = Color(rgb: 0xAD3935)

private struct CampusActionStyle: ButtonStyle {
    var primary = true
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        let shape = RoundedRectangle(cornerRadius: 9, style: .continuous)
        configuration.label
            .font(.system(size: 13, weight: primary ? .semibold : .medium))
            .foregroundStyle(primary ? .white : ink)
            .padding(.horizontal, 15)
            .frame(minHeight: 32)
            .background(primary ? accent : .white, in: shape)
            .overlay(shape.strokeBorder(primary ? .clear : cardBorder))
            .opacity(!isEnabled ? 0.5 : configuration.isPressed ? 0.78 : 1)
    }
}

private struct PressStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.opacity(configuration.isPressed ? 0.76 : 1)
    }
}

private struct CampusSwitchStyle: ToggleStyle {
    let symbol: String

    func makeBody(configuration: Configuration) -> some View {
        Button { configuration.isOn.toggle() } label: {
            HStack(spacing: 11) {
                Image(systemName: symbol)
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundStyle(accent)
                    .frame(width: 28, height: 28)
                    .background(ice, in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                    .accessibilityHidden(true)
                configuration.label
                Spacer()
                Capsule()
                    .fill(configuration.isOn ? accent : Color(rgb: 0x9AA8BD))
                    .frame(width: 38, height: 22)
                    .overlay(alignment: configuration.isOn ? .trailing : .leading) {
                        Circle().fill(.white).frame(width: 18, height: 18)
                            .shadow(color: .black.opacity(0.14), radius: 1, y: 1).padding(2)
                    }
                    .accessibilityHidden(true)
            }
            .padding(.horizontal, 15)
            .frame(height: 51)
            .contentShape(Rectangle())
        }
        .buttonStyle(PressStyle())
        .accessibilityRepresentation {
            Toggle(isOn: configuration.$isOn) { configuration.label }.toggleStyle(.switch)
        }
    }
}

private extension Quality {
    var colors: [Color] {
        switch self {
        case .offline: return [Color(rgb: 0x3B4C5D), Color(rgb: 0x758A95)]
        case .weak: return [Color(rgb: 0x80400C), Color(rgb: 0xD38A21)]
        case .good: return [Color(rgb: 0x143BA4), Color(rgb: 0x278CF4)]
        }
    }
}

private struct Art: View {
    let image: NSImage?
    let size: CGFloat
    var body: some View {
        Group {
            if let image { Image(nsImage: image).resizable() }
            else { Image(systemName: "wifi").resizable().padding(10) }
        }
        .aspectRatio(contentMode: .fit)
        .frame(width: size, height: size)
        .accessibilityHidden(true)
    }
}

private struct StatusCard: View {
    let state: CampusStatus
    let network: String?
    let image: NSImage?
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        ZStack(alignment: .trailing) {
            LinearGradient(colors: state.quality.colors, startPoint: .leading, endPoint: .trailing)
            // Keep the signal rings behind the illustration, clear of the status text.
            ZStack {
                ZStack {
                    Circle().stroke(.white.opacity(0.12), lineWidth: 1).frame(width: 174, height: 174)
                    Circle().stroke(.white.opacity(0.21), lineWidth: 1).frame(width: 134, height: 134)
                }
                .mask(LinearGradient(stops: [.init(color: .clear, location: 0.15),
                                              .init(color: .white, location: 0.41)],
                                     startPoint: .leading, endPoint: .trailing))
                Circle().fill(.white.opacity(0.12)).frame(width: 108, height: 108)
                Circle().fill(.white.opacity(0.94)).frame(width: 88, height: 88)
                Art(image: image, size: 70).id(state.quality)
                    .transition(.opacity.combined(with: .scale(scale: 0.91)))
            }
            .frame(width: 136, height: 148)
            VStack(alignment: .leading, spacing: 7) {
                Text(state.title)
                    .font(.system(size: 26, weight: .bold))
                    .lineLimit(1).minimumScaleFactor(0.8)
                let detail = state.detail.isEmpty ? network : state.detail
                if let detail, !detail.isEmpty {
                    HStack(spacing: 5) {
                        if state.detail.isEmpty {
                            Image(systemName: "wifi").font(.system(size: 12, weight: .semibold))
                                .accessibilityHidden(true)
                        }
                        Text(detail).lineLimit(2).fixedSize(horizontal: false, vertical: true)
                    }
                    .font(.system(size: 13))
                    .foregroundStyle(.white.opacity(0.97))
                }
                if let latency = state.latency {
                    HStack(spacing: 5) {
                        Image(systemName: "waveform.path.ecg").accessibilityHidden(true)
                        Text("\(latency) ms").monospacedDigit()
                    }
                    .font(.system(size: 12, weight: .semibold))
                    .padding(.horizontal, 10).frame(height: 24)
                    .background(.black.opacity(0.17), in: Capsule())
                    .padding(.top, 5)
                }
            }
            .foregroundStyle(.white)
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.leading, 20).padding(.trailing, 124)
        }
        .frame(height: 148)
        .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
        .animation(reduceMotion ? nil : .easeOut(duration: 0.24), value: state.quality)
        .accessibilityElement(children: .combine)
    }
}

private struct IssueMessage: View {
    let text: String

    var body: some View {
        Label(text, systemImage: "exclamationmark.circle")
            .font(.system(size: 12)).foregroundStyle(danger)
            .fixedSize(horizontal: false, vertical: true)
    }
}

struct HomeView: View {
    @ObservedObject var model: CampusModel
    let onUninstall: () -> Void
    @ViewState private var editing = false
    private let artwork = ["mark", "offline", "weak", "good"].reduce(into: [String: NSImage]()) { images, name in
        if let url = Bundle.main.url(forResource: name, withExtension: "png") {
            images[name] = NSImage(contentsOf: url)
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 10) {
                Art(image: artwork["mark"], size: 32)
                HStack(alignment: .firstTextBaseline, spacing: 7) {
                    Text("校园续连").font(.system(size: 19, weight: .semibold))
                    Text("CampusRelink").font(.system(size: 12, weight: .medium)).foregroundStyle(muted)
                }
                Spacer()
                Button {
                    model.setEditing(true)
                    editing = true
                } label: {
                    Image(systemName: "plus")
                        .font(.system(size: 16, weight: .semibold))
                        .foregroundStyle(.white)
                        .frame(width: 32, height: 32)
                        .background(accent, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                        .contentShape(Rectangle())
                }
                .buttonStyle(PressStyle())
                .help("添加校园网或修改登录信息")
                .accessibilityLabel("添加校园网或修改登录信息")
            }
            .frame(height: 38)

            let state = model.display
            StatusCard(state: state, network: model.wifi.name, image: artwork[state.quality.rawValue])

            let shape = RoundedRectangle(cornerRadius: 17, style: .continuous)
            VStack(spacing: 0) {
                Toggle("自动连接", isOn: Binding(get: { model.enabled }, set: model.setEnabled))
                    .toggleStyle(CampusSwitchStyle(symbol: "arrow.triangle.2.circlepath"))
                Rectangle().fill(cardBorder).frame(height: 1).padding(.leading, 54).padding(.trailing, 15)
                Toggle("登录时启动", isOn: Binding(get: { model.startStatus == .enabled }, set: model.setStartup))
                    .toggleStyle(CampusSwitchStyle(symbol: "power"))
            }
            .font(.system(size: 14, weight: .medium))
            .background(shape.fill(.white).shadow(color: ink.opacity(0.04), radius: 4, y: 2))
            .overlay(shape.strokeBorder(cardBorder))

            if model.startStatus == .requiresApproval {
                Button("批准登录项", action: model.openStartupSettings).buttonStyle(CampusActionStyle())
            }
            if let issue = model.issue { IssueMessage(text: issue) }

            Button("卸载校园续连…", action: onUninstall)
                .buttonStyle(.borderless)
                .font(.system(size: 12))
                .foregroundStyle(muted)
                .frame(maxWidth: .infinity, minHeight: 20)
        }
        .padding(.horizontal, 18).padding(.vertical, 14)
        .frame(width: panelWidth)
        .foregroundStyle(ink)
        .background(paper)
        .tint(accent)
        .preferredColorScheme(.light)
        .sheet(isPresented: $editing, onDismiss: { model.setEditing(false) }) {
            NetworkEditor(model: model, snapshot: model.wifi) { editing = false }
        }
    }
}

private struct InputStyle: ViewModifier {
    @FocusState private var focused: Bool

    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: 9, style: .continuous)
        content
            .textFieldStyle(.plain)
            .focused($focused)
            .padding(.horizontal, 10)
            .frame(minHeight: 34)
            .background(.white, in: shape)
            .overlay(shape.strokeBorder(focused ? accent : cardBorder, lineWidth: focused ? 1.5 : 1))
    }
}

struct NetworkEditor: View {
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

        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 12) {
                Image(systemName: "wifi")
                    .font(.system(size: 19, weight: .semibold))
                    .frame(width: 40, height: 40)
                    .foregroundStyle(accent)
                    .background(ice, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 3) {
                    Text(profile == nil ? "添加校园网" : "登录信息").font(.system(size: 19, weight: .semibold))
                    if others.isEmpty, let name {
                        Text(name).foregroundStyle(muted).lineLimit(1).truncationMode(.middle)
                    }
                }
            }
            if !others.isEmpty {
                Picker("校园网", selection: $selectedID) {
                    Text(current ?? "添加校园网").tag(nil as UUID?)
                    ForEach(others) { Text($0.name).tag(Optional($0.id)) }
                }
                .lineLimit(1)
                .disabled(busy)
            }
            if let name {
                ProfileEditor(model: model, name: name, snapshot: snapshot, existing: profile, busy: $busy, close: close)
                    .id(name)
            } else {
                HStack {
                    Button("取消", action: close).buttonStyle(CampusActionStyle(primary: false))
                        .keyboardShortcut(.cancelAction)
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
        .frame(width: panelWidth)
        .foregroundStyle(ink)
        .background(paper)
        .tint(accent)
        .preferredColorScheme(.light)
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

    private func caption(_ label: String) -> some View {
        Text(label).font(.system(size: 12, weight: .medium)).foregroundStyle(muted)
            .fixedSize(horizontal: false, vertical: true)
            .accessibilityHidden(true)
    }

    private func fields(_ recipe: PortalRecipe) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            if let portal {
                Label((portal.scheme == "http" ? "HTTP · " : "") + (portal.host ?? ""), systemImage: "globe")
                    .font(.system(size: 12, weight: .medium)).foregroundStyle(muted)
                    .fixedSize(horizontal: false, vertical: true)
            }
            ForEach(recipe.fields) { field in
                let value = Binding(get: { credentials[field.id] ?? "" },
                                    set: { credentials[field.id] = $0 })
                VStack(alignment: .leading, spacing: 5) {
                    caption(field.label)
                    if !field.options.isEmpty {
                        Picker(field.label, selection: value) {
                            Text("请选择").tag("")
                            ForEach(field.options.keys.sorted(), id: \.self) { key in
                                Text(field.options[key]!).tag(key)
                            }
                        }
                        .labelsHidden()
                        .controlSize(.large)
                    } else if field.secret {
                        SecureField(field.label, text: value, prompt: Text("")).modifier(InputStyle())
                    } else {
                        TextField(field.label, text: value, prompt: Text("")).modifier(InputStyle())
                    }
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            if existing != nil && recipe == nil {
                ProgressView().controlSize(.small).accessibilityLabel("正在读取登录信息")
            } else if let recipe {
                ViewThatFits(in: .vertical) {
                    fields(recipe).fixedSize(horizontal: false, vertical: true)
                    ScrollView { fields(recipe) }
                }
                .frame(maxHeight: 246)
            } else {
                VStack(alignment: .leading, spacing: 5) {
                    caption("登录地址（可留空）")
                    TextField("登录地址（可留空）", text: $address, prompt: Text("")).modifier(InputStyle())
                }
            }
            if let issue { IssueMessage(text: issue) }
            HStack(spacing: 9) {
                if let id = existing?.id {
                    Button("删除", role: .destructive) {
                        run {
                            try await model.remove(id)
                            credentials.removeAll()
                            close()
                        }
                    }
                    .buttonStyle(PressStyle())
                    .foregroundStyle(danger)
                    .help("删除此校园网及保存的登录信息")
                }
                Spacer()
                Button("取消", action: close).buttonStyle(CampusActionStyle(primary: false))
                    .keyboardShortcut(.cancelAction)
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

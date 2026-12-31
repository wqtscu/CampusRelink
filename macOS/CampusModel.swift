import AppKit
import CoreLocation
import Network
import OSLog
import ServiceManagement
import SwiftUI

@MainActor final class CampusModel: NSObject, ObservableObject, CLLocationManagerDelegate {
    @Published private(set) var profiles: [SavedNetwork] = []
    @Published private(set) var wifi = WiFiSnapshot()
    @Published private(set) var status = CampusStatus(detail: "等待校园 Wi-Fi")
    @Published private(set) var enabled = ConnectionControl.enabled
    @Published private(set) var startStatus = SMAppService.mainApp.status
    @Published var issue: String?

    var active: SavedNetwork? { profiles.first { $0.enabled && $0.name == wifi.name && wifi.connected } }
    var display: CampusStatus { enabled ? status : CampusStatus(title: "已暂停") }

    private let location = CLLocationManager()
    private let wifiPath = NWPathMonitor(requiredInterfaceType: .wifi)
    private let systemPath = NWPathMonitor()
    private let log = Logger(subsystem: "app.campusguard.desktop", category: "connectivity")
    private let store: NetworkStore
    private let readWiFi: () -> WiFiSnapshot
    private let makeRequest: (WiFiSnapshot, URL?) -> PortalRequest
    private let measureInternet: @Sendable () async throws -> CampusStatus
    private var observers: [NSObjectProtocol] = []
    private var schedule: Task<Void, Never>?
    private var transaction: Task<Void, Never>?
    private var qualitySample: Task<Void, Never>?
    private var monitoringActivity: NSObjectProtocol?
    private var generation = UUID()
    private var suspended = false
    private var editing = false
    private var loaded = false
    private var failures = 0
    private var verifyCampusSession = false
    var statusChanged: (() -> Void)?

    init(store: NetworkStore = .shared,
         readWiFi: @escaping () -> WiFiSnapshot = WiFiSnapshot.read,
         makeRequest: @escaping (WiFiSnapshot, URL?) -> PortalRequest = requestBound,
         measureInternet: @escaping @Sendable () async throws -> CampusStatus = { try await InternetHealth.measure() }) {
        self.store = store
        self.readWiFi = readWiFi
        self.makeRequest = makeRequest
        self.measureInternet = measureInternet
        super.init()
    }

    func start() {
        location.delegate = self
        let center = NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.willSleepNotification, NSWorkspace.didWakeNotification, NSWorkspace.screensDidWakeNotification] {
            observers.append(center.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in
                    guard let self else { return }
                    switch name {
                    case NSWorkspace.willSleepNotification:
                        self.suspended = true
                    case NSWorkspace.didWakeNotification:
                        self.suspended = false
                        self.log.notice("Mac woke from sleep")
                    default:
                        guard !self.suspended else { return }
                        self.log.notice("Display woke from sleep")
                    }
                    self.restart()
                }
            })
        }
        let queue = DispatchQueue(label: "app.campusguard.desktop.network", qos: .utility)
        for path in [wifiPath, systemPath] {
            path.pathUpdateHandler = { [weak self] _ in
                // The route can change even while the Wi-Fi network and interface stay the same.
                Task { @MainActor in self?.restart() }
            }
            path.start(queue: queue)
        }
        Task { await loadProfiles() }
    }

    func loadProfiles() async {
        do {
            profiles = try await store.all()
            if profiles.isEmpty, !UserDefaults.standard.bool(forKey: "lightlink.migrated"),
               let legacy = Vault.read(), !legacy.account.isEmpty, !legacy.password.isEmpty {
                let url = URL(string: portalBase)!
                let profile = SavedNetwork(name: "smse", portal: url, recipe: PortalRules.campus,
                                           values: ["DDDDD": legacy.account, "upass": legacy.password])
                try await store.save(profile, creating: true)
                profiles = try await store.all()
                UserDefaults.standard.set(true, forKey: "lightlink.migrated")
            }
            loaded = true
        } catch { issue = "无法读取已保存的校园网" }
        restart()
    }

    func stop() {
        suspended = true
        schedule?.cancel()
        transaction?.cancel()
        cancelQualitySample()
        setMonitoringActivity(false)
        wifiPath.cancel()
        systemPath.cancel()
        observers.forEach { NSWorkspace.shared.notificationCenter.removeObserver($0) }
        observers.removeAll()
    }

    nonisolated func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        Task { @MainActor in self.restart() }
    }

    func openWiFi() { openSettings("com.apple.wifi-settings-extension") }

    func requestWiFiAccess() {
        if location.authorizationStatus == .notDetermined { location.requestWhenInUseAuthorization() }
        else { openSettings("com.apple.preference.security?Privacy_LocationServices") }
    }

    private func openSettings(_ path: String) {
        if let url = URL(string: "x-apple.systempreferences:" + path) { NSWorkspace.shared.open(url) }
    }

    func setEnabled(_ value: Bool) {
        enabled = value
        ConnectionControl.enabled = value
        restart()
    }

    func setStartup(_ value: Bool) {
        issue = nil
        do {
            if value { try SMAppService.mainApp.register() }
            else { try SMAppService.mainApp.unregister() }
        } catch {
            issue = "请在系统设置确认登录项"
        }
        refreshStartup()
    }

    func refreshStartup() { startStatus = SMAppService.mainApp.status }

    func checkWhenOpened() {
        guard loaded, enabled, !suspended, !editing, transaction == nil, status.quality != .good else { return }
        restart()
    }

    func openStartupSettings() { SMAppService.openSystemSettingsLoginItems() }

    func setEditing(_ value: Bool) {
        guard editing != value else { return }
        editing = value
        restart()
    }

    func refreshWiFi() {
        let current = readWiFi()
        if wifi != current { wifi = current }
    }

    func credentials(for profile: SavedNetwork) async throws -> [String: String] {
        try await store.credentials(for: profile.id)
    }

    func identify(_ address: String, on snapshot: WiFiSnapshot) async throws -> (URL, PortalRecipe) {
        guard snapshot.matches(readWiFi()) else { throw GuardError(message: "Wi-Fi 已切换，请重新识别") }
        return try await CampusEngine(request: makeRequest(snapshot, nil), store: store).identify(address: address)
    }

    func save(_ profile: SavedNetwork, addingOn snapshot: WiFiSnapshot?) async throws {
        await transaction?.value
        guard !profiles.contains(where: { $0.name == profile.name && $0.id != profile.id }) else {
            throw GuardError(message: "这个 Wi-Fi 已添加")
        }
        if let snapshot, snapshot.name != profile.name || !snapshot.matches(readWiFi()) {
            throw GuardError(message: "Wi-Fi 已切换，请重新添加")
        }
        let first = profiles.isEmpty
        try await store.save(profile, creating: snapshot != nil)
        profiles = try await store.all()
        if first && startStatus == .notRegistered { setStartup(true) }
        setEnabled(true)
    }

    func remove(_ id: UUID) async throws {
        await transaction?.value
        try await store.delete(id)
        // Do not recreate a deliberately removed pre-profile account.
        UserDefaults.standard.set(true, forKey: "lightlink.migrated")
        profiles.removeAll { $0.id == id }
    }

    func restart() {
        generation = UUID()
        schedule?.cancel()
        transaction?.cancel()
        refreshWiFi()
        cancelQualitySample()
        verifyCampusSession = true
        setMonitoringActivity(loaded && enabled && !suspended && !editing && active != nil)
        failures = 0
        status = CampusStatus(detail: inactiveDetail)
        statusChanged?()
        enqueue(after: 0.3)
    }

    private var inactiveDetail: String {
        if suspended { return "等待唤醒" }
        if !wifi.connected { return "等待校园 Wi-Fi" }
        if wifi.name == nil { return "需要识别 Wi-Fi 名称" }
        return active == nil ? "当前 Wi-Fi 未添加" : "正在检查连接"
    }

    private func enqueue(after delay: Double) {
        guard loaded, enabled, !suspended, !editing else { return }
        schedule?.cancel()
        schedule = Task { [weak self] in
            do { try await Task.sleep(for: .seconds(delay)) }
            catch { return }
            self?.cycle()
        }
    }

    private func cycle() {
        guard loaded, enabled, !suspended, !editing else { return }
        if transaction != nil { enqueue(after: 0.3); return }
        let oldWiFi = wifi
        refreshWiFi()
        if oldWiFi != wifi {
            publish(CampusStatus(detail: inactiveDetail))
            cancelQualitySample()
            verifyCampusSession = true
            failures = 0
        }
        setMonitoringActivity(active != nil)
        guard let profile = active else {
            if !profiles.isEmpty && (!wifi.connected || wifi.name == nil) && failures < 3 {
                failures += 1
                enqueue(after: CampusPolling.failureInterval(count: failures))
            } else {
                enqueue(after: 15)
            }
            return
        }
        let token = generation, snapshot = wifi
        let verifySession = verifyCampusSession
        verifyCampusSession = false
        let engine = CampusEngine(request: makeRequest(snapshot, profile.portal), store: store)
        transaction = Task {
            defer { transaction = nil }
            let result: CampusConnection
            do {
                result = try await engine.check(profile, verifySession: verifySession) { @MainActor [weak self] in
                    guard let self, !Task.isCancelled, self.generation == token,
                          self.qualitySample != nil || verifySession else { return }
                    self.cancelQualitySample()
                    self.publish(CampusStatus(title: "正在重连"))
                }
            } catch is CancellationError {
                if token == generation { restart() }
                return
            } catch let error as GuardError { result = .offline(error.message) }
            catch { result = .offline("暂时无法检查校园网") }

            guard !Task.isCancelled, token == generation, snapshot.matches(readWiFi()) else {
                if token == generation { restart() }
                return
            }
            switch result {
            case .online:
                if profile.retryAfter > .distantPast,
                   let index = profiles.firstIndex(where: { $0.id == profile.id }) {
                    profiles[index].retryAfter = .distantPast
                }
                failures = 0
                enqueue(after: verifyCampusSession ? 0 : CampusPolling.onlineInterval(kind: profile.recipe.kind))
                monitorInternet(snapshot: snapshot, token: token)
            case let .offline(detail, retryIn):
                cancelQualitySample()
                publish(CampusStatus(detail: detail))
                failures = min(failures + 1, 4)
                enqueue(after: retryIn ?? CampusPolling.failureInterval(count: failures))
            }
            // Refresh metadata after a retry deadline changed, not on every heartbeat.
            if case .offline = result, let updated = try? await store.profile(id: profile.id),
               !Task.isCancelled, token == generation,
               let index = profiles.firstIndex(where: { $0.id == profile.id }),
               profiles[index].retryAfter != updated.retryAfter || profiles[index].rejection != updated.rejection {
                profiles[index] = updated
            }
        }
    }

    private func publish(_ newStatus: CampusStatus) {
        guard status != newStatus else { return }
        if status.title != newStatus.title { log.notice("Status: \(newStatus.title, privacy: .public)") }
        status = newStatus
        statusChanged?()
    }

    private func monitorInternet(snapshot: WiFiSnapshot, token: UUID) {
        guard qualitySample == nil else { return }
        publish(.checkingInternet)
        qualitySample = Task { [weak self, measureInternet] in
            defer {
                if !Task.isCancelled, self?.generation == token { self?.qualitySample = nil }
            }
            var misses = 0
            while !Task.isCancelled {
                let sample = (try? await measureInternet()) ?? .internetUnavailable
                guard !Task.isCancelled, self?.generation == token,
                      let current = self?.readWiFi(),
                      snapshot.matches(current) else { return }
                self?.publish(sample)
                misses = sample.quality == .offline ? min(misses + 1, 5) : 0
                switch misses {
                case 0: self?.verifyCampusSession = false
                case 1: self?.scheduleAuthenticationCheck(verifySession: false)
                case 2, 4: self?.scheduleAuthenticationCheck(verifySession: true)
                default: break
                }
                let delay = misses == 0 ? CampusPolling.qualityInterval : CampusPolling.qualityRetryInterval(attempt: misses)
                do { try await Task.sleep(for: .seconds(delay)) }
                catch { return }
            }
        }
    }

    private func scheduleAuthenticationCheck(verifySession: Bool) {
        if verifySession && active?.recipe.kind == "campus" { verifyCampusSession = true }
        if transaction == nil { enqueue(after: 0) }
    }

    private func cancelQualitySample() {
        qualitySample?.cancel()
        qualitySample = nil
    }

    private func setMonitoringActivity(_ active: Bool) {
        if active && monitoringActivity == nil {
            // Keep the opted-in heartbeat timely in the background while allowing system sleep.
            monitoringActivity = ProcessInfo.processInfo.beginActivity(
                options: .userInitiatedAllowingIdleSystemSleep, reason: "校园网自动重连")
        } else if !active, let activity = monitoringActivity {
            ProcessInfo.processInfo.endActivity(activity)
            monitoringActivity = nil
        }
    }

}

#if LIGHTLINK_PREVIEW
extension CampusModel {
    func preview(_ mode: String) {
        enabled = mode != "paused"
        startStatus = .notRegistered
        profiles = []
        issue = nil
        let name = mode == "long" ? "Campus-Network-For-Visitors-2026" : "Campus Wi-Fi"
        wifi = WiFiSnapshot(name: name, interface: "en0", connected: true)
        switch mode {
        case "good", "long": status = .online([68, 72])
        case "weak": status = .online([380, nil])
        case "unreachable":
            status = .internetUnavailable
            issue = "模拟错误，暂时无法读取校园网登录信息，请检查当前配置后重试。"
        case "offline": wifi = WiFiSnapshot()
        case "permission": wifi.name = nil
        default: status = CampusStatus(detail: "等待校园 Wi-Fi")
        }
        if mode == "edit" || mode == "many-fields" {
            let site = URL(string: "https://example.invalid")!
            var fields = [LoginField(id: "account", label: "校园网账号"),
                          LoginField(id: "password", label: "密码", secret: true),
                          LoginField(id: "service", label: "运营商", options: ["campus": "校园网"])]
            if mode == "many-fields" {
                fields += (4...8).map { LoginField(id: "demo\($0)", label: "附加选项 \($0)") }
            }
            profiles = [SavedNetwork(name: name, portal: site,
                recipe: PortalRecipe(kind: "form", action: site, fields: fields), values: [:])]
        }
        statusChanged?()
    }
}
#endif

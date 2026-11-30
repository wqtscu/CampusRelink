import Foundation
import Security

enum ConnectionControl {
    private static var defaults: UserDefaults { .standard }
    static var enabled: Bool {
        get { defaults.object(forKey: "lightlink.enabled") as? Bool ?? true }
        set { defaults.set(newValue, forKey: "lightlink.enabled") }
    }
}

protocol SecretStorage: Sendable {
    func read(_ id: UUID) throws -> [String: String]
    func save(_ values: [String: String], id: UUID) throws
    func remove(_ id: UUID) throws
}
struct MacSecrets: SecretStorage {
    var service = "app.campusguard.desktop.networks"
    private func query(_ id: UUID) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword,
         kSecAttrService as String: service,
         kSecAttrAccount as String: id.uuidString]
    }
    func read(_ id: UUID) throws -> [String: String] {
        var q = query(id); q[kSecReturnData as String] = true; q[kSecMatchLimit as String] = kSecMatchLimitOne
        var item: CFTypeRef?
        let status = SecItemCopyMatching(q as CFDictionary, &item)
        if status == errSecItemNotFound { return [:] }
        guard status == errSecSuccess, let bytes = item as? Data else { throw GuardError(message: "请解锁本机钥匙串后重试") }
        return try JSONDecoder().decode([String: String].self, from: bytes)
    }
    func save(_ values: [String: String], id: UUID) throws {
        let q = query(id), data = try JSONEncoder().encode(values)
        let status = SecItemUpdate(q as CFDictionary, [kSecValueData as String: data] as CFDictionary)
        if status == errSecItemNotFound {
            var add = q; add[kSecValueData as String] = data
            add[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
            guard SecItemAdd(add as CFDictionary, nil) == errSecSuccess else { throw GuardError(message: "无法保存登录信息") }
        } else if status != errSecSuccess { throw GuardError(message: "无法更新登录信息") }
    }
    func remove(_ id: UUID) throws {
        let status = SecItemDelete(query(id) as CFDictionary)
        guard status == errSecSuccess || status == errSecItemNotFound else { throw GuardError(message: "登录信息尚未删除，请解锁钥匙串后重试") }
    }
}

actor NetworkStore {
    static let shared = NetworkStore()
    let root: URL
    private let secrets: any SecretStorage
    init(root: URL? = nil, secrets: any SecretStorage = MacSecrets()) {
        self.root = root ?? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("LightLink/Networks", isDirectory: true)
        self.secrets = secrets
    }
    private func prepare() throws {
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
    }
    func all() throws -> [SavedNetwork] {
        try prepare()
        return try FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)
            .filter { $0.pathExtension == "json" && UUID(uuidString: $0.deletingPathExtension().lastPathComponent) != nil }
            .map { url in
                try JSONDecoder().decode(SavedNetwork.self, from: Data(contentsOf: url))
            }.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }
    func profile(id: UUID) throws -> SavedNetwork? {
        let file = root.appendingPathComponent(id.uuidString + ".json")
        guard FileManager.default.fileExists(atPath: file.path) else { return nil }
        return try JSONDecoder().decode(SavedNetwork.self, from: Data(contentsOf: file))
    }

    func credentials(for id: UUID) throws -> [String: String] { try secrets.read(id) }

    func save(_ network: SavedNetwork, creating: Bool = false) throws {
        try prepare()
        let file = root.appendingPathComponent(network.id.uuidString + ".json")
        guard creating || FileManager.default.fileExists(atPath: file.path) else { throw GuardError(message: "这个网络已删除") }
        let old = network.values.isEmpty ? nil : try secrets.read(network.id)
        if let old, old != network.values { try secrets.save(network.values, id: network.id) }
        var publicCopy = network; publicCopy.values = [:]
        do {
            try JSONEncoder().encode(publicCopy).write(to: file, options: .atomic)
            try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: file.path)
        } catch {
            if let old, old != network.values {
                if old.isEmpty { try? secrets.remove(network.id) } else { try? secrets.save(old, id: network.id) }
            }
            throw error
        }
    }
    func delete(_ id: UUID) throws {
        try secrets.remove(id)
        let file = root.appendingPathComponent(id.uuidString + ".json")
        if FileManager.default.fileExists(atPath: file.path) { try FileManager.default.removeItem(at: file) }
    }
}

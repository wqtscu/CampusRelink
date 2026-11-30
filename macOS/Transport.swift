import CampusHTTP
import CoreWLAN
import Foundation

struct WiFiSnapshot: Equatable, Sendable {
    var name: String?
    var interface: String?
    var connected = false

    static func read() -> Self {
        guard let wifi = CWWiFiClient.shared().interface() else { return Self() }
        return Self(name: wifi.ssid(), interface: wifi.interfaceName,
                    connected: wifi.powerOn() && wifi.serviceActive() && wifi.transmitRate() > 0)
    }

    func matches(_ other: Self) -> Bool {
        connected && name != nil && interface != nil && self == other
    }
}

struct PortalReply {
    let code: Int
    let text: String
    let location: String?
}

typealias PortalRequest = @Sendable (URL, Data?, String) async throws -> PortalReply

enum PortalRoute {
    static func usesWiFiScope(_ url: URL, portal: URL?) -> Bool {
        if CampusPortal.captiveProbes.contains(url) { return true }
        guard PortalRules.allowed(url) else { return false }
        if PortalRules.sameOrigin(url, CampusPortal.gateway) { return true }
        if let portal, PortalRules.sameOrigin(url, portal) { return true }
        // Discovery may follow a credential-free redirect to a private portal.
        return url.host.map(PortalRules.isPrivateIPv4) ?? false
    }
}

final class HTTPRequest: @unchecked Sendable {
    private let lock = NSLock()
    private var cancelled = false

    func cancel() { lock.withLock { cancelled = true } }

    private var isCancelled: Bool { lock.withLock { cancelled } }

    func run(_ url: URL, body: Data?, method: String, interface: String, scopeRoute: Bool) throws -> PortalReply {
        guard ["http", "https"].contains(url.scheme), url.user == nil, url.password == nil else {
            throw GuardError(message: "登录地址无效")
        }
        guard (body?.count ?? 0) <= 32_768 else { throw GuardError(message: "登录信息过长") }
        let timeout = url.path == "/drcom/chkstatus" || CampusPortal.captiveProbes.contains(url) ? 1_500 : 5_000
        var response = CampusHTTPResponse()
        defer { campus_http_release(&response) }
        let result = (body ?? Data()).withUnsafeBytes { bytes in
            campus_http_request(url.absoluteString, interface, scopeRoute, method,
                                bytes.bindMemory(to: UInt8.self).baseAddress, bytes.count, timeout,
                                { context in
                                    guard let context else { return false }
                                    return Unmanaged<HTTPRequest>.fromOpaque(context).takeUnretainedValue().isCancelled
                                }, Unmanaged.passUnretained(self).toOpaque(), &response)
        }
        if isCancelled { throw CancellationError() }
        guard result else {
            if scopeRoute {
                throw GuardError(message: "认证地址不可达，若使用 VPN 请将该地址设为直连")
            }
            throw URLError(.cannotConnectToHost)
        }
        let payload = response.bytes.map { Data(bytes: $0, count: response.length) } ?? Data()
        let gb = CFStringConvertEncodingToNSStringEncoding(CFStringEncoding(CFStringEncodings.GB_18030_2000.rawValue))
        let text = String(data: payload, encoding: .utf8) ?? String(data: payload, encoding: .init(rawValue: gb)) ?? ""
        return PortalReply(code: response.status, text: text, location: response.redirect.map { String(cString: $0) })
    }
}

func requestBound(to snapshot: WiFiSnapshot, portal: URL? = nil) -> PortalRequest {
    { url, body, method in
        try Task.checkCancellation()
        guard ConnectionControl.enabled, snapshot.matches(.read()), let interface = snapshot.interface,
              interface.range(of: "^en[0-9]+$", options: .regularExpression) != nil else { throw CancellationError() }
        if CampusPortal.captiveProbes.contains(url), body != nil || method != "GET" {
            throw GuardError(message: "连接检测请求无效")
        }
        let job = HTTPRequest()
        let scopeRoute = PortalRoute.usesWiFiScope(url, portal: portal)
        let response = try await withTaskCancellationHandler {
            try await Task.detached(priority: .utility) {
                try job.run(url, body: body, method: method, interface: interface, scopeRoute: scopeRoute)
            }.value
        } onCancel: { job.cancel() }
        try Task.checkCancellation()
        guard ConnectionControl.enabled, snapshot.matches(.read()) else { throw CancellationError() }
        return response
    }
}

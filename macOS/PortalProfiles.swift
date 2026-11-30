import Foundation
import CryptoKit

struct LoginField: Codable, Identifiable, Equatable {
    var id: String
    var label: String
    var secret = false
    var options: [String: String] = [:]
}
struct PortalRecipe: Codable, Equatable {
    var kind: String
    var action: URL
    var fields: [LoginField]
    var charset: String = "UTF-8"
    var fingerprint: String {
        let parts = fields.map { "\($0.id):\($0.secret):\($0.options.keys.sorted().joined(separator: ","))" }
        return SHA256.hash(data: Data(([kind, action.absoluteString] + parts).joined(separator: "|").utf8)).map { String(format: "%02x", $0) }.joined()
    }
}
struct SavedNetwork: Codable, Identifiable {
    var id = UUID()
    var name: String
    var portal: URL
    var recipe: PortalRecipe
    var values: [String: String]
    var enabled = true
    var retryAfter: Date = .distantPast
    var rejection = false
    var reloginAfter: Date?
}
enum PortalRules {
    static let campus = PortalRecipe(kind: "campus", action: URL(string: portalBase + "drcom/login")!,
        fields: [LoginField(id: "DDDDD", label: "校园网账号"), LoginField(id: "upass", label: "密码", secret: true)])

    static func allowed(_ url: URL) -> Bool {
        guard url.user == nil, url.password == nil, let host = url.host?.lowercased(), !host.isEmpty else { return false }
        if let port = url.port, !(1...65535).contains(port) { return false }
        if url.scheme == "https" { return true }
        return url.scheme == "http" && isPrivateIPv4(host)
    }
    static func isPrivateIPv4(_ host: String) -> Bool {
        let parts = host.split(separator: ".", omittingEmptySubsequences: false)
        guard parts.count == 4, parts.allSatisfy({ part in
            guard let value = Int(part), (0...255).contains(value) else { return false }
            return String(value) == part
        }) else { return false }
        let p = parts.map { Int($0)! }
        return p[0] == 10 || (p[0] == 172 && (16...31).contains(p[1])) || (p[0] == 192 && p[1] == 168)
    }
    static func sameOrigin(_ a: URL, _ b: URL) -> Bool {
        a.scheme == b.scheme && a.host?.lowercased() == b.host?.lowercased() && (a.port ?? (a.scheme == "https" ? 443 : 80)) == (b.port ?? (b.scheme == "https" ? 443 : 80))
    }
    static func parse(_ html: String, at url: URL) throws -> (PortalRecipe, [String: String]) {
        guard allowed(url) else { throw GuardError(message: "请使用 HTTPS 登录页或局域网认证地址") }
        let clean = html.replacingOccurrences(of: #"<!--[\s\S]*?-->"#, with: "", options: .regularExpression)
        if CampusPortal.isDynamic(clean) && url.host == "172.16.0.92" && url.scheme == "http" && (url.port ?? 80) == 80 {
            return (campus, [:])
        }
        guard !clean.lowercased().contains("captcha"), !clean.contains("验证码"), !clean.lowercased().contains("type=\"file\"") else {
            throw GuardError(message: "这个网络需要验证码或额外验证，暂不能无感登录")
        }
        for form in matches(#"<form\b([^>]*)>(.*?)</form\s*>"#, clean) {
            let a = attributes(form[1])
            guard a["method"]?.uppercased() == "POST", a["onsubmit"] == nil,
                  a["enctype"] == nil || a["enctype"] == "application/x-www-form-urlencoded",
                  let action = URL(string: a["action"] ?? "", relativeTo: url)?.absoluteURL,
                  sameOrigin(action, url) else { continue }
            var fields: [LoginField] = [], hidden: [String: String] = [:], invalid = false
            for input in matches(#"<input\b([^>]*)>"#, form[2]) {
                let attr = attributes(input[1]); let type = (attr["type"] ?? "text").lowercased()
                guard let name = attr["name"], !name.isEmpty else { continue }
                if ["submit", "button", "reset"].contains(type) { continue }
                if type == "hidden" { hidden[name] = attr["value"] ?? ""; continue }
                if !["text", "password", "email", "tel", "number"].contains(type) { invalid = true; continue }
                let label = attr["placeholder"] ?? attr["aria-label"] ?? labelFor(name)
                fields.append(LoginField(id: name, label: String(label.prefix(60)), secret: type == "password"))
            }
            for select in matches(#"<select\b([^>]*)>(.*?)</select\s*>"#, form[2]) {
                let attr = attributes(select[1]); guard let name = attr["name"] else { continue }
                var options: [String: String] = [:]
                for o in matches(#"<option\b([^>]*)>(.*?)</option\s*>"#, select[2]) {
                    let text = decodeHTML(o[2].replacingOccurrences(of: "<[^>]+>", with: "", options: .regularExpression))
                    options[attributes(o[1])["value"] ?? text] = String(text.prefix(60))
                }
                fields.append(LoginField(id: name, label: attr["aria-label"] ?? labelFor(name), options: options))
            }
            guard !invalid, !fields.isEmpty, fields.count <= 8,
                  Set(fields.map(\.id)).count == fields.count,
                  fields.contains(where: \.secret), !form[2].lowercased().contains("<textarea") else { continue }
            return (PortalRecipe(kind: "form", action: action, fields: fields, charset: clean.lowercased().contains("gb2312") ? "GB18030" : "UTF-8"), hidden)
        }
        throw GuardError(message: "暂未识别这个登录页。可以换用实际登录地址；验证码、短信和复杂登录页需要单独适配。")
    }
    static func labelFor(_ name: String) -> String {
        let key = name.lowercased()
        if ["ddddd", "username", "user", "account", "userid"].contains(key) { return "账号" }
        if ["upass", "password", "passwd", "pwd"].contains(key) { return "密码" }
        if key.contains("email") { return "邮箱" }
        if key.contains("service") || key.contains("isp") { return "运营商" }
        return name
    }
}


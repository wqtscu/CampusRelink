import Foundation
import CoreFoundation
import Security

let portalBase = "http://172.16.0.92/"

struct GuardError: Error, LocalizedError {
    let message: String
    var errorDescription: String? { message }
}
func matches(_ pattern: String, _ text: String) -> [[String]] {
    guard let r = try? NSRegularExpression(pattern: pattern, options: [.caseInsensitive, .dotMatchesLineSeparators]) else { return [] }
    let ns = text as NSString
    return r.matches(in: text, range: NSRange(location: 0, length: ns.length)).map { m in
        (0..<m.numberOfRanges).map { m.range(at: $0).location == NSNotFound ? "" : ns.substring(with: m.range(at: $0)) }
    }
}
func decodeHTML(_ s: String) -> String {
    s.replacingOccurrences(of: "&amp;", with: "&").replacingOccurrences(of: "&quot;", with: "\"")
        .replacingOccurrences(of: "&#39;", with: "'").replacingOccurrences(of: "&lt;", with: "<").replacingOccurrences(of: "&gt;", with: ">")
}
func attributes(_ tag: String) -> [String: String] {
    var d: [String: String] = [:]
    for m in matches("([a-zA-Z_][a-zA-Z0-9_:-]*)\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", tag) {
        d[m[1].lowercased()] = decodeHTML(m[2].isEmpty ? (m[3].isEmpty ? m[4] : m[3]) : m[2])
    }
    return d
}
enum PortalState { case online, login, unknown }
func portalRejected(_ html: String) -> Bool {
    !matches("<!--\\s*Dr\\.COM(?:1\\.0)?WebLoginID_2\\.htm\\s*-->", html).isEmpty
}
func portalState(_ html: String) -> PortalState {
    // The login template also mentions success/failure filenames inside JavaScript.
    // Only the server's HTML comment identifies the current page.
    if !matches("<!--\\s*Dr\\.COM(?:1\\.0)?WebLoginID_[13]\\.htm\\s*-->", html).isEmpty { return .online }
    if html.lowercased().contains("dr.com") && html.contains("DDDDD") && html.contains("upass") { return .login }
    return .unknown
}
func formBody(_ fields: [String: String], charset: String) -> Data {
    let enc = CFStringConvertEncodingToNSStringEncoding(CFStringEncoding(CFStringEncodings.GB_18030_2000.rawValue))
    func percent(_ value: String) -> String {
        let data = value.data(using: charset == "GB18030" ? String.Encoding(rawValue: enc) : .utf8) ?? Data()
        return data.map { b -> String in
            if (65...90).contains(b) || (97...122).contains(b) || (48...57).contains(b) || [45,46,95,126].contains(b) { return String(UnicodeScalar(b)) }
            return b == 32 ? "+" : String(format: "%%%02X", b)
        }.joined()
    }
    return fields.keys.sorted().map { percent($0) + "=" + percent(fields[$0]!) }.joined(separator: "&").data(using: .utf8)!
}

struct Credential: Codable { var account: String; var password: String }
enum Vault {
    private static let service = "app.campusguard.mac.portal"
    static func read() -> Credential? {
        let q: [String: Any] = [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: service,
            kSecAttrAccount as String: "172.16.0.92", kSecReturnData as String: true, kSecMatchLimit as String: kSecMatchLimitOne]
        var out: CFTypeRef?; guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let data = out as? Data else { return nil }
        return try? JSONDecoder().decode(Credential.self, from: data)
    }
}

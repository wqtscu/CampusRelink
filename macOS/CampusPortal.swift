import Foundation
import CoreFoundation

/// The campus adapter already verified on Android. Never log a login URL or response.
enum CampusPortal {
    static let gateway = URL(string: portalBase)!
    static let statusURL = URL(string: "drcom/chkstatus?callback=cg", relativeTo: gateway)!.absoluteURL
    static let logoutURL = URL(string: "drcom/logout?callback=cg", relativeTo: gateway)!.absoluteURL
    static let captiveProbe = URL(string: "http://captive.apple.com/hotspot-detect.html")!
    static let captiveProbes = [captiveProbe, URL(string: "http://www.msftconnecttest.com/connecttest.txt")!]

    enum State: Equatable { case online, login, unknown }

    private static func object(_ response: String) -> [String: Any]? {
        let text = response.trimmingCharacters(in: .whitespacesAndNewlines.union(CharacterSet(charactersIn: "\u{feff}")))
        let json: String
        if text.hasPrefix("{"), text.hasSuffix("}") { json = text }
        else {
            let pattern = #"^(?:cg|dr1000)\s*\(\s*(\{.*\})\s*\)\s*;?$"#
            guard let re = try? NSRegularExpression(pattern: pattern, options: [.dotMatchesLineSeparators]),
                  let match = re.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)),
                  let range = Range(match.range(at: 1), in: text) else { return nil }
            json = String(text[range])
        }
        guard let data = json.data(using: .utf8) else { return nil }
        return (try? JSONSerialization.jsonObject(with: data)) as? [String: Any]
    }

    // Only allowlisted numeric status metadata may leave the response parser.
    // Never expose msga, uid, addresses, the raw body or the credential-bearing URL.
    static func reasonCode(_ response: String) -> Int? {
        guard let value = object(response)?["msg"] else { return nil }
        if let number = value as? NSNumber {
            guard CFGetTypeID(number) != CFBooleanGetTypeID(), number.doubleValue == Double(number.intValue), (0...999).contains(number.intValue) else { return nil }
            return number.intValue
        }
        if let string = value as? String, let value = Int(string), (0...999).contains(value) { return value }
        return nil
    }
    static func isCredentialRejection(_ response: String) -> Bool {
        guard state(response) == .login, let code = reasonCode(response), [0, 1].contains(code), let obj = object(response) else { return false }
        // The school's own error mapper treats nonempty msga as a separate policy
        // failure, not proof that the password is wrong. Do not expose that text.
        return obj["msga"] == nil || obj["msga"] is NSNull || (obj["msga"] as? String) == ""
    }
    static func state(_ response: String) -> State {
        guard let result = object(response)?["result"] else { return .unknown }
        // Booleans and values such as 1.5 must not be mistaken for a successful login.
        if let number = result as? NSNumber {
            guard CFGetTypeID(number) != CFBooleanGetTypeID() else { return .unknown }
            if number == 0 { return .login }
            if number == 1 { return .online }
        }
        if let string = result as? String {
            if string == "0" { return .login }
            if string == "1" || string == "ok" { return .online }
        }
        return .unknown
    }

    static func isDynamic(_ html: String) -> Bool {
        html.range(of: #"src\s*=\s*['\"][^'\"]*a41\.js"#,
                   options: [.regularExpression, .caseInsensitive]) != nil
            && html.contains("DDDDD") && html.contains("upass")
    }

    static func requiresLogin(_ reply: PortalReply, from address: URL) -> Bool {
        if (300..<400).contains(reply.code), let location = reply.location,
           let target = URL(string: location, relativeTo: address)?.absoluteURL {
            return PortalRules.allowed(target) && PortalRules.sameOrigin(target, gateway)
        }
        return reply.code == 200 && portalState(reply.text) != .online && isDynamic(reply.text)
    }

    static func loginURL(account: String, password: String) -> URL {
        // This Dr.COM gateway routes by the literal query layout. Its own
        // a41.js explicitly places callback first; sorting the query returns 404.
        let fields = [("callback", "cg"), ("DDDDD", account), ("upass", password),
                      ("0MKKey", "123456"), ("R1", "0"), ("R3", "0"), ("R6", "1"), ("para", "00"), ("v6ip", "")]
        // Percent encoding also protects &, +, # and Unicode in credentials.
        var components = URLComponents(string: "http://172.16.0.92/drcom/login")!
        let encoded = fields.map { String(data: formBody([$0.0: $0.1], charset: "UTF-8"), encoding: .utf8)! }.joined(separator: "&")
        components.percentEncodedQuery = encoded
        return components.url!
    }
}

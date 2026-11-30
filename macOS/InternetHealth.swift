import Foundation

private final class InternetProbeDelegate: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

enum InternetHealth {
    typealias Probe = @Sendable (URL) async -> Int?
    static let baidu = URL(string: "https://www.baidu.com/")!
    static let tencent = URL(string: "https://www.qq.com/")!
    static let alternate = URL(string: "https://www.apple.com/library/test/success.html")!

    static func measure() async throws -> CampusStatus {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.urlCache = nil
        configuration.httpCookieStorage = nil
        configuration.urlCredentialStorage = nil
        configuration.httpShouldSetCookies = false
        configuration.timeoutIntervalForResource = 3
        configuration.timeoutIntervalForRequest = 3
        // The default proxy and route are intentional. This measures the path
        // used by the user's apps. Campus authentication uses another transport.
        let session = URLSession(configuration: configuration, delegate: InternetProbeDelegate(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        return try await measure { address in
            var request = URLRequest(url: address, cachePolicy: .reloadIgnoringLocalCacheData)
            request.httpMethod = address == alternate ? "GET" : "HEAD"
            request.setValue("no-cache", forHTTPHeaderField: "Cache-Control")
            let start = ContinuousClock.now
            guard let (data, response) = try? await session.data(for: request),
                  let http = response as? HTTPURLResponse, accepts(http.statusCode, data: data, at: address) else { return nil }
            let elapsed = start.duration(to: .now).components
            return Int(elapsed.seconds * 1_000 + elapsed.attoseconds / 1_000_000_000_000_000)
        }
    }

    static func accepts(_ code: Int, data: Data, at address: URL) -> Bool {
        guard (200..<300).contains(code) else { return false }
        if address != alternate { return true }
        return code == 200 && data.count <= 1_024 &&
            (String(data: data, encoding: .utf8)?.lowercased().contains("<body>success</body>") ?? false)
    }

    static func measure(using probe: Probe) async throws -> CampusStatus {
        async let first = probe(baidu)
        async let second = probe(tencent)
        var samples = await [first, second]
        try Task.checkCancellation()
        if let missing = samples.firstIndex(where: { $0 == nil }) {
            samples[missing] = await probe(alternate)
        }
        try Task.checkCancellation()
        return .online(samples)
    }
}

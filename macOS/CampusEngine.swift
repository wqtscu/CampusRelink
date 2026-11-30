import Foundation

enum Quality: String { case offline, weak, good }

struct CampusStatus: Equatable {
    var quality: Quality = .offline
    var title = "未连接"
    var detail = ""
    var latency: Int?

    static let checkingInternet = Self(title: "正在检测外网", detail: "校园网已登录")
    static let internetUnavailable = Self(title: "外网暂不可达", detail: "校园网已登录，正在复测")

    static func online(_ sample: [Int?]) -> Self {
        let available = sample.compactMap { $0 }
        guard !available.isEmpty else { return .internetUnavailable }
        let good = available.count == 2 && available.allSatisfy { $0 <= 250 }
        return Self(quality: good ? .good : .weak,
                    title: good ? "连接良好" : "质量较差",
                    latency: available.reduce(0, +) / available.count)
    }
}

enum CampusConnection: Equatable {
    case online
    case offline(String, retryIn: TimeInterval? = nil)
}

enum CampusPolling {
    static let qualityInterval: TimeInterval = 60
    static func qualityRetryInterval(attempt: Int) -> TimeInterval {
        min(30, pow(2, Double(min(max(attempt, 1), 5))))
    }
    static func onlineInterval(kind: String) -> TimeInterval { kind == "campus" ? 2 : 12 }
    static func failureInterval(count: Int) -> TimeInterval { pow(2, Double(min(max(count - 1, 0), 3))) }
}

struct CampusEngine {
    let request: PortalRequest
    let store: NetworkStore

    static func portalURL(_ address: String) -> URL? {
        let address = address.trimmingCharacters(in: .whitespacesAndNewlines)
        return URL(string: address.contains("://") ? address : "http://" + address)
    }

    func identify(address: String) async throws -> (URL, PortalRecipe) {
        let address = address.trimmingCharacters(in: .whitespacesAndNewlines)
        var candidates: [URL] = []
        if !address.isEmpty {
            guard let url = Self.portalURL(address),
                  PortalRules.allowed(url) else { throw GuardError(message: "请检查登录地址") }
            candidates = [url]
        } else {
            candidates.append(CampusPortal.gateway)
            if let response = try? await request(CampusPortal.captiveProbe, nil, "GET"),
               let redirect = response.location, let target = URL(string: redirect), PortalRules.allowed(target),
               target != candidates.first { candidates.insert(target, at: 0) }
        }
        var issue = "未找到认证页，请填写登录地址"
        for candidate in candidates {
            var target = candidate
            do {
                for _ in 0..<3 {
                    try Task.checkCancellation()
                    let response = try await request(target, nil, "GET")
                    if (300..<400).contains(response.code), let location = response.location,
                       let next = URL(string: location, relativeTo: target)?.absoluteURL, PortalRules.allowed(next) {
                        target = next
                        continue
                    }
                    guard response.code == 200 else { break }
                    do { return (target, try PortalRules.parse(response.text, at: target).0) }
                    catch {
                        if PortalRules.sameOrigin(target, CampusPortal.gateway), try await campusState() == .online {
                            return (target, PortalRules.campus)
                        }
                        throw error
                    }
                }
            } catch let error as GuardError { issue = error.message }
            catch is CancellationError { throw CancellationError() }
            catch {}
        }
        throw GuardError(message: issue)
    }

    func check(_ profile: SavedNetwork, verifySession: Bool = false,
               loginRequired: @Sendable () async -> Void = {}) async throws -> CampusConnection {
        let isCampus = profile.recipe.kind == "campus"
        var needsRelogin = false
        if isCampus {
            guard PortalRules.sameOrigin(profile.portal, CampusPortal.gateway) else {
                throw GuardError(message: "登录地址已变更，请重新添加")
            }
            switch try await campusState() {
            case .online:
                guard verifySession, try await campusSessionBlocked(profile) else { return try await confirmedOnline(profile) }
                needsRelogin = true
            case .unknown:
                return .offline("认证服务器暂未回应")
            case .login:
                await loginRequired()
                try Task.checkCancellation()
            }
        }

        let (address, reply) = try await loginPage(profile.portal)
        guard reply.code == 200 else { return .offline("认证页暂不可用") }
        if !isCampus && portalState(reply.text) == .online { return try await confirmedOnline(profile) }
        guard let (recipe, hidden) = try? PortalRules.parse(reply.text, at: address) else {
            if !isCampus, try await portalNetworkReachable() { return try await confirmedOnline(profile) }
            return .offline("认证页无法识别")
        }
        if !isCampus, try await internetAlreadyAvailable() { return try await confirmedOnline(profile) }
        guard recipe.fingerprint == profile.recipe.fingerprint, recipe.charset == profile.recipe.charset else {
            return .offline("认证页已更新，请编辑登录信息", retryIn: 20)
        }

        // Reload only when the portal requires credentials. An earlier check may
        // have been cancelled by a path change after writing the retry deadline.
        guard var saved = try await store.profile(id: profile.id), saved.enabled,
              saved.name == profile.name, saved.portal == profile.portal, saved.recipe == profile.recipe else {
            return .offline("校园网资料已变更")
        }
        if saved.rejection { return .offline("请更新登录信息", retryIn: 20) }
        let remaining = saved.retryAfter.timeIntervalSinceNow
        if remaining > 0 { return .offline("等待重试", retryIn: min(2, max(0.25, remaining))) }

        let credentials = try await store.credentials(for: profile.id)
        var fields = hidden
        for field in recipe.fields {
            guard let value = credentials[field.id], !value.isEmpty,
                  field.options.isEmpty || field.options[value] != nil else {
                return .offline("请填写登录信息", retryIn: 20)
            }
            fields[field.id] = value
        }
        if needsRelogin {
            let current = try await campusState()
            guard current != .unknown else { return .offline("认证状态正在变化", retryIn: 1) }
            await loginRequired()
            if current == .online {
                guard (saved.reloginAfter ?? .distantPast) <= Date() else {
                    return .offline("等待校园网恢复", retryIn: 2)
                }
                try Task.checkCancellation()
                saved.reloginAfter = Date().addingTimeInterval(15 * 60)
                try await store.save(saved)
                let reply = try await request(CampusPortal.logoutURL, nil, "GET")
                guard reply.code == 200, CampusPortal.state(reply.text) == .online,
                      try await campusState() == .login else { return .offline("等待校园网确认注销", retryIn: 1) }
            }
        }
        try Task.checkCancellation()
        saved.retryAfter = Date().addingTimeInterval(6)
        try await store.save(saved)
        let submission: PortalReply
        if isCampus {
            guard let account = fields["DDDDD"], let password = fields["upass"] else {
                return .offline("请填写登录信息", retryIn: 20)
            }
            submission = try await request(CampusPortal.loginURL(account: account, password: password), nil, "GET")
        } else {
            submission = try await request(recipe.action, formBody(fields, charset: recipe.charset), "POST")
        }
        try Task.checkCancellation()
        if submission.code == 200 && (isCampus ? CampusPortal.isCredentialRejection(submission.text) : portalRejected(submission.text)) {
            saved.rejection = true
            try await store.save(saved)
            return .offline("账号或密码需更新", retryIn: 20)
        }
        if isCampus && CampusPortal.reasonCode(submission.text) == 6 {
            saved.retryAfter = Date().addingTimeInterval(30)
            try await store.save(saved)
            return .offline("认证服务器繁忙，稍后重试", retryIn: 2)
        }
        for wait in [0, 200, 400, 800] {
            if wait > 0 { try await Task.sleep(for: .milliseconds(wait)) }
            let verified: Bool
            if isCampus { verified = try await campusState() == .online }
            else { verified = try await internetAlreadyAvailable() }
            if verified {
                saved.retryAfter = .distantPast
                try await store.save(saved)
                return .online
            }
        }
        return .offline("等待校园网确认", retryIn: 1)
    }

    private func confirmedOnline(_ profile: SavedNetwork) async throws -> CampusConnection {
        if profile.retryAfter > .distantPast, var updated = try await store.profile(id: profile.id) {
            updated.retryAfter = .distantPast
            try await store.save(updated)
        }
        return .online
    }

    private func campusSessionBlocked(_ profile: SavedNetwork) async throws -> Bool {
        guard let saved = try await store.profile(id: profile.id), saved.enabled, !saved.rejection,
              saved.retryAfter <= Date(), (saved.reloginAfter ?? .distantPast) <= Date() else { return false }
        for address in CampusPortal.captiveProbes {
            let probe = try? await request(address, nil, "GET")
            try Task.checkCancellation()
            guard let probe, CampusPortal.requiresLogin(probe, from: address) else { return false }
        }
        return true
    }

    private func loginPage(_ portal: URL) async throws -> (URL, PortalReply) {
        guard PortalRules.allowed(portal) else { throw GuardError(message: "请更新登录地址") }
        var address = portal
        for attempt in 0..<3 {
            let reply = try await request(address, nil, "GET")
            guard attempt < 2, (300..<400).contains(reply.code), let location = reply.location,
                  let next = URL(string: location, relativeTo: address)?.absoluteURL,
                  PortalRules.allowed(next), PortalRules.sameOrigin(next, portal) else {
                return (address, reply)
            }
            address = next
        }
        throw GuardError(message: "认证页暂不可用")
    }

    private func campusState() async throws -> CampusPortal.State {
        let reply = try await request(CampusPortal.statusURL, nil, "GET")
        return reply.code == 200 ? CampusPortal.state(reply.text) : .unknown
    }

    private func internetAlreadyAvailable() async throws -> Bool {
        let reply = try? await request(URL(string: "https://captive.apple.com/hotspot-detect.html")!, nil, "GET")
        try Task.checkCancellation()
        return reply?.code == 200 && (reply?.text.lowercased().contains("<body>success</body>") ?? false)
    }

    private func portalNetworkReachable() async throws -> Bool {
        // Generic portal behavior stays scoped to its existing authentication transport.
        async let a = portalProbe(InternetHealth.baidu)
        async let b = portalProbe(InternetHealth.tencent)
        let result = await [a, b]
        try Task.checkCancellation()
        return result.contains(true)
    }

    private func portalProbe(_ address: URL) async -> Bool {
        guard let reply = try? await request(address, nil, "HEAD") else { return false }
        return (200..<400).contains(reply.code)
    }
}

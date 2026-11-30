import Foundation

struct TestSecrets: SecretStorage {
    func read(_ id: UUID) throws -> [String: String] { ["DDDDD": "test+&", "upass": "sample# only"] }
    func save(_ values: [String: String], id: UUID) throws {}
    func remove(_ id: UUID) throws {}
}

private final class EditorSecrets: SecretStorage, @unchecked Sendable {
    private let lock = NSLock()
    private var entries: [UUID: [String: String]] = [:]
    func read(_ id: UUID) -> [String: String] { lock.withLock { entries[id] ?? [:] } }
    func save(_ values: [String: String], id: UUID) { lock.withLock { entries[id] = values } }
    func remove(_ id: UUID) { lock.withLock { entries[id] = nil } }
}

actor FixtureGateway {
    enum Scenario { case online, missing, login, rejection, delayedConfirmation, serverBusy, changedPortal, browserLogout }
    let scenario: Scenario
    var submissions = 0
    var logouts = 0
    var online = false
    var qualityProbeRunning = false
    var logoutTime: ContinuousClock.Instant?
    var recovery: Duration?
    private var loginChecks = 0
    private var portalReachable = true
    private var captiveRedirects: [URL] = []

    init(_ scenario: Scenario) {
        self.scenario = scenario
        online = scenario == .online || scenario == .browserLogout
    }

    func browserLogout() {
        online = false
        logoutTime = .now
    }

    func setPortalReachable(_ value: Bool) { portalReachable = value }
    func leaveStaleSession(probes: [URL] = CampusPortal.captiveProbes) { captiveRedirects = probes }

    func wakeSample() -> CampusStatus {
        logouts == 0 ? .online([700, 700]) : .online([115, 140])
    }

    func send(_ url: URL, _ body: Data?, _ method: String) async throws -> PortalReply {
        guard portalReachable else { throw URLError(.timedOut) }
        func reply(_ text: String) -> PortalReply { PortalReply(code: 200, text: text, location: nil) }
        if CampusPortal.captiveProbes.contains(url) {
            precondition(method == "GET" && body == nil)
            return captiveRedirects.contains(url) ? PortalReply(code: 302, text: "", location: CampusPortal.gateway.absoluteString)
                : reply("<BODY>Success</BODY>")
        }
        if method == "HEAD" {
            if scenario == .browserLogout {
                qualityProbeRunning = true
                try await Task.sleep(for: .seconds(6))
            }
            return reply("")
        }
        if url.path == "/drcom/chkstatus" {
            if scenario == .missing { return reply("cg({\"result\":true})") }
            if scenario == .delayedConfirmation && submissions > 0 {
                loginChecks += 1
                online = loginChecks >= 3
            }
            if online, let logoutTime, recovery == nil { recovery = logoutTime.duration(to: .now) }
            return reply(online ? "cg({\"result\":1})" : "cg({\"result\":0})")
        }
        if url.path == "/drcom/login" {
            submissions += 1
            precondition(url.host == "172.16.0.92")
            precondition(url.absoluteString.contains("?callback=cg&DDDDD=test%2B%26&upass=sample%23+only&"))
            if scenario == .rejection { return reply("cg({\"result\":0,\"msg\":1})") }
            if scenario == .serverBusy { return reply("cg({\"result\":0,\"msg\":6})") }
            online = scenario != .delayedConfirmation
            captiveRedirects = []
            return reply("cg({\"result\":1})")
        }
        if url == CampusPortal.logoutURL {
            precondition(method == "GET" && body == nil)
            logouts += 1
            online = false
            return reply("cg({\"result\":1})")
        }
        if scenario == .online { return reply("<html>Already online</html>") }
        if scenario == .changedPortal { return reply("<h1>Different portal</h1>") }
        return reply("<script src='a41.js'></script><input name='DDDDD'><input name='upass'>")
    }
}

actor WakeInternetFixture {
    private var failNextCheck = false

    func simulateWakeGap() { failNextCheck = true }

    func sample() -> CampusStatus {
        if failNextCheck {
            failNextCheck = false
            return .online([nil, nil])
        }
        return .online([115, 140])
    }
}

@main enum CampusChecks {
    @MainActor private static func checkEditor(in root: URL) async throws {
        let store = NetworkStore(root: root.appendingPathComponent(UUID().uuidString), secrets: EditorSecrets())
        let other = SavedNetwork(name: "other-fixture", portal: CampusPortal.gateway, recipe: PortalRules.campus,
                                 values: ["DDDDD": "other", "upass": "other-example"])
        try await store.save(other, creating: true)
        let original = WiFiSnapshot(name: "new-fixture", interface: "en0", connected: true)
        var wifi = original
        let gateway = FixtureGateway(.online)
        let model = CampusModel(store: store, readWiFi: { wifi }, makeRequest: { _, _ in
            { try await gateway.send($0, $1, $2) }
        })
        defer { model.stop() }
        model.setEditing(true)
        await model.loadProfiles()
        let (url, recipe) = try await model.identify("", on: original)
        var draft = SavedNetwork(name: "new-fixture", portal: url, recipe: recipe,
                                 values: ["DDDDD": "new", "upass": "first-example"])
        wifi = WiFiSnapshot()
        do {
            try await model.save(draft, addingOn: original)
            fatalError("A different Wi-Fi must not receive the draft")
        } catch is GuardError {}
        precondition(model.profiles.count == 1)
        wifi = original
        try await model.save(draft, addingOn: original)
        let initial = try await model.credentials(for: draft)
        precondition(initial == draft.values && model.profiles.count == 2)
        wifi = WiFiSnapshot()
        draft.values["upass"] = "revised-example"
        try await model.save(draft, addingOn: nil)
        let revised = try await model.credentials(for: draft)
        let unchanged = try await model.credentials(for: other)
        precondition(revised == draft.values && unchanged == other.values && model.profiles.count == 2)
        print("Editor fixture passed discovery, adding, editing offline, account isolation and Wi-Fi change checks.")
    }

    @MainActor static func main() async throws {
        let root = URL(fileURLWithPath: CommandLine.arguments[1])
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try await checkEditor(in: root)
        let profile = SavedNetwork(name: "campus-fixture", portal: CampusPortal.gateway,
                                   recipe: PortalRules.campus, values: [:])
        for scenario in [FixtureGateway.Scenario.online, .missing, .login, .rejection,
                         .delayedConfirmation, .serverBusy, .changedPortal] {
            let store = NetworkStore(root: root.appendingPathComponent(UUID().uuidString), secrets: TestSecrets())
            let fixture = FixtureGateway(scenario)
            let engine = CampusEngine(request: { try await fixture.send($0, $1, $2) }, store: store)
            try await store.save(profile, creating: true)
            if scenario == .online {
                let identified = try await engine.identify(address: portalBase)
                precondition(identified.1 == PortalRules.campus)
                let result = try await engine.check(profile, verifySession: true)
                let logouts = await fixture.logouts
                precondition(result == .online && logouts == 0)
            }
            let result = try await engine.check(profile)
            let sends = await fixture.submissions
            let saved = try await store.all()[0]
            switch scenario {
            case .online, .login, .delayedConfirmation:
                precondition(result == .online && sends == (scenario == .online ? 0 : 1))
                precondition(saved.retryAfter == .distantPast && !saved.rejection)
            case .missing, .changedPortal:
                guard case .offline = result else { fatalError("Malformed status or changed portal was accepted") }
                precondition(sends == 0)
            case .rejection, .serverBusy:
                guard case .offline = result else { fatalError("Server failure was accepted") }
                precondition(sends == 1 && saved.rejection == (scenario == .rejection))
                precondition(saved.retryAfter > Date())
                // A stale profile cannot circumvent a persisted lockout.
                _ = try await engine.check(profile)
                let total = await fixture.submissions
                precondition(total == 1)
            case .browserLogout:
                fatalError("Browser logout is exercised in the live polling loop")
            }
        }
        precondition(CampusStatus.online([nil, nil]) == .internetUnavailable)
        precondition(CampusStatus.internetUnavailable.quality == .offline)
        precondition(CampusStatus.checkingInternet.quality == .offline)
        precondition(!InternetHealth.accepts(302, data: Data(), at: InternetHealth.baidu))
        precondition(!InternetHealth.accepts(200, data: Data("<html>Login required</html>".utf8), at: InternetHealth.alternate))
        precondition(InternetHealth.accepts(200, data: Data("<BODY>Success</BODY>".utf8), at: InternetHealth.alternate))
        precondition((1...5).map { CampusPolling.qualityRetryInterval(attempt: $0) } == [2, 4, 8, 16, 30])
        let fallback = try await InternetHealth.measure { address in
            if address == InternetHealth.baidu { return nil }
            return address == InternetHealth.tencent ? 136 : 142
        }
        precondition(fallback.quality == .good && fallback.latency == 139)
        precondition(CampusStatus.online([100, nil]).quality == .weak)
        precondition(CampusStatus.online([250, 251]).quality == .weak)
        precondition(CampusStatus.online([250, 250]).quality == .good)
        precondition(!WiFiSnapshot(name: "A", interface: "en0", connected: true)
            .matches(WiFiSnapshot(name: "B", interface: "en0", connected: true)))
        precondition(PortalRoute.usesWiFiScope(CampusPortal.statusURL, portal: profile.portal))
        precondition(CampusPortal.captiveProbes.allSatisfy { PortalRoute.usesWiFiScope($0, portal: nil) })
        precondition(!CampusPortal.requiresLogin(PortalReply(code: 302, text: "", location: "http://172.16.0.93/"),
                                                from: CampusPortal.captiveProbe))
        precondition(!CampusPortal.requiresLogin(PortalReply(code: 200, text: "<BODY>Success</BODY>", location: nil),
                                                from: CampusPortal.captiveProbe))
        let customPortal = URL(string: "https://portal.example.test/")!
        precondition(PortalRoute.usesWiFiScope(customPortal.appendingPathComponent("login"), portal: customPortal))
        precondition(!PortalRoute.usesWiFiScope(URL(string: "https://www.qq.com/")!, portal: customPortal))
        precondition(!PortalRoute.usesWiFiScope(URL(string: "http://example.org/")!, portal: nil))
        print("Portal identity, online check, delayed confirmation, lockout, routing policy and quality fixtures passed")

        do {
            let store = NetworkStore(root: root.appendingPathComponent(UUID().uuidString), secrets: TestSecrets())
            try await store.save(profile, creating: true)
            let fixture = FixtureGateway(.browserLogout)
            let snapshot = WiFiSnapshot(name: profile.name, interface: "en0", connected: true)
            let model = CampusModel(store: store, readWiFi: { snapshot }, makeRequest: { _, _ in
                { try await fixture.send($0, $1, $2) }
            }, measureInternet: {
                try await InternetHealth.measure { address in
                    guard (try? await fixture.send(address, nil, "HEAD")) != nil else { return nil }
                    return 100
                }
            })
            defer { model.stop() }
            var showedReconnect = false
            model.statusChanged = { [weak model] in
                if model?.status.title == "正在重连" { showedReconnect = true }
            }
            await model.loadProfiles()

            guard try await waitUntil({ await fixture.qualityProbeRunning }) else { fatalError("Quality probe did not start") }
            await fixture.browserLogout()
            guard try await waitUntil({ await fixture.recovery != nil }), let duration = await fixture.recovery else {
                fatalError("Polling did not reconnect during the slow quality sample")
            }
            let submissions = await fixture.submissions
            precondition(submissions == 1 && showedReconnect)
            print("Browser logout fixture reauthenticated in \(duration) during a six-second quality probe.")

        }

        let store = NetworkStore(root: root.appendingPathComponent(UUID().uuidString), secrets: TestSecrets())
        try await store.save(profile, creating: true)
        let gateway = FixtureGateway(.browserLogout)
        let internet = WakeInternetFixture()
        let snapshot = WiFiSnapshot(name: profile.name, interface: "en0", connected: true)
        let model = CampusModel(store: store, readWiFi: { snapshot }, makeRequest: { _, _ in
            { try await gateway.send($0, $1, $2) }
        }, measureInternet: { await internet.sample() })
        defer { model.stop() }
        await model.loadProfiles()
        guard try await waitUntil({ model.status.title == "连接良好" }) else { fatalError("Initial Internet check did not pass") }
        await internet.simulateWakeGap()
        model.restart()
        guard try await waitUntil({ model.status == .internetUnavailable }) else { fatalError("Initial wake failure was not shown") }
        let wakeFailure = ContinuousClock.now
        guard try await waitUntil({ model.status.title == "连接良好" }) else { fatalError("Wake recovery waited too long") }
        let wakeRecovery = wakeFailure.duration(to: .now)
        let authSubmissions = await gateway.submissions
        precondition(authSubmissions == 0)
        print("Wake fixture recovered in \(wakeRecovery) after the first public probe failed, with no credential submissions.")

        await gateway.setPortalReachable(false)
        await gateway.browserLogout()
        model.restart()
        guard try await waitUntil({ model.status.detail == "暂时无法检查校园网" }) else {
            fatalError("Unavailable portal left a reachable status visible")
        }
        let blockedSubmissions = await gateway.submissions
        precondition(blockedSubmissions == 0 && model.status.quality == .offline)
        await gateway.setPortalReachable(true)
        let reopenTime = ContinuousClock.now
        model.checkWhenOpened()
        guard try await waitUntil({ model.status.quality == .good }) else { fatalError("Reopening did not recover") }
        let reopenRecovery = reopenTime.duration(to: .now)
        let reopenedSubmissions = await gateway.submissions
        precondition(reopenRecovery < .seconds(1) && reopenedSubmissions == 1)
        print("Reopening retried after gateway recovery in \(reopenRecovery), with one verified login.")

        let recoveryStore = NetworkStore(root: root.appendingPathComponent(UUID().uuidString), secrets: TestSecrets())
        try await recoveryStore.save(profile, creating: true)
        let stale = FixtureGateway(.browserLogout)
        let recovery = CampusEngine(request: { try await stale.send($0, $1, $2) }, store: recoveryStore)
        await stale.leaveStaleSession(probes: [CampusPortal.captiveProbe])
        let singleRedirect = try await recovery.check(profile, verifySession: true)
        let singleRedirectLogouts = await stale.logouts
        precondition(singleRedirect == .online && singleRedirectLogouts == 0)
        await stale.leaveStaleSession(probes: [])
        do {
            let recoveryModel = CampusModel(store: recoveryStore, readWiFi: { snapshot }, makeRequest: { _, _ in
                { try await stale.send($0, $1, $2) }
            }, measureInternet: { await stale.wakeSample() })
            defer { recoveryModel.stop() }
            await recoveryModel.loadProfiles()
            guard try await waitUntil({ recoveryModel.status == .online([700, 700]) }) else { fatalError("A valid 700 ms response was misclassified") }
            let slowLogouts = await stale.logouts
            precondition(slowLogouts == 0)
            await stale.leaveStaleSession()
            recoveryModel.restart()
            guard try await waitUntil({ recoveryModel.status.quality == .good }) else { fatalError("Confirmed stale session did not recover") }
            let logouts = await stale.logouts
            let submissions = await stale.submissions
            precondition(logouts == 1 && submissions == 1)
        }
        await stale.leaveStaleSession()
        _ = try await recovery.check(profile, verifySession: true)
        let repeatedLogouts = await stale.logouts
        precondition(repeatedLogouts == 1)
        print("Valid 700 ms responses stayed connected. Two matching captive redirects triggered one verified relogin; cooldown prevented repetition.")

        if let origin = CommandLine.arguments.dropFirst(2).first {
            try transportChecks(origin: URL(string: origin)!)
        }
    }

    private static func waitUntil(_ condition: () async -> Bool) async throws -> Bool {
        let deadline = ContinuousClock.now.advanced(by: .seconds(4))
        while ContinuousClock.now < deadline {
            if await condition() { return true }
            try await Task.sleep(for: .milliseconds(20))
        }
        return false
    }

    private static func transportChecks(origin: URL) throws {
        let request = HTTPRequest()
        let status = try request.run(origin.appendingPathComponent("status"), body: nil,
                                     method: "GET", interface: "lo0", scopeRoute: true)
        precondition(status.code == 200 && status.text == "fixture-online")
        let redirect = try request.run(origin.appendingPathComponent("redirect"), body: nil,
                                       method: "GET", interface: "lo0", scopeRoute: true)
        precondition(redirect.code == 302 && redirect.location == origin.appendingPathComponent("status").absoluteString)
        let body = Data("a=b%26c".utf8)
        let post = try request.run(origin.appendingPathComponent("login"), body: body,
                                   method: "POST", interface: "lo0", scopeRoute: true)
        precondition(post.code == 200 && post.text == "fixture-login")
        do {
            _ = try request.run(origin, body: nil, method: "GET", interface: "no-such-if", scopeRoute: true)
            fatalError("Unexpected unscoped fallback")
        } catch is GuardError {}
        do {
            request.cancel()
            _ = try request.run(origin, body: nil, method: "GET", interface: "lo0", scopeRoute: true)
            fatalError("Cancelled request continued")
        } catch is CancellationError {}
        print("Native HTTP loopback GET, redirect isolation, POST, invalid scope and cancellation passed")
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;

namespace LightLink {
    // The engine is also built into the Windows executable with the real bound transport.
    sealed class Reply { public int Code; public string Text, Location; }
    sealed class BoundHttp {
        public Task<Reply> Send(Uri url, CancellationToken token, byte[] body, string method, int timeout, string charset) {
            throw new NotSupportedException();
        }
    }

    static class WindowsChecks {
        static async Task Main() {
            foreach (string scenario in new[] { "online", "unknown", "login", "rejected" }) {
                int submits = 0;
                var engine = new CampusEngine((url, token, body, method, timeout, charset) => {
                    if (method == "HEAD") return Reply("");
                    if (url.AbsolutePath == "/drcom/chkstatus") {
                        if (scenario == "unknown") return Reply("cg({\"result\":true})");
                        bool online = scenario == "online" || (scenario == "login" && submits > 0);
                        return Reply(online
                            ? "cg({\"result\":1,\"extra\":1,\"extra\":2})"
                            : "cg({\"result\":0,\"extra\":1,\"extra\":2})");
                    }
                    if (url.AbsolutePath == "/drcom/login") {
                        submits++;
                        Require(url.Host == "172.16.0.92" && url.Query.Contains("?callback=cg&DDDDD=test%2B%26&upass=sample%23+only&"));
                        return Reply(scenario == "rejected" ? "cg({\"result\":0,\"msg\":1})" : "cg({\"result\":1})");
                    }
                    return Reply(scenario == "online" ? "<html>Already online</html>" : "<script src='a41.js'></script><input name='DDDDD'><input name='upass'>");
                });
                var profile = new SavedNetwork { Portal = Portal.Campus, Recipe = Portal.CampusPage().Recipe };
                profile.Values["DDDDD"] = "test+&";
                profile.Values["upass"] = "sample# only";
                if (scenario == "online") {
                    var found = await engine.Identify(Portal.Campus, CancellationToken.None);
                    Require(found.Recipe.Fingerprint == profile.Recipe.Fingerprint);
                }
                var result = await engine.Check(profile, null, true, () => {}, CancellationToken.None);
                if (scenario == "online" || scenario == "login") {
                    Require(result.Quality == Quality.Good && submits == (scenario == "online" ? 0 : 1));
                } else if (scenario == "rejected") {
                    Require(result.Quality == Quality.Offline && submits == 1 && profile.Rejected);
                    await engine.Check(profile, null, true, () => {}, CancellationToken.None);
                    Require(submits == 1);
                } else {
                    Require(result.Quality == Quality.Offline && submits == 0);
                }
            }
            Require(CampusStatus.Online(null, null).Quality == Quality.Weak);
            Require(CampusStatus.Online(100, null).Quality == Quality.Weak);
            Require(CampusStatus.Online(250, 251).Quality == Quality.Weak);
            Require(CampusStatus.Online(250, 250).Quality == Quality.Good);
            Require(!Portal.Allowed(new Uri("http://example.org/")));
            Require(Portal.CampusState("cg({\"result\":1,\"result\":0})") == PortalState.Unknown);
            Require(Portal.CampusState("cg({\"nested\":{\"result\":0},\"result\":1})") == PortalState.Online);
            Require(Portal.CampusState("cg({\"result\":0,\"extra\":[})") == PortalState.Unknown);
            Require(Portal.CampusState("{\"result\":0}{}") == PortalState.Unknown);
            Require(Portal.Rejected("cg({\"result\":0,\"msg\":1,\"extra\":0,\"extra\":1})"));
            Require(!Portal.Rejected("cg({\"result\":0,\"msg\":0,\"msg\":1})"));
            Require(!Portal.Rejected("cg({\"result\":0,\"msg\":1,\"msga\":\"policy\"})"));
            await CheckStandardPortal();
            Console.WriteLine("Windows engine: Dr.COM status, standard portal timeouts, cancellation, rejection lockout and quality fixtures passed");
        }

        static async Task CheckStandardPortal() {
            var address = new Uri("https://portal.example.test/login");
            const string form = "<form method='post' action='/submit'><input name='user'><input name='password' type='password'></form>";
            foreach (string scenario in new[] { "preflight timeout", "confirmation timeout", "portal confirms", "cancelled" }) {
                int submissions = 0, probes = 0;
                using (var caller = new CancellationTokenSource()) {
                    var engine = new CampusEngine((url, token, body, method, timeout, charset) => {
                        if (method == "HEAD") return Reply("");
                        if (url == address) return Reply(form);
                        if (method == "POST") {
                            submissions++;
                            Require(Portal.SameOrigin(url, address) && url.AbsolutePath == "/submit");
                            return Reply(scenario == "portal confirms" ? "{\"result\":1}" : "");
                        }
                        probes++;
                        if (scenario == "cancelled") {
                            caller.Cancel();
                            token.ThrowIfCancellationRequested();
                        }
                        if ((scenario == "preflight timeout" && probes == 1) ||
                            (scenario == "confirmation timeout" && probes == 2) ||
                            scenario == "portal confirms") return Task.FromException<Reply>(new TimeoutException());
                        return Reply(submissions == 0 ? "" : "<body>Success</body>");
                    });
                    var profile = new SavedNetwork { Portal = address.AbsoluteUri, Recipe = Portal.Parse(form, address).Recipe };
                    profile.Values["user"] = "test";
                    profile.Values["password"] = "sample";
                    try {
                        var result = await engine.Check(profile, null, true, () => {}, caller.Token);
                        Require(scenario != "cancelled" && result.Quality == Quality.Good && submissions == 1);
                        Require(profile.RetryAfterUtc == 0);
                        if (scenario == "confirmation timeout") Require(probes == 3);
                        if (scenario == "portal confirms") Require(probes == 1);
                    } catch (OperationCanceledException) {
                        Require(scenario == "cancelled" && submissions == 0 && caller.IsCancellationRequested);
                    }
                }
            }
        }

        static Task<Reply> Reply(string text) { return Task.FromResult(new Reply { Code = 200, Text = text, Location = null }); }
        static void Require(bool result) { if (!result) throw new InvalidOperationException("Fixture failed"); }
    }
}

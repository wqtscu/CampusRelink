using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LightLink {
    enum Quality { Offline, Weak, Good }

    sealed class CampusStatus {
        public Quality Quality { get; private set; }
        public string Title { get; private set; }
        public string Detail { get; private set; }
        public int? Latency { get; private set; }

        public CampusStatus(string detail = "", string title = "未连接") {
            Quality = Quality.Offline;
            Title = title;
            Detail = detail;
        }

        public static CampusStatus Online(params int?[] samples) {
            var valid = samples.Where(x => x.HasValue).Select(x => x.Value).ToArray();
            bool good = valid.Length == 2 && valid.All(x => x <= 250);
            return new CampusStatus(valid.Length == 0 ? "校园网已登录，外网暂不可达" : "", good ? "连接良好" : "质量较差") {
                Quality = good ? Quality.Good : Quality.Weak,
                Latency = valid.Length == 0 ? (int?)null : (int)valid.Average()
            };
        }
    }

    sealed class CampusEngine {
        static readonly Uri StatusUrl = new Uri(Portal.Campus + "drcom/chkstatus?callback=cg");
        static readonly Uri Probe = new Uri("https://captive.apple.com/hotspot-detect.html");
        readonly Func<Uri, CancellationToken, byte[], string, int, string, Task<Reply>> send;

        public CampusEngine(BoundHttp transport) : this(transport.Send) {}
        internal CampusEngine(Func<Uri, CancellationToken, byte[], string, int, string, Task<Reply>> transport) { send = transport; }

        Task<Reply> Get(Uri target, CancellationToken token, int timeout = 4000) {
            return send(target, token, null, "GET", timeout, "UTF-8");
        }

        public async Task<ParsedPage> Identify(string address, CancellationToken token) {
            var candidates = new List<Uri>();
            if (!string.IsNullOrWhiteSpace(address)) {
                Uri candidate;
                address = address.Trim();
                if (!Uri.TryCreate(address.Contains("://") ? address : "http://" + address, UriKind.Absolute, out candidate)
                    || !Portal.Allowed(candidate)) throw new SafeError("请检查登录地址");
                candidates.Add(candidate);
            } else {
                try {
                    var reply = await Get(new Uri("http://captive.apple.com/hotspot-detect.html"), token, 2500);
                    Uri redirected;
                    if (Uri.TryCreate(reply.Location, UriKind.Absolute, out redirected) && Portal.Allowed(redirected)) candidates.Add(redirected);
                } catch when (!token.IsCancellationRequested) {}
                if (!candidates.Contains(new Uri(Portal.Campus))) candidates.Add(new Uri(Portal.Campus));
            }
            string issue = "未找到认证页，请填写登录地址";
            foreach (Uri candidate in candidates) {
                token.ThrowIfCancellationRequested();
                Uri target = candidate;
                try {
                    for (int attempt = 0; attempt < 3; attempt++) {
                        var reply = await Get(target, token);
                        Uri redirected;
                        if (reply.Code >= 300 && reply.Code < 400 && Uri.TryCreate(target, reply.Location, out redirected) && Portal.Allowed(redirected)) {
                            target = redirected;
                            continue;
                        }
                        if (reply.Code != 200) break;
                        ParsedPage parsed;
                        try { parsed = Portal.Parse(reply.Text, target); }
                        catch (SafeError) when (Portal.SameOrigin(target, new Uri(Portal.Campus))) {
                            if (await ReadCampusState(token) != PortalState.Online) throw;
                            parsed = Portal.CampusPage();
                        }
                        parsed.Address = target;
                        return parsed;
                    }
                } catch (SafeError e) { issue = e.Message; }
                catch (TimeoutException e) { issue = e.Message; }
                catch (OperationCanceledException) { throw; }
                catch {}
            }
            token.ThrowIfCancellationRequested();
            throw new SafeError(issue);
        }

        public async Task<CampusStatus> Check(SavedNetwork profile, CampusStatus previous, bool measure,
                                               Action persist, CancellationToken token) {
            bool campus = profile.Recipe.Kind == "campus";
            var portal = new Uri(profile.Portal);
            if (campus) {
                if (!Portal.SameOrigin(portal, new Uri(Portal.Campus))) return new CampusStatus("请更新登录地址");
                var state = await ReadCampusState(token);
                if (state == PortalState.Online) return await Online(previous, measure, token);
                if (state != PortalState.Login) return new CampusStatus("认证服务器暂未回应");
            }
            if (!Portal.Allowed(portal)) return new CampusStatus("请更新登录地址");
            var reply = await Get(portal, token);
            if (reply.Code != 200) return new CampusStatus("认证页暂不可用");
            if (!campus && Portal.State(reply.Text) == PortalState.Online) return await Online(previous, true, token);

            ParsedPage parsed;
            try { parsed = Portal.Parse(reply.Text, portal); }
            catch (SafeError) {
                if (!campus) {
                    var sample = await Measure(token);
                    if (sample.Latency.HasValue) return sample;
                }
                return new CampusStatus("认证页无法识别");
            }
            if (!campus && await InternetAvailable(token)) return await Online(previous, true, token);
            if (parsed.Recipe.Fingerprint != profile.Recipe.Fingerprint) return new CampusStatus("认证页已更新，请编辑登录信息");
            if (profile.Rejected) return new CampusStatus("请更新登录信息");
            if (profile.RetryAfterUtc > DateTime.UtcNow.Ticks) return new CampusStatus("等待重试");

            foreach (var field in parsed.Recipe.Fields) {
                string value;
                if (!profile.Values.TryGetValue(field.Id, out value) || string.IsNullOrEmpty(value)
                    || (field.Choices.Count > 0 && !field.Choices.ContainsKey(value))) return new CampusStatus("请填写登录信息");
                parsed.Hidden[field.Id] = value;
            }
            token.ThrowIfCancellationRequested();
            profile.RetryAfterUtc = DateTime.UtcNow.AddSeconds(30).Ticks;
            persist();
            Reply submission;
            if (campus) {
                submission = await Get(Portal.CampusLogin(parsed.Hidden["DDDDD"], parsed.Hidden["upass"]), token);
            } else {
                var body = Portal.Body(parsed.Hidden, parsed.Recipe.Charset);
                if (body.Length > 32768) return new CampusStatus("登录信息过长");
                submission = await send(new Uri(parsed.Recipe.Action), token, body, "POST", 4000, parsed.Recipe.Charset);
            }
            token.ThrowIfCancellationRequested();
            bool rejected = campus ? Portal.Rejected(submission.Text) : Portal.FormRejected(submission.Text);
            if (submission.Code == 200 && rejected) {
                profile.Rejected = true;
                persist();
                return new CampusStatus("账号或密码需更新");
            }
            bool verified = !campus && submission.Code == 200 && Portal.State(submission.Text) == PortalState.Online;
            foreach (int delay in new[] {250, 500, 900}) {
                if (verified) break;
                await Task.Delay(delay, token);
                verified = campus ? await ReadCampusState(token) == PortalState.Online : await InternetAvailable(token);
            }
            if (verified) {
                profile.RetryAfterUtc = 0;
                persist();
                return await Online(null, true, token);
            }
            return new CampusStatus("等待校园网确认");
        }

        async Task<PortalState> ReadCampusState(CancellationToken token) {
            var reply = await Get(StatusUrl, token, 2000);
            return reply.Code == 200 ? Portal.CampusState(reply.Text) : PortalState.Unknown;
        }

        async Task<bool> InternetAvailable(CancellationToken token) {
            try {
                var reply = await Get(Probe, token);
                token.ThrowIfCancellationRequested();
                return reply.Code == 200 && reply.Text.IndexOf("<body>success</body>", StringComparison.OrdinalIgnoreCase) >= 0;
            } catch (OperationCanceledException) { throw; }
            catch { return false; }
        }

        async Task<CampusStatus> Online(CampusStatus previous, bool measure, CancellationToken token) {
            if (!measure && previous != null && previous.Quality != Quality.Offline) return previous;
            return await Measure(token);
        }

        async Task<CampusStatus> Measure(CancellationToken token) {
            var results = await Task.WhenAll(Latency("https://www.baidu.com/", token), Latency("https://www.qq.com/", token));
            return CampusStatus.Online(results);
        }

        async Task<int?> Latency(string url, CancellationToken token) {
            var watch = Stopwatch.StartNew();
            try {
                var reply = await send(new Uri(url), token, null, "HEAD", 5000, "UTF-8");
                return reply.Code >= 200 && reply.Code < 400 ? (int?)watch.ElapsedMilliseconds : null;
            } catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { return null; }
        }
    }
}

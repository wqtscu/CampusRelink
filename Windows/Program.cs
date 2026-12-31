using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LightLink {
    static class Program {
        [STAThread]
        static void Main(string[] args) {
            if (args.Length == 1 && args[0] == "--exit-for-uninstall") {
                Uninstall.RequestExit();
                return;
            }
            using (var singleton = new Mutex(true, @"Local\LightLinkCampus-1", out bool first))
            using (var reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LightLinkCampus-show")) {
                if (!first) { reopen.Set(); return; }
                try {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Uninstall.ExitSignalName))
                    using (var app = new CampusApp(args.Contains("--background"), reopen, quit)) Application.Run(app);
                } finally { singleton.ReleaseMutex(); }
            }
        }
    }

    sealed class CampusApp : ApplicationContext {
        readonly CampusWindow window = new CampusWindow();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Drawing.Icon[] icons = { Theme.Icon("offline"), Theme.Icon("weak"), Theme.Icon("good") };
        readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
        readonly ToolStripItem trayStatus;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly RegisteredWaitHandle reopen, uninstallExit;
        readonly AppData data = Storage.Load();
        WiFiSnapshot wifi = new WiFiSnapshot();
        CampusStatus state = new CampusStatus("等待校园 Wi-Fi");
        DateTime nextMeasure;
        CancellationTokenSource work;
        Task transaction = Task.CompletedTask;
        string issue = Storage.Issue;
        bool suspended, editing, exiting;
        int failures;

        SavedNetwork Active { get { return wifi.Connected ? data.Networks.FirstOrDefault(x => x.Enabled && x.SsidKey == wifi.Key) : null; } }

        public CampusApp(bool background, EventWaitHandle signal, EventWaitHandle quit) {
            // Create the UI thread and handle even on a tray-only launch.
            if (window.Handle == IntPtr.Zero) throw new InvalidOperationException();
            window.Primary += Primary;
            window.UninstallRequested += UninstallFromHome;
            window.AutomaticChanged += SetEnabled;
            window.StartupChanged += SetStartup;
            window.FormClosed += (sender, args) => ExitThread();
            trayStatus = trayMenu.Items.Add("校园续连");
            trayStatus.Enabled = false;
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("打开校园续连", null, (sender, args) => ShowWindow());
            trayMenu.Items.Add("退出校园续连", null, (sender, args) => ExitThread());
            tray.ContextMenuStrip = trayMenu;
            tray.MouseClick += (sender, args) => { if (args.Button == MouseButtons.Left) ShowWindow(); };
            tray.Icon = icons[0];
            tray.Visible = true;
            timer.Tick += (sender, args) => { timer.Stop(); Check(); };
            NetworkChange.NetworkAddressChanged += NetworkChanged;
            NetworkChange.NetworkAvailabilityChanged += AvailabilityChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            reopen = ThreadPool.RegisterWaitForSingleObject(signal, (unused, timedOut) => OnUI(ShowWindow),
                                                           null, Timeout.Infinite, false);
            uninstallExit = ThreadPool.RegisterWaitForSingleObject(quit, (unused, timedOut) => OnUI(ExitThread),
                                                                 null, Timeout.Infinite, true);
            Restart();
            if (!background) ShowWindow();
        }

        void OnUI(Action action) {
            if (exiting || window.IsDisposed) return;
            try { window.BeginInvoke(action); }
            catch (InvalidOperationException) {}
        }

        void NetworkChanged(object sender, EventArgs args) { OnUI(RefreshNetwork); }
        void AvailabilityChanged(object sender, NetworkAvailabilityEventArgs args) { OnUI(RefreshNetwork); }

        void RefreshNetwork() {
            if (exiting) return;
            if (!wifi.Same(WiFi.Read())) { Restart(); return; }
            // A VPN adapter can change without the campus Wi-Fi changing.
            if (transaction.IsCompleted) {
                nextMeasure = DateTime.MinValue;
                Enqueue(300);
            }
        }

        void PowerChanged(object sender, PowerModeChangedEventArgs args) {
            if (args.Mode == PowerModes.StatusChange) return;
            OnUI(() => { suspended = args.Mode == PowerModes.Suspend; Restart(); });
        }

        void ShowWindow() {
            if (exiting) return;
            if (!window.Visible) window.Show();
            window.WindowState = FormWindowState.Normal;
            window.Activate();
            Render();
        }

        void Render() {
            var display = data.Enabled ? state : new CampusStatus(title: "已暂停");
            window.Render(display, wifi, Active != null, data.Enabled, StartupEnabled(), issue);
            tray.Icon = icons[(int)display.Quality];
            tray.Text = "校园续连 · " + display.Title;
            trayStatus.Text = tray.Text;
        }

        bool StartupEnabled() {
            try { return Storage.StartsAtLogin; }
            catch { return false; }
        }

        void SetEnabled(bool value) {
            bool previous = data.Enabled;
            data.Enabled = value;
            try { Storage.Save(data); issue = null; }
            catch { data.Enabled = previous; issue = Storage.Issue ?? "无法保存自动连接选项"; }
            Restart();
        }

        void SetStartup(bool value) {
            try { Storage.SetStartup(value); issue = null; }
            catch (SafeError e) { issue = e.Message; }
            catch { issue = "无法更改登录启动"; }
            Render();
        }

        CampusStatus Inactive() {
            if (suspended) return new CampusStatus("等待唤醒");
            if (!wifi.Connected) return new CampusStatus(string.IsNullOrEmpty(wifi.Issue) ? "等待校园 Wi-Fi" : wifi.Issue);
            return new CampusStatus(Active == null ? "当前 Wi-Fi 未添加" : "正在检查连接");
        }

        void Restart() {
            if (exiting) return;
            timer.Stop();
            work?.Cancel();
            wifi = WiFi.Read();
            state = Inactive();
            failures = 0;
            nextMeasure = DateTime.MinValue;
            Render();
            Enqueue(300);
        }

        void Enqueue(int milliseconds) {
            if (exiting || suspended || editing || !data.Enabled) return;
            timer.Stop();
            timer.Interval = milliseconds;
            timer.Start();
        }

        void Check() {
            if (exiting || suspended || editing || !data.Enabled) return;
            if (!transaction.IsCompleted) { Enqueue(300); return; }
            var snapshot = WiFi.Read();
            if (!snapshot.Same(wifi)) {
                wifi = snapshot;
                state = Inactive();
                nextMeasure = DateTime.MinValue;
                failures = 0;
                Render();
            }
            var profile = Active;
            if (profile == null) { Enqueue(15000); return; }
            transaction = CheckActive(snapshot, profile);
        }

        async Task CheckActive(WiFiSnapshot snapshot, SavedNetwork profile) {
            using (var cycle = new CancellationTokenSource()) {
                work = cycle;
                var engine = new CampusEngine(new BoundHttp(snapshot));
                bool measure = DateTime.UtcNow >= nextMeasure;
                CampusStatus result;
                try {
                    result = await engine.Check(profile, state, measure, () => Storage.Save(data), cycle.Token);
                } catch (OperationCanceledException) when (cycle.IsCancellationRequested) { return; }
                catch (SafeError e) { result = new CampusStatus(e.Message); }
                catch (TimeoutException e) { result = new CampusStatus(e.Message); }
                catch { result = new CampusStatus("暂时无法检查校园网"); }
                finally { work = null; }
                if (cycle.IsCancellationRequested || exiting || editing || suspended) return;
                if (!snapshot.Same(WiFi.Read())) { Restart(); return; }
                state = result;
                Render();
                if (result.Quality == Quality.Offline) {
                    nextMeasure = DateTime.MinValue;
                    failures = Math.Min(failures + 1, 4);
                    Enqueue(profile.Rejected ? 60000 : (int)(5000 * Math.Pow(2, failures - 1)));
                } else {
                    failures = 0;
                    if (measure) nextMeasure = DateTime.UtcNow.AddSeconds(60);
                    Enqueue(profile.Recipe.Kind == "campus" ? 8000 : 30000);
                }
            }
        }

        void UninstallFromHome() {
            try {
                if (!Uninstall.Confirm(window)) return;
                Uninstall.StartRegistered(Application.ExecutablePath);
            } catch (SafeError e) { issue = e.Message; Render(); return; }
            catch { issue = "无法启动卸载程序，请从 Windows 设置中卸载校园续连。"; Render(); return; }
            ExitThread();
        }

        void Primary() {
            wifi = WiFi.Read();
            var snapshot = wifi;
            Edit(snapshot, Active);
        }

        async void Edit(WiFiSnapshot snapshot, SavedNetwork existing) {
            if (editing || exiting) return;
            editing = true;
            timer.Stop();
            work?.Cancel();
            try {
                await transaction;
                if (exiting) return;
                using (var editor = new ProfileEditor(snapshot, existing, data.Networks)) {
                    if (editor.ShowDialog(window) != DialogResult.OK) return;
                    existing = editor.SelectedProfile;
                    var previous = data.Networks.ToList();
                    bool enabled = data.Enabled;
                    if (existing != null) data.Networks.Remove(existing);
                    if (!editor.RemoveRequested) {
                        data.Networks.Add(editor.Profile);
                        data.Enabled = true;
                    }
                    try { Storage.Save(data); issue = null; }
                    catch {
                        data.Networks = previous;
                        data.Enabled = enabled;
                        throw;
                    }
                    if (previous.Count == 0 && data.Networks.Count > 0 && !StartupEnabled()) SetStartup(true);
                }
            } catch (SafeError e) { issue = e.Message; }
            catch { issue = "无法更改校园网登录信息"; }
            finally { editing = false; Restart(); }
        }

        protected override void ExitThreadCore() {
            if (exiting) return;
            exiting = true;
            timer.Stop();
            work?.Cancel();
            NetworkChange.NetworkAddressChanged -= NetworkChanged;
            NetworkChange.NetworkAvailabilityChanged -= AvailabilityChanged;
            SystemEvents.PowerModeChanged -= PowerChanged;
            reopen.Unregister(null);
            uninstallExit.Unregister(null);
            tray.Visible = false;
            window.Exiting = true;
            if (!window.IsDisposed) window.Close();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                tray.Dispose();
                trayMenu.Dispose();
                timer.Dispose();
                foreach (var icon in icons) icon.Dispose();
                window.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("银杏连")]
[assembly: AssemblyCompany("LightLink")]
[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]

namespace LightLink {
    static class Theme {
        public static readonly Color Paper = ColorTranslator.FromHtml("#F7F9F6");
        public static readonly Color Ink = ColorTranslator.FromHtml("#142B21");
        public static readonly Color Accent = ColorTranslator.FromHtml("#125C40");
        public static readonly Color Border = ColorTranslator.FromHtml("#DEE8DE");
        public static readonly Color Muted = ColorTranslator.FromHtml("#475B50");

        public static Color Tint(Quality quality) {
            if (quality == Quality.Good) return ColorTranslator.FromHtml("#E3F5DE");
            if (quality == Quality.Weak) return ColorTranslator.FromHtml("#FCF0D1");
            return ColorTranslator.FromHtml("#E8EDE8");
        }

        public static Image Art(string name) {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LightLink." + name + ".png"))
            using (Image image = Image.FromStream(stream)) return new Bitmap(image);
        }

        public static Icon Icon(string name) {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LightLink." + name + ".ico"))
            using (var icon = new Icon(stream)) return (Icon)icon.Clone();
        }

        public static void Settings(string section) {
            try { Process.Start(new ProcessStartInfo("ms-settings:" + section) { UseShellExecute = true }); }
            catch { MessageBox.Show("请从 Windows 设置打开此页面。", "银杏连"); }
        }

        public static Button Action(string text, bool primary) {
            var button = new Button {
                Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, AutoSize = false,
                BackColor = primary ? Accent : Color.White, ForeColor = primary ? Color.White : Ink
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Border;
            return button;
        }

        public static Label Label(string text, float size, bool bold = false) {
            return new Label { Text = text, ForeColor = Ink, BackColor = Color.Transparent, AutoSize = false,
                               Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular) };
        }
    }

    sealed class RoundPanel : Panel {
        readonly int radius;
        public Color Fill { get; set; }
        public Color Outline { get; set; }

        public RoundPanel(int radius, Color fill) {
            this.radius = radius;
            Fill = fill;
            BackColor = Color.Transparent;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e) {
            base.OnPaintBackground(e);
            if (Width < 3 || Height < 3) return;
            int d = Math.Min(radius * 2 * DeviceDpi / 96, Math.Min(Width - 2, Height - 2));
            int right = Width - 2, bottom = Height - 2;
            using (var shape = new GraphicsPath()) {
                shape.AddArc(1, 1, d, d, 180, 90);
                shape.AddArc(right - d, 1, d, d, 270, 90);
                shape.AddArc(right - d, bottom - d, d, d, 0, 90);
                shape.AddArc(1, bottom - d, d, d, 90, 90);
                shape.CloseFigure();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(Fill)) e.Graphics.FillPath(brush, shape);
                if (!Outline.IsEmpty) using (var pen = new Pen(Outline)) e.Graphics.DrawPath(pen, shape);
            }
        }
    }

    sealed class CampusWindow : Form {
        readonly RoundPanel hero = new RoundPanel(16, Theme.Tint(Quality.Offline));
        readonly RoundPanel toggles = new RoundPanel(12, Color.White) { Outline = Theme.Border };
        readonly Label title = Theme.Label("未连接", 18, true);
        readonly Label detail = Theme.Label("", 9);
        readonly Label latency = Theme.Label("", 8);
        readonly Label issue = Theme.Label("", 9);
        readonly PictureBox art = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
        readonly Image[] pictures = { Theme.Art("offline"), Theme.Art("weak"), Theme.Art("good") };
        readonly PictureBox mark = new PictureBox { Image = Theme.Art("mark"), SizeMode = PictureBoxSizeMode.Zoom };
        readonly Button primary = Theme.Action("打开 Wi-Fi", true);
        readonly Button options = Theme.Action("⋯", false);
        readonly CheckBox automatic = new CheckBox { Text = "自动连接" };
        readonly CheckBox startup = new CheckBox { Text = "登录时启动" };
        bool updating;

        public event Action<bool> AutomaticChanged;
        public event Action<bool> StartupChanged;
        public event Action Primary;
        public event Action Edit;
        public bool Exiting { get; set; }
        public ContextMenuStrip ProfilesMenu { get; private set; }

        public CampusWindow() {
            Text = "银杏连";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Microsoft YaHei UI", 9);
            BackColor = Theme.Paper;
            ForeColor = Theme.Ink;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(310, 292);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            Place(this, mark, 16, 15, 30, 30);
            Place(this, Theme.Label("银杏连", 15, true), 52, 17, 77, 27);
            Place(this, primary, 130, 16, 125, 28);
            Place(this, options, 261, 15, 33, 30);
            options.AccessibleName = "已保存的校园网";
            Place(this, hero, 16, 57, 278, 128);
            Place(hero, title, 14, 23, 166, 35);
            detail.ForeColor = Theme.Muted;
            Place(hero, detail, 15, 59, 164, 32);
            Place(hero, latency, 15, 94, 130, 20);
            Place(hero, art, 183, 18, 84, 84);

            Place(this, toggles, 16, 198, 278, 78);
            var divider = new Panel { BackColor = Theme.Border };
            Place(toggles, divider, 12, 38, 254, 1);
            automatic.BackColor = startup.BackColor = Color.White;
            Place(toggles, automatic, 12, 5, 244, 31);
            Place(toggles, startup, 12, 41, 244, 31);
            issue.ForeColor = Color.Maroon;
            Place(this, issue, 17, 281, 276, 22);

            ProfilesMenu = new ContextMenuStrip();
            options.Click += (sender, args) => {
                Edit?.Invoke();
                ProfilesMenu.Show(options, new Point(options.Width, options.Height), ToolStripDropDownDirection.BelowLeft);
            };
            primary.Click += (sender, args) => Primary?.Invoke();
            automatic.CheckedChanged += (sender, args) => { if (!updating) AutomaticChanged?.Invoke(automatic.Checked); };
            startup.CheckedChanged += (sender, args) => { if (!updating) StartupChanged?.Invoke(startup.Checked); };
        }

        static void Place(Control parent, Control control, int x, int y, int width, int height) {
            control.SetBounds(x, y, width, height);
            parent.Controls.Add(control);
        }

        public void Render(CampusStatus state, WiFiSnapshot wifi, bool configured, bool enabled, bool startsAtLogin, string problem) {
            updating = true;
            try {
                hero.Fill = Theme.Tint(state.Quality);
                hero.Invalidate(true);
                art.Image = pictures[(int)state.Quality];
                title.Text = state.Title;
                detail.Text = string.IsNullOrEmpty(state.Detail) ? wifi.Name : state.Detail;
                latency.Text = state.Latency.HasValue ? state.Latency + " ms" : "";
                automatic.Checked = enabled;
                startup.Checked = startsAtLogin;
                primary.Text = configured ? "登录信息" : wifi.Connected ? "添加校园网" :
                    wifi.Issue == WiFi.AccessRequired ? "允许识别 Wi-Fi" : "打开 Wi-Fi";
                issue.Text = problem ?? "";
                int preferredHeight = string.IsNullOrEmpty(problem) ? 292 : 309;
                int scaled = preferredHeight * DeviceDpi / 96;
                if (ClientSize.Height != scaled) ClientSize = new Size(ClientSize.Width, scaled);
            } finally { updating = false; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e) {
            if (!Exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                foreach (var image in pictures) image.Dispose();
                mark.Image.Dispose();
                ProfilesMenu.Dispose();
                Icon?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

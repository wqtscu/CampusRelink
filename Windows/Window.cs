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
[assembly: AssemblyVersion("1.0.12.0")]
[assembly: AssemblyFileVersion("1.0.12.0")]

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

        internal static void FillRound(Graphics g, Rectangle r, int radius, Color color) {
            if (r.Width <= 0 || r.Height <= 0) return;
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            using (var path = new GraphicsPath()) using (var brush = new SolidBrush(color)) {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(brush, path);
            }
        }

        public static Button Action(string text, bool primary) {
            return new CampusAction(primary) { Text = text };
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

    sealed class CampusAction : Button {
        readonly bool primary;
        bool pressed;
        public CampusAction(bool primary) {
            this.primary = primary;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            BackColor = Theme.Paper;
            ForeColor = primary ? Color.White : Theme.Ink;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); pressed = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(BackColor);
            int r = 6 * DeviceDpi / 96;
            var bounds = Rectangle.Inflate(ClientRectangle, -1, -1);
            if (primary) Theme.FillRound(e.Graphics, bounds, r, !Enabled ? Color.FromArgb(141, 180, 162) : pressed ? Color.FromArgb(42, 106, 82) : Theme.Accent);
            else {
                Theme.FillRound(e.Graphics, bounds, r, Theme.Border);
                Theme.FillRound(e.Graphics, Rectangle.Inflate(bounds,-1,-1), r, pressed ? Theme.Paper : Color.White);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, bounds, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
        }
    }

    sealed class QuietButton : Button {
        const TextFormatFlags CenteredText = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        public QuietButton(string text) {
            Text = AccessibleName = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = new Font("Microsoft YaHei UI", 8.25f);
            ForeColor = Theme.Muted;
            BackColor = Theme.Paper;
            Cursor = Cursors.Hand;
        }

        public override Size GetPreferredSize(Size proposedSize) {
            Size size = TextRenderer.MeasureText(Text, Font);
            int lineHeight = Math.Max(size.Height, Font.Height);
            return new Size(size.Width, Math.Max(28 * DeviceDpi / 96, lineHeight + 10 * DeviceDpi / 96));
        }

        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, CenteredText);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
        }
    }

    sealed class PlusButton : Button {
        public PlusButton() {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Paper;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
        }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(BackColor);
            Theme.FillRound(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1),
                7 * DeviceDpi / 96, Theme.Accent);
            float x = (Width - 1) / 2f, y = (Height - 1) / 2f, n = 5.5f * DeviceDpi / 96;
            using (var pen = new Pen(Color.White, 1.7f * DeviceDpi / 96)) {
                pen.StartCap = pen.EndCap = LineCap.Round;
                e.Graphics.DrawLine(pen, x - n, y, x + n, y);
                e.Graphics.DrawLine(pen, x, y - n, x, y + n);
            }
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
        }
    }

    sealed class CampusToggle : CheckBox {
        public CampusToggle() {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            CheckedChanged += (sender, args) => Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(BackColor);
            int dpi = DeviceDpi;
            int w = 42 * dpi / 96, h = 20 * dpi / 96, gap = 2 * dpi / 96;
            var track = new Rectangle(Width - w, (Height - h) / 2, w, h);
            Theme.FillRound(e.Graphics, track, h / 2, Checked ? Theme.Accent : Theme.Border);
            int n = h - 2 * gap;
            using (var b = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(b, Checked ? track.Right - n - gap : track.Left + gap, track.Top + gap, n, n);
            TextRenderer.DrawText(e.Graphics, Text, Font,
                new Rectangle(0, 0, track.Left - 4, Height), Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -2));
        }
    }

    sealed class CampusWindow : Form {
        readonly RoundPanel hero = new RoundPanel(16, Theme.Tint(Quality.Offline));
        readonly RoundPanel toggles = new RoundPanel(12, Color.White) { Outline = Theme.Border };
        readonly Label title = Theme.Label("未连接", 16.5f, true);
        readonly Label detail = Theme.Label("", 9);
        readonly Label latency = Theme.Label("", 8);
        readonly Label issue = Theme.Label("", 9);
        readonly PictureBox art = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
        readonly Image[] pictures = { Theme.Art("offline"), Theme.Art("weak"), Theme.Art("good") };
        readonly PictureBox mark = new PictureBox { Image = Theme.Art("mark"), SizeMode = PictureBoxSizeMode.Zoom };
        readonly PlusButton primary = new PlusButton();
        readonly CampusToggle automatic = new CampusToggle { Text = "自动连接" };
        readonly CampusToggle startup = new CampusToggle { Text = "登录时启动" };
        readonly QuietButton uninstall = new QuietButton("卸载银杏连…");
        readonly Panel latencyPill = new Panel { BackColor = Color.Transparent };
        readonly ToolTip plusTip = new ToolTip();
        bool updating;

        public event Action<bool> AutomaticChanged;
        public event Action<bool> StartupChanged;
        public event Action Primary;
        public event Action UninstallRequested;
        public bool Exiting { get; set; }

        public CampusWindow() {
            Text = "银杏连";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Microsoft YaHei UI", 9);
            BackColor = Theme.Paper;
            ForeColor = Theme.Ink;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(310, 328);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ShowIcon = false;
            Place(this, mark, 16, 15, 30, 30);
            var brand = Theme.Label("银杏连", 14.25f, true);
            brand.TextAlign = ContentAlignment.MiddleLeft;
            Place(this, brand, 52, 16, 120, 30);
            Place(this, primary, 266, 17, 28, 28);
            primary.AccessibleName = "添加校园网或修改登录信息";
            plusTip.SetToolTip(primary, primary.AccessibleName);
            Place(this, hero, 16, 59, 278, 128);
            Place(hero, title, 12, 25, 166, 34);
            detail.ForeColor = Theme.Muted;
            Place(hero, detail, 12, 61, 164, 33);
            Place(hero, latencyPill, 14, 80, 70, 20);
            latencyPill.Paint += (sender, e) => Theme.FillRound(e.Graphics, new Rectangle(0, 0, latencyPill.Width - 1, latencyPill.Height - 1), latencyPill.Height / 2, Color.FromArgb(145, Color.White));
            latency.TextAlign = ContentAlignment.MiddleCenter;
            latency.Font = new Font("Consolas", 8.25f);
            latency.Dock = DockStyle.Fill;
            latencyPill.Controls.Add(latency);
            var disc = new Panel { BackColor = Color.Transparent };
            disc.Paint += (sender, e) => { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using (var b = new SolidBrush(Color.FromArgb(153, Color.White))) e.Graphics.FillEllipse(b, 0, 0, disc.Width - 1, disc.Height - 1); };
            Place(hero, disc, 180, 23, 82, 82);
            art.Dock = DockStyle.Fill;
            disc.Controls.Add(art);

            Place(this, toggles, 16, 200, 278, 78);
            var divider = new Panel { BackColor = Theme.Border };
            Place(toggles, divider, 12, 38, 254, 1);
            automatic.BackColor = startup.BackColor = Color.White;
            Place(toggles, automatic, 12, 0, 254, 38);
            Place(toggles, startup, 12, 39, 254, 38);
            issue.ForeColor = Color.Maroon;
            Place(this, issue, 16, 284, 278, 0);
            issue.Visible = false;
            Place(this, uninstall, 16, 284, 278, 28);
            uninstall.Click += (sender, args) => UninstallRequested?.Invoke();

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
                int d = DeviceDpi;
                int ScaleY(int v) { return (v * d + 48) / 96; }
                bool hasDetail = !string.IsNullOrWhiteSpace(detail.Text);
                bool hasLatency = state.Latency.HasValue;
                int oneLine = ScaleY(17);
                var detailSize = hasDetail ? TextRenderer.MeasureText(detail.Text, detail.Font,
                    new Size(detail.Width, ScaleY(34)), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix) : Size.Empty;
                int detailHeight = hasDetail ? Math.Max(oneLine, Math.Min(ScaleY(34), detailSize.Height)) : 0;
                int textHeight = ScaleY(32) + (hasDetail ? ScaleY(3) + detailHeight : 0)
                    + (hasLatency ? ScaleY(3) + ScaleY(20) : 0);
                title.Top = Math.Max(0, (hero.Height - textHeight) / 2);
                detail.Top = title.Top + ScaleY(35);
                detail.Height = detailHeight;
                latencyPill.Top = title.Top + textHeight - ScaleY(20);
                detail.Visible = hasDetail;
                latencyPill.Visible = hasLatency;
                if (hasLatency) latencyPill.Width = TextRenderer.MeasureText(latency.Text, latency.Font).Width + ScaleY(12);
                issue.Text = problem ?? "";
                LayoutFooter();
            } finally { updating = false; }
        }

        void LayoutFooter() {
            int Scale(int dip) { return (dip * DeviceDpi + 48) / 96; }
            bool hasIssue = !string.IsNullOrWhiteSpace(issue.Text);
            issue.Top = toggles.Bottom + Scale(6);
            issue.Visible = hasIssue;
            if (hasIssue) {
                using (var graphics = issue.CreateGraphics()) {
                    issue.Height = TextRenderer.MeasureText(graphics, issue.Text, issue.Font,
                        new Size(issue.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height
                        + Scale(2);
                }
            } else {
                issue.Height = 0;
            }
            uninstall.Top = issue.Bottom + (hasIssue ? Scale(4) : 0);
            uninstall.Height = uninstall.GetPreferredSize(Size.Empty).Height;
            int height = uninstall.Bottom + Scale(16);
            if (ClientSize.Height != height) ClientSize = new Size(ClientSize.Width, height);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e) {
            base.OnDpiChanged(e);
            BeginInvoke((Action)LayoutFooter);
        }

        protected override void OnFormClosing(FormClosingEventArgs e) {
            if (!Exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                foreach (var image in pictures) image.Dispose();
                mark.Image.Dispose();
                plusTip.Dispose();
                Icon?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

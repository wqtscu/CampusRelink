using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("校园续连")]
[assembly: AssemblyCompany("LightLink")]
[assembly: AssemblyVersion("1.0.13.0")]
[assembly: AssemblyFileVersion("1.0.13.0")]

namespace LightLink {
    static class Theme {
        public static readonly Color Paper = ColorTranslator.FromHtml("#F4F7FC");
        public static readonly Color Ink = ColorTranslator.FromHtml("#152540");
        public static readonly Color Accent = ColorTranslator.FromHtml("#245FDB");
        public static readonly Color Border = ColorTranslator.FromHtml("#DCE5F1");
        public static readonly Color Muted = ColorTranslator.FromHtml("#566883");

        public const int PanelWidth = 336;
        public static readonly Color Ice = ColorTranslator.FromHtml("#E9F1FF");
        public static readonly Color Danger = ColorTranslator.FromHtml("#AD3935");

        public static void DrawWiFi(Graphics g, Rectangle bounds, Color color) {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height * 0.85f);
            g.ScaleTransform(bounds.Width / 16f, bounds.Height / 16f);
            using (var pen = new Pen(color, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                for (int r = 10; r >= 2; r -= 4)
                    g.DrawArc(pen, -r, -r, 2 * r, 2 * r, 228, 84);
            }
            g.Restore(state);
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
            catch { MessageBox.Show("请从 Windows 设置打开此页面。", "校园续连"); }
        }

        internal static GraphicsPath RoundedPath(Rectangle r, int radius) {
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void FillRound(Graphics g, Rectangle r, int radius, Color color) {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = RoundedPath(r, radius))
            using (var brush = new SolidBrush(color)) {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(brush, path);
            }
        }

        public static Button Action(string text, bool primary) {
            return new CampusAction(primary) { Text = text };
        }

        public static Label Label(string text, float size, bool bold = false) {
            return new Label { Text = text, ForeColor = Ink, BackColor = Color.Transparent, AutoSize = false, UseMnemonic = false,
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
            var bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            using (var shape = Theme.RoundedPath(bounds, radius * DeviceDpi / 96)) {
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
            Font = new Font("Microsoft YaHei UI", 9.75f, primary ? FontStyle.Bold : FontStyle.Regular);
            BackColor = Theme.Paper;
            ForeColor = primary ? Color.White : Theme.Ink;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); pressed = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(BackColor);
            int r = 9 * DeviceDpi / 96;
            var bounds = Rectangle.Inflate(ClientRectangle, -1, -1);
            if (primary) Theme.FillRound(e.Graphics, bounds, r, !Enabled ? Color.FromArgb(142, 169, 224) : pressed ? Color.FromArgb(24, 65, 168) : Theme.Accent);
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
            Font = new Font("Microsoft YaHei UI", 9f);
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
                10 * DeviceDpi / 96, Theme.Accent);
            float x = (Width - 1) / 2f, y = (Height - 1) / 2f, n = 6.5f * DeviceDpi / 96;
            using (var pen = new Pen(Color.White, 1.7f * DeviceDpi / 96)) {
                pen.StartCap = pen.EndCap = LineCap.Round;
                e.Graphics.DrawLine(pen, x - n, y, x + n, y);
                e.Graphics.DrawLine(pen, x, y - n, x, y + n);
            }
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
        }
    }

    sealed class CampusToggle : CheckBox {
        readonly bool startup;

        public CampusToggle(bool startup) {
            this.startup = startup;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = new Font("Microsoft YaHei UI", 10.5f);
            BackColor = Color.White;
            Cursor = Cursors.Hand;
            CheckedChanged += (sender, args) => Invalidate();
        }

        void DrawSymbol(Graphics g) {
            var state = g.Save();
            float scale = DeviceDpi / 96f;
            g.TranslateTransform(0, (Height - 28 * scale) / 2);
            g.ScaleTransform(scale, scale);
            Theme.FillRound(g, new Rectangle(0, 0, 28, 28), 8, Theme.Ice);
            g.TranslateTransform(14, 14);
            using (var pen = new Pen(Theme.Accent, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var fill = new SolidBrush(Theme.Accent)) {
                if (startup) {
                    g.DrawArc(pen, -6, -6, 12, 12, -52, 284);
                    g.DrawLine(pen, 0, -7, 0, 0);
                } else {
                    for (int i = 0; i < 2; i++) {
                        g.DrawArc(pen, -6, -6, 12, 12, 211, 140);
                        g.FillPolygon(fill, new[] { new Point(3,-2), new Point(9,-2), new Point(6,2) });
                        g.RotateTransform(180);
                    }
                }
            }
            g.Restore(state);
        }

        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(BackColor);
            DrawSymbol(e.Graphics);
            int dpi = DeviceDpi;
            int w = 38 * dpi / 96, h = 22 * dpi / 96, gap = (2 * dpi + 48) / 96;
            var track = new Rectangle(Width - w - 1, (Height - h) / 2, w, h);
            Theme.FillRound(e.Graphics, track, h / 2, Checked ? Theme.Accent : Color.FromArgb(154, 168, 189));
            int n = h - 2 * gap;
            e.Graphics.FillEllipse(Brushes.White, Checked ? track.Right - n - gap : track.Left + gap, track.Top + gap, n, n);
            int x = 39 * dpi / 96;
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(x, 0, track.Left - x - 4, Height), Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -2));
        }
    }

    sealed class CampusWindow : Form {
        readonly StatusCard hero = new StatusCard();
        readonly RoundPanel toggles = new RoundPanel(17, Color.White) { Outline = Theme.Border };
        readonly Label issue = Theme.Label("", 9);
        readonly PictureBox mark = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        readonly PlusButton primary = new PlusButton();
        readonly CampusToggle automatic = new CampusToggle(false) { Text = "自动连接" };
        readonly CampusToggle startup = new CampusToggle(true) { Text = "登录时启动" };
        readonly QuietButton uninstall = new QuietButton("卸载校园续连…");
        readonly ToolTip plusTip = new ToolTip();
        bool updating;

        public event Action<bool> AutomaticChanged;
        public event Action<bool> StartupChanged;
        public event Action Primary;
        public event Action UninstallRequested;
        public bool Exiting { get; set; }

        public CampusWindow() {
            Text = "校园续连";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Microsoft YaHei UI", 9);
            BackColor = Theme.Paper;
            ForeColor = Theme.Ink;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(Theme.PanelWidth, 379);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ShowIcon = false;
            mark.Image = Theme.Art("mark");
            Place(this, mark, 18, 17, 32, 32);
            var brand = Theme.Label("校园续连", 14.25f, true);
            brand.TextAlign = ContentAlignment.MiddleLeft;
            Place(this, brand, 56, 17, 96, 32);
            var english = new Label { Text = "CampusRelink", ForeColor = Theme.Muted,
                Font = new Font("Segoe UI Semibold", 9), TextAlign = ContentAlignment.MiddleLeft };
            Place(this, english, 152, 20, 112, 32);
            Place(this, primary, 286, 17, 32, 32);
            primary.AccessibleName = "添加校园网或修改登录信息";
            plusTip.SetToolTip(primary, primary.AccessibleName);
            Place(this, hero, 18, 66, 300, 148);

            Place(this, toggles, 18, 228, 300, 103);
            var divider = new Panel { BackColor = Theme.Border };
            Place(toggles, divider, 54, 51, 231, 1);
            Place(toggles, automatic, 15, 2, 270, 49);
            Place(toggles, startup, 15, 52, 270, 49);
            issue.ForeColor = Theme.Danger;
            Place(this, issue, 18, 341, 300, 0);
            issue.Visible = false;
            Place(this, uninstall, 18, 341, 300, 28);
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
                hero.Render(state, wifi.Name);
                automatic.Checked = enabled;
                startup.Checked = startsAtLogin;
                issue.Text = problem ?? "";
                LayoutFooter();
            } finally { updating = false; }
        }

        void LayoutFooter() {
            int Scale(int dip) { return (dip * DeviceDpi + 48) / 96; }
            bool hasIssue = !string.IsNullOrWhiteSpace(issue.Text);
            issue.Top = toggles.Bottom + Scale(10);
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
            int height = uninstall.Bottom + Scale(10);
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
                mark.Image.Dispose();
                plusTip.Dispose();
                Icon?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

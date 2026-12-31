using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace LightLink {
    // The card is read as one status, including its detail and measured latency.
    sealed class StatusCard : Control {
        const TextFormatFlags Plain = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        readonly Image[] pictures = { Theme.Art("offline"), Theme.Art("weak"), Theme.Art("good") };
        readonly Font titleFont = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold);
        readonly Font detailFont = new Font("Microsoft YaHei UI", 9.75f);
        readonly Font latencyFont = new Font("Segoe UI", 9f, FontStyle.Bold);
        CampusStatus state = new CampusStatus();
        string detail = "", latency = "";
        bool showNetwork;

        public StatusCard() {
            DoubleBuffered = ResizeRedraw = true;
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            BackColor = Theme.Paper;
        }

        public void Render(CampusStatus status, string network) {
            state = status;
            showNetwork = string.IsNullOrEmpty(state.Detail) && !string.IsNullOrEmpty(network);
            detail = showNetwork ? network : state.Detail ?? "";
            latency = state.Latency.HasValue ? state.Latency + " ms" : "";
            AccessibleName = (state.Title + " " + detail + " " + latency).Trim();
            Invalidate();
        }

        int D(int value) { return (value * DeviceDpi + 48) / 96; }

        void DrawBackground(Graphics g) {
            Color left, right;
            switch (state.Quality) {
                case Quality.Good:
                    left = Color.FromArgb(0x14, 0x3B, 0xA4);
                    right = Color.FromArgb(0x27, 0x8C, 0xF4);
                    break;
                case Quality.Weak:
                    left = Color.FromArgb(0x80, 0x40, 0x0C);
                    right = Color.FromArgb(0xD3, 0x8A, 0x21);
                    break;
                default:
                    left = Color.FromArgb(0x3B, 0x4C, 0x5D);
                    right = Color.FromArgb(0x75, 0x8A, 0x95);
                    break;
            }
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            var saved = g.Save();
            using (var shape = Theme.RoundedPath(bounds, D(20)))
            using (var gradient = new LinearGradientBrush(bounds, left, right, LinearGradientMode.Horizontal)) {
                g.FillPath(gradient, shape);
                g.SetClip(shape, CombineMode.Intersect);
            }

            Rectangle Disc(int diameter) {
                int size = D(diameter);
                return new Rectangle(Width - D(68) - size / 2, (Height - size) / 2, size, size);
            }
            // Fade out the rings on the left so longer messages remain readable.
            using (var fade = new LinearGradientBrush(bounds, Color.Transparent, Color.White, LinearGradientMode.Horizontal)) {
                fade.Blend = new Blend { Positions = new[] { 0f, 0.57f, 0.72f, 1f }, Factors = new[] { 0f, 0f, 1f, 1f } };
                foreach (int diameter in new[] { 174, 134 }) {
                    fade.LinearColors = new[] { Color.Transparent, Color.FromArgb(diameter == 174 ? 31 : 54, Color.White) };
                    using (var pen = new Pen(fade, DeviceDpi / 96f)) g.DrawEllipse(pen, Disc(diameter));
                }
            }
            using (var halo = new SolidBrush(Color.FromArgb(31, Color.White))) g.FillEllipse(halo, Disc(108));
            using (var disc = new SolidBrush(Color.FromArgb(240, Color.White))) g.FillEllipse(disc, Disc(88));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(pictures[(int)state.Quality], Disc(70));
            g.Restore(saved);
        }

        // GDI can ellipsize an unbroken SSID before drawing the second line.
        // Measure the first line and draw both halves separately, keeping graphemes intact.
        int NetworkBreak(Graphics g, int width) {
            int lineEnd = detail.Length;
            foreach (int start in StringInfo.ParseCombiningCharacters(detail)) {
                if (start == 0) continue;
                if (TextRenderer.MeasureText(g, detail.Substring(0, start), detailFont, Size.Empty,
                    Plain | TextFormatFlags.SingleLine).Width > width - D(3)) break;
                lineEnd = start;
            }
            int preferred = detail.LastIndexOfAny(new[] { '-', '_', ' ' }, lineEnd - 1) + 1;
            if (preferred > 0 && TextRenderer.MeasureText(g, detail.Substring(preferred), detailFont, Size.Empty,
                Plain | TextFormatFlags.SingleLine).Width <= width) return preferred;
            return lineEnd;
        }

        protected override void OnPaint(PaintEventArgs e) {
            if (Width < 3 || Height < 3) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawBackground(g);
            int x = D(20), width = Width - D(124) - x;
            int detailX = showNetwork ? x + D(21) : x;
            int detailWidth = width - (detailX - x);
            var single = Plain | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            var wrap = Plain | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
            int titleHeight = Math.Max(D(34), titleFont.Height);
            int lineHeight = Math.Max(D(18), detailFont.Height);
            int split = detail.Length;
            if (showNetwork && TextRenderer.MeasureText(g, detail, detailFont, Size.Empty, single).Width > detailWidth)
                split = NetworkBreak(g, detailWidth);
            int detailHeight = showNetwork ? (split < detail.Length ? 2 : 1) * lineHeight :
                detail.Length == 0 ? 0 : Math.Min(2 * lineHeight, Math.Max(lineHeight,
                    TextRenderer.MeasureText(g, detail, detailFont, new Size(detailWidth, int.MaxValue), wrap).Height));
            int y = (Height - titleHeight - (detailHeight == 0 ? 0 : D(5) + detailHeight)
                - (latency.Length == 0 ? 0 : D(35))) / 2;
            TextRenderer.DrawText(g, state.Title, titleFont, new Rectangle(x, y, width, titleHeight),
                Color.White, single | TextFormatFlags.EndEllipsis);
            y += titleHeight;
            if (detailHeight > 0) {
                y += D(5);
                var bounds = new Rectangle(detailX, y, detailWidth, detailHeight);
                if (showNetwork) {
                    Theme.DrawWiFi(g, new Rectangle(x, y + (detailHeight - D(15)) / 2, D(15), D(15)), Color.White);
                    bounds.Height = lineHeight;
                    TextRenderer.DrawText(g, detail.Substring(0, split), detailFont, bounds, Color.White, single);
                    if (split < detail.Length) {
                        bounds.Y += lineHeight;
                        TextRenderer.DrawText(g, detail.Substring(split), detailFont, bounds,
                            Color.White, single | TextFormatFlags.EndEllipsis);
                    }
                } else {
                    TextRenderer.DrawText(g, detail, detailFont, bounds, Color.White, wrap | TextFormatFlags.EndEllipsis);
                }
                y += detailHeight;
            }
            if (latency.Length == 0) return;
            y += D(11);
            int textWidth = TextRenderer.MeasureText(g, latency, latencyFont, Size.Empty, single).Width;
            var pill = new Rectangle(x, y, D(38) + textWidth, D(24));
            Theme.FillRound(g, pill, D(12), Color.FromArgb(44, Color.Black));
            float scale = DeviceDpi / 96f;
            var saved = g.Save();
            g.TranslateTransform(x + D(10), y + D(12));
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(Color.White, 1.5f) { LineJoin = LineJoin.Round }) {
                g.DrawLines(pen, new[] { new Point(0,0), new Point(3,0), new Point(5,-5), new Point(8,5),
                    new Point(10,-2), new Point(11,0), new Point(14,0) });
            }
            g.Restore(saved);
            TextRenderer.DrawText(g, latency, latencyFont, new Rectangle(x + D(29), y, textWidth, pill.Height), Color.White, single);
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                foreach (var image in pictures) image.Dispose();
                titleFont.Dispose();
                detailFont.Dispose();
                latencyFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

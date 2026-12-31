using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LightLink {
    sealed class ProfileEditor : Form {
        readonly WiFiSnapshot snapshot;
        SavedNetwork existing;
        readonly SavedNetwork current;
        readonly Label heading = Theme.Label("", 14.25f, true);
        readonly Label network = Theme.Label("", 9);
        readonly ComboBox picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Panel viewport = new Panel { AutoScroll = true, BackColor = Theme.Paper };
        readonly Button remove = new QuietButton("删除");
        readonly Button cancel = Theme.Action("取消", false);
        readonly List<SavedNetwork> choices = new List<SavedNetwork>();
        bool resetting;
        public SavedNetwork SelectedProfile { get { return existing; } }
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        readonly TableLayoutPanel fields = new TableLayoutPanel();
        readonly Dictionary<LoginField, Control> inputs = new Dictionary<LoginField, Control>();
        readonly TextBox address = new TextBox();
        readonly Label issue = Theme.Label("", 9);
        readonly Button commit = Theme.Action("识别登录页", true);
        ParsedPage page;
        bool checking;
        public SavedNetwork Profile { get; private set; }
        public bool RemoveRequested { get; private set; }

        public ProfileEditor(WiFiSnapshot snapshot, SavedNetwork existing, IEnumerable<SavedNetwork> saved) {
            this.snapshot = snapshot;
            current = existing;
            SizeGripStyle = SizeGripStyle.Hide;
            Font = new Font("Microsoft YaHei UI", 9.75f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Theme.Paper;
            ClientSize = new Size(Theme.PanelWidth, 202);
            DoubleBuffered = true;
            network.ForeColor = Theme.Muted;
            network.AutoEllipsis = true;
            heading.TextAlign = network.TextAlign = ContentAlignment.MiddleLeft;
            fields.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Controls.AddRange(new Control[] { heading, network, picker, viewport, issue, commit, cancel, remove });
            fields.ColumnCount = 1;
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.Dock = DockStyle.Top;
            fields.AutoSize = true;
            viewport.Controls.Add(fields);
            issue.ForeColor = Theme.Danger;
            commit.Click += Commit;
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            AcceptButton = commit;
            remove.ForeColor = Theme.Danger;
            remove.Click += (sender, args) => {
                if (existing == null) return;
                RemoveRequested = true;
                DialogResult = DialogResult.OK;
            };
            choices.Add(null);
            choices.AddRange(saved.Where(item => !snapshot.Connected || item.SsidKey != snapshot.Key));
            picker.AccessibleName = "校园网";
            picker.Items.Add(snapshot.Connected ? snapshot.Name ?? "添加校园网" : "添加校园网");
            foreach (var other in choices.Skip(1)) picker.Items.Add(other.Name);
            picker.SelectedIndex = 0;
            picker.SelectedIndexChanged += (sender, args) => {
                if (!resetting && !checking && picker.SelectedIndex >= 0)
                    ResetProfile(choices[picker.SelectedIndex] ?? current);
            };
            issue.TextChanged += (sender, args) => { if (!resetting) Relayout(); };
            ResetProfile(current);
        }

        int D(int points) { return (points * DeviceDpi + 48) / 96; }
        bool HasTarget { get { return existing != null || (snapshot.Connected && !string.IsNullOrEmpty(snapshot.Name)); } }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            Theme.FillRound(e.Graphics, new Rectangle(D(20), D(20), D(40), D(40)), D(12), Theme.Ice);
            Theme.DrawWiFi(e.Graphics, new Rectangle(D(30), D(30), D(20), D(20)), Theme.Accent);
        }

        void Relayout() {
            bool select = choices.Count > 1;
            bool showName = !select && HasTarget;
            int left = D(20), width = D(Theme.PanelWidth - 40);
            heading.SetBounds(D(70), D(showName ? 17 : 26), D(246), D(28));
            network.SetBounds(D(70), D(43), D(246), D(20));
            network.Visible = showName;
            int y = D(76);
            picker.Visible = select;
            if (select) {
                picker.SetBounds(left, y, width, D(26));
                y = picker.Bottom + D(14);
            }
            viewport.Visible = HasTarget;
            if (HasTarget) {
                viewport.Width = width;
                int contentHeight = fields.GetPreferredSize(new Size(width, 0)).Height;
                viewport.SetBounds(left, y, width, Math.Min(D(246), contentHeight));
                y = viewport.Bottom + D(6);
            }
            issue.Visible = issue.Text.Length != 0;
            if (issue.Text.Length > 0) {
                int height = TextRenderer.MeasureText(issue.Text, issue.Font, new Size(width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + D(4);
                issue.SetBounds(left, y, width, height);
                y = issue.Bottom + D(12);
            }
            int actionWidth = D(HasTarget ? 104 : 128);
            commit.SetBounds(left + width - actionWidth, y, actionWidth, D(34));
            cancel.SetBounds(commit.Left - D(68), y, D(58), D(34));
            remove.SetBounds(left, y, D(42), D(34));
            remove.Visible = existing != null;
            ClientSize = new Size(D(Theme.PanelWidth), commit.Bottom + D(20));
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Relayout(); }

        protected override void OnDpiChanged(DpiChangedEventArgs e) {
            base.OnDpiChanged(e);
            BeginInvoke((Action)Relayout);
        }

        void ClearFields() {
            // The address input is reused after the network selection changes.
            address.Parent?.Controls.Remove(address);
            foreach (Control c in fields.Controls.Cast<Control>().ToArray()) {
                fields.Controls.Remove(c);
                c.Dispose();
            }
            inputs.Clear();
        }

        void ResetProfile(SavedNetwork value) {
            resetting = true;
            existing = value;
            page = null;
            issue.Text = "";
            address.Text = "";
            ClearFields();
            Text = heading.Text = existing == null ? "添加校园网" : "登录信息";
            network.Text = existing?.Name ?? snapshot.Name ?? "";
            commit.Enabled = true;
            commit.Text = HasTarget ? "识别登录页" :
                snapshot.Issue == WiFi.AccessRequired ? "允许识别 Wi-Fi" : "加入 Wi-Fi";
            if (existing != null) ShowForm(new ParsedPage { Address = new Uri(existing.Portal), Recipe = existing.Recipe });
            else if (HasTarget) ShowAddress();
            resetting = false;
            Relayout();
        }

        void Row(string caption, Control control) {
            var label = Theme.Label(caption, 9);
            label.ForeColor = Theme.Muted;
            label.AutoSize = true;
            label.MaximumSize = new Size(D(Theme.PanelWidth - 40), 0);
            label.Margin = new Padding(0, 0, 0, D(control == null ? 12 : 4));
            fields.Controls.Add(label);
            if (control == null) return;
            control.AccessibleName = caption;
            Control row = control;
            if (control is TextBox input) {
                input.BorderStyle = BorderStyle.None;
                input.BackColor = Color.White;
                input.ForeColor = Theme.Ink;
                var frame = new RoundPanel(9, Color.White) { Outline = Theme.Border, Height = D(34) };
                frame.Padding = new Padding(D(10), Math.Max(0, (frame.Height - input.PreferredHeight) / 2), D(10), 0);
                input.Dock = DockStyle.Top;
                frame.Enter += (sender, args) => { frame.Outline = Theme.Accent; frame.Invalidate(); };
                frame.Leave += (sender, args) => { frame.Outline = Theme.Border; frame.Invalidate(); };
                frame.Click += (sender, args) => input.Focus();
                frame.Controls.Add(input);
                row = frame;
            }
            row.Dock = DockStyle.Top;
            row.Margin = new Padding(0, 0, 0, D(10));
            fields.Controls.Add(row);
        }

        void ShowAddress() { Row("登录地址（可留空）", address); }

        void ShowForm(ParsedPage result) {
            page = result;
            ClearFields();
            Row((page.Address.Scheme == "http" ? "HTTP · " : "") + page.Address.Host, null);
            foreach (LoginField field in page.Recipe.Fields) {
                string value = "";
                existing?.Values.TryGetValue(field.Id, out value);
                Control control;
                if (field.Choices.Count > 0) {
                    var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                    picker.DisplayMember = "Value";
                    picker.ValueMember = "Key";
                    picker.DataSource = new[] { new KeyValuePair<string, string>("", "请选择") }.Concat(field.Choices.OrderBy(x => x.Key)).ToArray();
                    picker.SelectedValue = value ?? "";
                    picker.SelectedIndexChanged += (sender, args) => RefreshSave();
                    control = picker;
                } else {
                    control = new TextBox { Text = value ?? "", UseSystemPasswordChar = field.Secret, MaxLength = 512 };
                    control.TextChanged += (sender, args) => RefreshSave();
                }
                inputs.Add(field, control);
                Row(field.Label, control);
            }
            commit.Text = "保存并连接";
            RefreshSave();
            if (!resetting) Relayout();
        }

        void RefreshSave() {
            if (page != null) commit.Enabled = !checking && inputs.Values.All(c =>
                !string.IsNullOrEmpty(c is ComboBox choice ? choice.SelectedValue as string : c.Text));
        }

        async void Commit(object sender, EventArgs args) {
            if (checking) return;
            if (!HasTarget) {
                DialogResult = DialogResult.Cancel;
                Theme.Settings(snapshot.Issue == WiFi.AccessRequired ? "privacy-location" : "network-wifi");
                return;
            }
            issue.Text = "";
            if (page == null) {
                checking = true;
                commit.Enabled = picker.Enabled = false;
                commit.Text = "正在识别";
                try {
                    var result = await new CampusEngine(new BoundHttp(snapshot)).Identify(address.Text, lifetime.Token);
                    if (!lifetime.IsCancellationRequested && !IsDisposed) ShowForm(result);
                } catch (SafeError e) { if (!IsDisposed) issue.Text = e.Message; }
                catch (OperationCanceledException) { if (!IsDisposed) issue.Text = "Wi-Fi 已切换或检测已取消"; }
                catch { if (!IsDisposed) issue.Text = "暂时无法读取认证页"; }
                finally {
                    checking = false;
                    if (!IsDisposed) {
                        picker.Enabled = true;
                        if (page == null) { commit.Enabled = true; commit.Text = "识别登录页"; }
                        else RefreshSave();
                    }
                }
                return;
            }
            if (existing == null && !snapshot.Same(WiFi.Read())) {
                issue.Text = "Wi-Fi 已切换，请重新添加";
                return;
            }
            var edited = new SavedNetwork {
                Id = existing?.Id ?? Guid.NewGuid().ToString("N"), Name = existing?.Name ?? snapshot.Name,
                SsidKey = existing?.SsidKey ?? snapshot.Key, Portal = page.Address.AbsoluteUri, Recipe = page.Recipe
            };
            foreach (var entry in inputs) {
                string value = entry.Value is ComboBox picker ? picker.SelectedValue as string : entry.Value.Text;
                if (string.IsNullOrEmpty(value)) { issue.Text = "请填写" + entry.Key.Label; return; }
                edited.Values.Add(entry.Key.Id, value);
            }
            Profile = edited;
            DialogResult = DialogResult.OK;
        }

        protected override void OnFormClosed(FormClosedEventArgs e) {
            lifetime.Cancel();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing) {
            if (disposing) { lifetime.Dispose(); address.Dispose(); }
            base.Dispose(disposing);
        }
    }
}

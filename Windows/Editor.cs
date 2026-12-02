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
        readonly Label heading = Theme.Label("", 16.5f, true);
        readonly Label network = Theme.Label("", 9);
        readonly ComboBox picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Panel viewport = new Panel { AutoScroll = true, BackColor = Theme.Paper };
        readonly Button remove = Theme.Action("删除", false);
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
            Font = new Font("Microsoft YaHei UI", 9);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Theme.Paper;
            ClientSize = new Size(310, 220);
            Controls.AddRange(new Control[] { heading, network, picker, viewport, issue, commit, cancel, remove });
            fields.ColumnCount = 1;
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.Dock = DockStyle.Top;
            fields.AutoSize = true;
            viewport.Controls.Add(fields);
            issue.ForeColor = Color.Maroon;
            commit.Click += Commit;
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            AcceptButton = commit;
            remove.ForeColor = Color.Maroon;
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

        void Relayout() {
            bool select = choices.Count > 1;
            int y = 16;
            heading.SetBounds(D(20), D(y), D(270), D(31)); y += 43;
            picker.Visible = select;
            network.Visible = !select && HasTarget;
            if (select) { picker.SetBounds(D(20), D(y), D(270), D(26)); y += 37; }
            else if (HasTarget) { network.SetBounds(D(20), D(y), D(270), D(21)); y += 33; }
            viewport.Visible = HasTarget;
            if (HasTarget) {
                int height = page == null ? 57 : Math.Min(246, 40 + 50 * page.Recipe.Fields.Count);
                viewport.SetBounds(D(20), D(y), D(270), D(height)); y += height + 10;
            }
            issue.Visible = issue.Text.Length != 0;
            if (issue.Text.Length > 0) { issue.SetBounds(D(20), D(y), D(270), D(34)); y += 39; }
            int actionWidth = HasTarget && page == null ? 96 : 106;
            commit.SetBounds(D(290 - actionWidth), D(y), D(actionWidth), D(25));
            cancel.SetBounds(D(232 - actionWidth), D(y), D(52), D(25));
            remove.SetBounds(D(20), D(y), D(48), D(25));
            remove.Visible = existing != null;
            ClientSize = new Size(D(310), D(y + 45));
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Relayout(); }

        void ResetProfile(SavedNetwork value) {
            resetting = true;
            existing = value;
            page = null;
            issue.Text = "";
            address.Text = "";
            foreach (Control c in fields.Controls.Cast<Control>().ToArray()) {
                fields.Controls.Remove(c);
                if (c != address) c.Dispose();
            }
            inputs.Clear();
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
            label.AutoSize = true;
            label.Margin = new Padding(0, 6, 0, 2);
            fields.Controls.Add(label);
            if (control == null) return;
            control.AccessibleName = caption;
            control.Dock = DockStyle.Top;
            control.Margin = new Padding(0, 0, 8, 4);
            fields.Controls.Add(control);
        }

        void ShowAddress() { Row("登录地址（可留空）", address); }

        void ShowForm(ParsedPage result) {
            page = result;
            foreach (Control c in fields.Controls.Cast<Control>().ToArray()) {
                fields.Controls.Remove(c);
                if (c != address) c.Dispose();
            }
            inputs.Clear();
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

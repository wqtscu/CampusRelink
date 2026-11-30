using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LightLink {
    sealed class ProfileEditor : Form {
        readonly WiFiSnapshot snapshot;
        readonly SavedNetwork existing;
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

        public ProfileEditor(WiFiSnapshot snapshot, SavedNetwork existing) {
            this.snapshot = snapshot;
            this.existing = existing;
            Text = existing == null ? "添加校园网" : "登录信息";
            Font = new Font("Microsoft YaHei UI", 9);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Theme.Paper;
            ClientSize = new Size(310, 312);
            var heading = Theme.Label(existing?.Name ?? snapshot.Name, 13, true);
            heading.SetBounds(16, 15, 278, 27);
            Controls.Add(heading);
            var viewport = new Panel { AutoScroll = true, BackColor = Theme.Paper };
            viewport.SetBounds(16, 51, 278, 186);
            fields.ColumnCount = 1;
            fields.Dock = DockStyle.Top;
            fields.AutoSize = true;
            viewport.Controls.Add(fields);
            Controls.Add(viewport);
            issue.ForeColor = Color.Maroon;
            issue.SetBounds(16, 244, 278, 25);
            Controls.Add(issue);
            commit.SetBounds(179, 272, 115, 28);
            commit.Click += Commit;
            Controls.Add(commit);
            var cancel = Theme.Action("取消", false);
            cancel.SetBounds(97, 272, 74, 28);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;
            AcceptButton = commit;

            if (existing == null) ShowAddress();
            else {
                var remove = Theme.Action("移除", false);
                remove.SetBounds(16, 272, 71, 28);
                remove.Click += (sender, args) => {
                    if (MessageBox.Show(this, "移除这个校园网及其登录信息？", "银杏连", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                    RemoveRequested = true;
                    DialogResult = DialogResult.OK;
                };
                Controls.Add(remove);
                ShowForm(new ParsedPage { Address = new Uri(existing.Portal), Recipe = existing.Recipe });
            }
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
            fields.Controls.Clear();
            Row((page.Address.Scheme == "http" ? "HTTP · " : "") + page.Address.Host, null);
            foreach (LoginField field in page.Recipe.Fields) {
                string value = "";
                existing?.Values.TryGetValue(field.Id, out value);
                Control control;
                if (field.Choices.Count > 0) {
                    var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                    picker.DisplayMember = "Value";
                    picker.ValueMember = "Key";
                    picker.DataSource = field.Choices.OrderBy(x => x.Key).ToArray();
                    picker.SelectedValue = value ?? "";
                    control = picker;
                } else {
                    control = new TextBox { Text = value ?? "", UseSystemPasswordChar = field.Secret, MaxLength = 512 };
                }
                inputs.Add(field, control);
                Row(field.Label, control);
            }
            commit.Text = "保存并连接";
        }

        async void Commit(object sender, EventArgs args) {
            if (checking) return;
            issue.Text = "";
            if (page == null) {
                checking = true;
                commit.Enabled = false;
                commit.Text = "正在识别";
                try {
                    var result = await new CampusEngine(new BoundHttp(snapshot)).Identify(address.Text, lifetime.Token);
                    if (!lifetime.IsCancellationRequested && !IsDisposed) ShowForm(result);
                } catch (SafeError e) { if (!IsDisposed) issue.Text = e.Message; }
                catch (OperationCanceledException) { if (!IsDisposed) issue.Text = "Wi-Fi 已切换或检测超时"; }
                catch { if (!IsDisposed) issue.Text = "暂时无法读取认证页"; }
                finally {
                    checking = false;
                    if (!IsDisposed) {
                        commit.Enabled = true;
                        if (page == null) commit.Text = "识别登录页";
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
            if (disposing) lifetime.Dispose();
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Drawing;
using System.Linq;
using System.Net;
using System.IO;
using System.Windows.Forms;
using LightLink;
static class UiChecks {
 static void Check(bool result, string message) { if (!result) throw new Exception(message); }
 static void Draw(Form form, string path) {
   if (!form.Visible) {
     form.StartPosition = FormStartPosition.Manual;
     form.Location = new Point(-15000,-15000);
     form.Show();
     Application.DoEvents();
   }
   using (var bitmap = new Bitmap(form.Width, form.Height)) {
     form.DrawToBitmap(bitmap, new Rectangle(0,0,bitmap.Width,bitmap.Height));
     bitmap.Save(path);
   }
 }
 [STAThread] static void Main(string[] args) {
   Application.EnableVisualStyles();
   Application.SetCompatibleTextRenderingDefault(false);
   var wifi = new WiFiSnapshot { Name="Campus Wi-Fi", Key="demo", Address=IPAddress.Loopback };
   using (var home = new CampusWindow()) {
     Check(home.Text == "校园续连", "Product name");
     var card = home.Controls.OfType<StatusCard>().Single();
     var plus = home.Controls.OfType<PlusButton>().Single();
     var uninstall = home.Controls.OfType<Button>().Single(x => x.Text == "卸载校园续连…");
     int calls = 0, automaticChanges = 0, startupChanges = 0, uninstallRequests = 0;
     home.Primary += () => calls++;
     home.AutomaticChanged += value => automaticChanges++;
     home.StartupChanged += value => startupChanges++;
     home.UninstallRequested += () => uninstallRequests++;
     Click(plus);
     Check(calls == 1, "Plus wired");
     Check(home.Controls.OfType<PlusButton>().Count() == 1, "Single primary entry");
     Check(uninstall is QuietButton && uninstall.FlatAppearance.BorderSize == 0, "Uninstall is a borderless button");
     var group = home.Controls.OfType<RoundPanel>().Single(x => !x.Outline.IsEmpty);
     var switches=group.Controls.OfType<CampusToggle>().ToArray();
     Check(switches.Length==2, "Two switch rows");
     home.Render(new CampusStatus("等待校园 Wi-Fi"), wifi, false, false, true, null);
     Check(!switches[0].Checked && switches[1].Checked && automaticChanges == 0 && startupChanges == 0,
         "Render must not dispatch changes");
     Draw(home,Path.Combine(args[0],"home-offline.png"));
     var brand = home.Controls.OfType<Label>().Single(label => label.Text == home.Text);
     Check(brand.Width >= TextRenderer.MeasureText(brand.Text, brand.Font).Width, "Full app name fits on one line");
     Check(uninstall.Visible && uninstall.Left == group.Left && uninstall.Width == group.Width &&
           uninstall.Top > group.Bottom && home.ClientSize.Height > uninstall.Bottom, "Uninstall below both toggles");
     uninstall.PerformClick();
     switches[0].Checked = true;
     switches[1].Checked = false;
     Check(uninstallRequests == 1 && automaticChanges == 1 && startupChanges == 1, "Actions dispatch in the home window");
     int normalTop = uninstall.Top;
     Font captionFont = uninstall.Font;
     using (var enlarged = new Font(captionFont.FontFamily, captionFont.Size * 2, captionFont.Style)) {
       uninstall.Font = enlarged;
       const string longError = "模拟错误：暂时无法读取校园网登录信息，请检查当前配置后重试。";
       home.Render(new CampusStatus("等待校园 Wi-Fi"), wifi, false, true, false, longError);
       var error = home.Controls.OfType<Label>().Single(label => label.Text == longError);
       Check(uninstall.Top > normalTop && uninstall.Top > error.Bottom && uninstall.Bottom < home.ClientSize.Height,
           "A long error and larger system text leave the uninstall label fully visible");
       Check(uninstall.Height > TextRenderer.MeasureText(uninstall.Text, uninstall.Font).Height,
           "The footer has space above and below larger Chinese text");
       Draw(home, Path.Combine(args[0], "home-large-caption.png"));
       uninstall.Font = captionFont;
     }
     home.Render(CampusStatus.Online(380, null),wifi,true,true,false,null);
     Draw(home,Path.Combine(args[0],"home-weak.png"));
     home.Render(CampusStatus.Online(68, 72),wifi,true,true,false,null);
     Check(card.AccessibleName == "连接良好 Campus Wi-Fi 70 ms", "Accessible connection summary");
     Draw(home,Path.Combine(args[0],"home-good.png"));
     var longWifi = new WiFiSnapshot { Name="Campus-Network-For-Visitors-2026", Key="demo", Address=IPAddress.Loopback };
     home.Render(CampusStatus.Online(68,72),longWifi,true,true,false,null);
     Draw(home,Path.Combine(args[0],"home-long.png"));
     home.Render(new CampusStatus("校园网已登录，正在复测","外网暂不可达"),wifi,true,true,false,null);
     Check(!card.AccessibleName.Contains("ms"), "No stale latency");
     Draw(home,Path.Combine(args[0],"home-unreachable.png"));
     foreach (string name in new[] { "offline", "weak", "good" })
       using (var icon = Theme.Icon(name)) Check(icon.Width > 0, "Tray icon " + name);
   }
   using(var add=new ProfileEditor(wifi,null,new SavedNetwork[0])) {
     Draw(add,Path.Combine(args[0],"plus-add.png"));
     Check(!add.Controls.OfType<ComboBox>().Single().Visible, "No selector for one network");
   }
   var none=new WiFiSnapshot { Issue=WiFi.AccessRequired };
   var profile=new SavedNetwork { SsidKey="test", Name="Saved campus", Portal="https://example.invalid", Recipe=new Recipe() };
   profile.Recipe.Fields.Add(new LoginField { Id="account", Label="校园网账号" });
   profile.Recipe.Fields.Add(new LoginField { Id="password", Label="密码", Secret=true });
   profile.Recipe.Fields.Add(new LoginField { Id="service", Label="运营商", Choices={ {"default", "校园网"} } });
   using (var current = new ProfileEditor(wifi, profile, new SavedNetwork[0])) {
     Draw(current,Path.Combine(args[0],"current-edit.png"));
     var inputs = Descendants(current).OfType<TextBox>().ToArray();
     Check(inputs.Length == 2 && inputs.Single(box => box.UseSystemPasswordChar).AccessibleName == "密码",
         "Password stays masked and labelled");
     Check(inputs.All(box => box.Width > 100 && box.Height > 0 && box.Parent.Height >= box.Height),
         "Text fields must fit their frames");
     Check(!current.Controls.OfType<Button>().Single(x => x.Text == "保存并连接").Enabled, "Empty fields disable saving");
   }
   using (var multi = new ProfileEditor(wifi, null, new[] { profile })) {
     Draw(multi,Path.Combine(args[0],"plus-choose.png"));
     var selector = multi.Controls.OfType<ComboBox>().Single();
     var address = Descendants(multi).OfType<TextBox>().Single();
     selector.SelectedIndex = 1;
     selector.SelectedIndex = 0;
     Check(!address.IsDisposed && address.Visible && multi.SelectedProfile == null, "Returning to the address editor");
   }
   using(var offline=new ProfileEditor(none,null,new[]{profile})) {
     var selector=offline.Controls.OfType<ComboBox>().Single();
     Check(selector.Items.Count==2, "Offline dropdown lists saved network");
     Draw(offline,Path.Combine(args[0],"plus-permission.png"));
     selector.SelectedIndex=1;
     Check(offline.SelectedProfile==profile, "Offline existing editor selection");
     Draw(offline,Path.Combine(args[0],"plus-edit.png"));
   }
   for (int i = 4; i <= 8; i++) profile.Recipe.Fields.Add(new LoginField { Id="demo"+i, Label="附加选项 "+i });
   using (var many = new ProfileEditor(wifi, profile, new SavedNetwork[0])) {
     Draw(many,Path.Combine(args[0],"many-fields.png"));
     var area = many.Controls.OfType<Panel>().Single(control => control.AutoScroll);
     Check(area.VerticalScroll.Visible && area.Bottom < many.Controls.OfType<Button>().Min(x => x.Top),
         "Long forms scroll independently of the action buttons");
   }
   using (var editor = new ProfileEditor(none, profile, new[]{profile}))
   using (var deadline = new Timer { Interval = 1500 }) {
     editor.Shown += (sender, e) => {
       var delete = editor.Controls.OfType<Button>().Single(button => button.Text == "删除");
       editor.BeginInvoke((Action)(() => Click(delete)));
     };
     deadline.Tick += (sender, e) => editor.DialogResult = DialogResult.Cancel;
     deadline.Start();
     DialogResult result = editor.ShowDialog();
     Check(editor.RemoveRequested && result == DialogResult.OK && editor.SelectedProfile == profile,
         "Delete did not return the selected profile: " + result + ", requested=" + editor.RemoveRequested);
   }
   CheckUninstallerPath(args[0]);
   Console.WriteLine("UI checks passed: home actions, two toggles, three states, add, permission, direct delete and registered uninstall path.");
 }
 static System.Collections.Generic.IEnumerable<Control> Descendants(Control parent) {
   foreach (Control child in parent.Controls) {
     yield return child;
     foreach (Control nested in Descendants(child)) yield return nested;
   }
 }
 static void Click(Control control) {
   typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
       .Invoke(control, new object[] { EventArgs.Empty });
 }
 static void CheckUninstallerPath(string root) {
   var folder = Path.GetFullPath(Path.Combine(root, "uninstaller-path"));
   Directory.CreateDirectory(folder);
   var executable = Path.Combine(folder, "LightLink.exe");
   var uninstaller = Path.Combine(folder, "Uninstall.exe");
   File.WriteAllBytes(uninstaller, new byte[0]);
   var command = "\"" + uninstaller + "\"";
   Check(Uninstall.ResolveRegistered(executable, command) == uninstaller, "Match exact registered install");
   Reject(Path.Combine(folder, "CampusRelink.exe"), command);
   Reject(executable, command + " /anything");
   Reject(executable, null);
 }
 static void Reject(string executable, string command) {
   try {
     Uninstall.ResolveRegistered(executable, command);
   } catch (SafeError) {
     return;
   }
   throw new Exception("Unexpected uninstaller registration accepted");
 }
}
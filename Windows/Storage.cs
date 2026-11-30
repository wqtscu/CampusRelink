using System;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LightLink {
    static class Storage {
        static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightLink");
        static readonly string Folder = Path.Combine(Root, "Campus");
        static readonly string FilePath = Path.Combine(Folder, "networks.bin");
        static readonly string Legacy = Path.Combine(Root, "Data", "networks.bin");
        public static string Issue { get; private set; }
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartupName = "LightLinkCampus";

        public static AppData Load() {
            string path = File.Exists(FilePath) ? FilePath : Legacy;
            if (!File.Exists(path)) return new AppData();
            try {
                var app = Json.Read<AppData>(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
                if (app.Schema != 2 || app.Networks == null) throw new IOException();
                return app;
            } catch {
                Issue = "无法读取校园网登录信息";
                return new AppData { Enabled = false };
            }
        }

        public static void Save(AppData app) {
            if (Issue != null) throw new SafeError(Issue);
            Directory.CreateDirectory(Folder);
            string temporary = FilePath + ".tmp";
            byte[] plaintext = Json.Bytes(app);
            byte[] encrypted;
            try { encrypted = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser); }
            finally { Array.Clear(plaintext, 0, plaintext.Length); }
            try {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    stream.Write(encrypted, 0, encrypted.Length);
                    stream.Flush(true);
                }
                if (File.Exists(FilePath)) File.Replace(temporary, FilePath, null);
                else File.Move(temporary, FilePath);
            } finally {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        static string StartupCommand { get { return "\"" + Application.ExecutablePath + "\" --background"; } }
        public static bool StartsAtLogin {
            get {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) {
                    return string.Equals(key?.GetValue(StartupName) as string, StartupCommand, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        public static void SetStartup(bool enabled) {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey)) {
                if (enabled) {
                    if (StartupCommand.Length > 260) throw new SafeError("程序路径过长，请移到较短的目录");
                    key.SetValue(StartupName, StartupCommand);
                } else {
                    key.DeleteValue(StartupName, false);
                }
            }
        }
    }
}

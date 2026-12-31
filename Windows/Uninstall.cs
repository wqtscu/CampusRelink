using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LightLink {
    static class Uninstall {
        const string Registration = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LightLink";
        const int CancelId = 2, UninstallId = 100;
        const uint AllowDialogCancellation = 0x0008, PositionRelativeToWindow = 0x1000;

        // The installer's helper may run while another copy of the app is open.
        // Only the app launched from this executable can receive the exit request.
        internal static string ExitSignalName {
            get {
                string path = Path.GetFullPath(Application.ExecutablePath).ToUpperInvariant();
                using (var hash = SHA256.Create())
                    return @"Local\GinkgoLink-Uninstall-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path)));
            }
        }

        internal static void RequestExit() {
            try {
                using (var signal = EventWaitHandle.OpenExisting(ExitSignalName)) signal.Set();
            } catch (WaitHandleCannotBeOpenedException) { /* Already closed. */ }
        }

        internal static string ResolveRegistered(string executable, string registeredCommand) {
            string directory = Path.GetDirectoryName(Path.GetFullPath(executable));
            string uninstaller = Path.Combine(directory, "Uninstall.exe");
            if (!string.Equals(Path.GetFileName(executable), "LightLink.exe", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(registeredCommand, "\"" + uninstaller + "\"", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(uninstaller))
                throw new SafeError("此副本没有对应的卸载程序。安装版可从 Windows 设置中卸载。");
            return uninstaller;
        }

        internal static void StartRegistered(string executable) {
            string command;
            using (var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry32))
            using (var key = user.OpenSubKey(Registration))
                command = key?.GetValue("UninstallString") as string;
            string uninstaller = ResolveRegistered(executable, command);
            // The native warning has already confirmed this exact installation.
            using (Process.Start(new ProcessStartInfo(uninstaller, "/FROMAPP") {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(uninstaller)
            })) { }
        }

        // commctrl.h packs TASKDIALOGCONFIG and TASKDIALOG_BUTTON on one-byte boundaries.
        [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
        struct Buttons {
            public int FirstId;
            public string FirstText;
            public int SecondId;
            public string SecondText;
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
        struct DialogConfig {
            public uint Size;
            public IntPtr Parent, Instance;
            public uint Flags, CommonButtons;
            public string Title;
            public IntPtr MainIcon;
            public string Instruction, Content;
            public uint ButtonCount;
            public IntPtr Buttons;
            public int DefaultButton;
            public uint RadioButtonCount;
            public IntPtr RadioButtons;
            public int DefaultRadioButton;
            public IntPtr Verification, ExpandedInfo, ExpandedLabel, CollapsedLabel;
            public IntPtr FooterIcon, Footer, Callback, CallbackData;
            public uint Width;
        }
        [DllImport("comctl32.dll", ExactSpelling = true, PreserveSig = false)]
        static extern void TaskDialogIndirect(ref DialogConfig config, out int button, IntPtr radio, IntPtr verification);

        internal static bool Confirm(IWin32Window owner) {
            var buttons = new Buttons { FirstId = UninstallId, FirstText = "卸载", SecondId = CancelId, SecondText = "取消" };
            IntPtr memory = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Buttons)));
            try {
                Marshal.StructureToPtr(buttons, memory, false);
                var config = new DialogConfig {
                    Size = (uint)Marshal.SizeOf(typeof(DialogConfig)), Parent = owner.Handle,
                    Flags = AllowDialogCancellation | PositionRelativeToWindow, Title = "校园续连",
                    MainIcon = new IntPtr(0xffff), // TD_WARNING_ICON
                    Instruction = "卸载校园续连？",
                    Content = "将取消登录时启动，退出校园续连并移除应用及其快捷方式。校园网配置和登录信息会保留。",
                    ButtonCount = 2, Buttons = memory, DefaultButton = CancelId
                };
                TaskDialogIndirect(ref config, out int clicked, IntPtr.Zero, IntPtr.Zero);
                return clicked == UninstallId;
            } finally {
                Marshal.DestroyStructure(memory, typeof(Buttons));
                Marshal.FreeHGlobal(memory);
            }
        }
    }
}

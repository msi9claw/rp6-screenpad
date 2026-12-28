using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class DesktopIntegration {
    public const string Version = "0.4.0";
    public const string Releases = "https://github.com/msi9claw/rp6-screenpad/releases/latest";
    public static string StartupLink {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "RP6 ScreenPad.lnk"); }
    }
    public static string DefaultInstallDirectory() {
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\RP6ScreenPad")) {
            string saved = key == null ? null : key.GetValue("InstallDirectory") as string;
            if (!String.IsNullOrEmpty(saved) && Path.IsPathRooted(saved) && File.Exists(Path.Combine(saved, "RP6ScreenPad.exe"))) return saved;
        }
        // Upgrade the old ZIP installation in place when its startup shortcut exists.
        if (File.Exists(StartupLink)) {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            object link = null;
            try {
                link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { StartupLink });
                string exe = (string)Get(link, "TargetPath");
                if (!String.Equals(Path.GetFileName(exe), "RP6ScreenPad.exe", StringComparison.OrdinalIgnoreCase)) {
                    var match = Regex.Match((string)Get(link, "Arguments"), "\"([^\"]+RP6Pad\\.exe)\"", RegexOptions.IgnoreCase);
                    exe = match.Success ? match.Groups[1].Value : null;
                }
                if (!String.IsNullOrEmpty(exe) && Path.IsPathRooted(exe) && File.Exists(exe)) return Path.GetDirectoryName(exe);
            } finally {
                if (link != null) Marshal.FinalReleaseComObject(link);
                Marshal.FinalReleaseComObject(shell);
            }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "RP6ScreenPad");
    }
    public static void RememberInstallDirectory(string directory) {
        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\RP6ScreenPad")) key.SetValue("InstallDirectory", directory);
    }
    static object Get(object target, string name) {
        return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);
    }
    static void Set(object target, string name, object value) {
        target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new object[] { value });
    }
    public static void Shortcut(string path, string exe) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        object link = null;
        try {
            link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
            Set(link, "TargetPath", exe); Set(link, "Arguments", "");
            Set(link, "WorkingDirectory", Path.GetDirectoryName(exe));
            Set(link, "Description", "RP6 ScreenPad — 시작을 누를 때만 연결");
            link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        } finally {
            if (link != null) Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(shell);
        }
    }
    public static bool IsCurrentStartup(string exe) {
        if (!File.Exists(StartupLink)) return false;
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        object link = null;
        try {
            link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { StartupLink });
            return String.Equals((string)Get(link, "TargetPath"), exe, StringComparison.OrdinalIgnoreCase)
                && String.IsNullOrEmpty((string)Get(link, "Arguments"));
        } finally {
            if (link != null) Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(shell);
        }
    }
    public static void SetStartup(bool enabled, string exe) {
        if (enabled) Shortcut(StartupLink, exe);
        else if (File.Exists(StartupLink)) File.Delete(StartupLink);
    }
}

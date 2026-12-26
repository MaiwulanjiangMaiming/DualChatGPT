using System;
using System.IO;
using System.Diagnostics;
using System.Management;
using System.Threading;
using System.Drawing;
using System.Security.Principal;
using Microsoft.Win32;

internal sealed class DesktopClient
{
    internal string Root, Executable, VersionName;
    internal static string Home { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }
    internal static string Profile { get { return Path.Combine(Home, ".dualchatgpt"); } }
    internal static string Desktop { get { return Path.Combine(Profile, "desktop"); } }
    internal static string Codex { get { return Path.Combine(Profile, "codex"); } }
    internal static string SourceCodex { get { return Path.Combine(Home, ".codex"); } }

    private const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    private const string Packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    internal static DesktopClient Detect()
    {
        // The package-specific execution alias survives Microsoft Store updates.
        string alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Microsoft\WindowsApps", Family, "chatgpt-desktop.exe");
        bool aliased = File.Exists(alias);

        // Some installations have execution aliases disabled.
        string selected = null, location = null;
        Version latest = new Version();
        using (RegistryKey packages = Registry.CurrentUser.OpenSubKey(Packages))
        {
            if (packages != null)
            {
                foreach (string name in packages.GetSubKeyNames())
                {
                    string[] parts = name.Split('_');
                    Version version;
                    if (parts.Length != 5 || parts[0] + "_" + parts[4] != Family ||
                        !Version.TryParse(parts[1], out version) || version < latest) continue;
                    using (RegistryKey key = packages.OpenSubKey(name))
                    {
                        string root = key == null ? null : key.GetValue("PackageRootFolder") as string;
                        if (String.IsNullOrEmpty(root)) continue;
                        string exe = Path.Combine(root, "app", "ChatGPT.exe");
                        if (!File.Exists(exe)) continue;
                        selected = exe;
                        location = root;
                        latest = version;
                    }
                }
            }
        }
        if (selected == null && !aliased) return null;
        return new DesktopClient { Root = location, Executable = aliased ? alias : selected,
            VersionName = location == null ? "已安装（版本未知）" : latest.ToString() };
    }

    internal static DesktopClient Require()
    {
        var client = Detect();
        if (client == null) throw new FileNotFoundException("未找到带 Codex 的 ChatGPT 桌面版。请先安装或更新官方应用，再打开一次。");
        return client;
    }

    internal Bitmap OfficialArt()
    {
        if (Root == null) throw new InvalidOperationException("暂时无法定位官方图标，请检查应用是否已正确安装。");
        bool light = Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1)) != 0;
        string file = Path.Combine(Root, "assets", "Square44x44Logo.targetsize-256_altform-" + (light ? "lightunplated" : "unplated") + ".png");
        if (File.Exists(file)) return Theme.Import(file);
        using (var icon = Icon.ExtractAssociatedIcon(Path.Combine(Root, "app", "ChatGPT.exe")))
        {
            if (icon == null) throw new InvalidOperationException("未找到官方应用的图标。");
            return icon.ToBitmap();
        }
    }

    internal static bool IsSecondary(string command, string desktop)
    {
        if (String.IsNullOrEmpty(command) || command.IndexOf("--type=", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        string clean = " " + command.Replace("\"", "") + " ";
        return clean.IndexOf(" --user-data-dir=" + desktop + " ", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    internal static Process Existing(string desktop)
    {
        int session;
        using (var current = Process.GetCurrentProcess()) session = current.SessionId;
        using (var query = new ManagementObjectSearcher("SELECT ProcessId,CommandLine FROM Win32_Process " +
            "WHERE Name='ChatGPT.exe' AND SessionId=" + session))
        using (var rows = query.Get())
        {
            bool unknown = false;
            foreach (ManagementObject row in rows)
            using (row)
            {
                if (row["CommandLine"] == null) { unknown = true; continue; }
                if (!IsSecondary(row["CommandLine"] as string, desktop)) continue;
                try { return Process.GetProcessById(Convert.ToInt32(row["ProcessId"])); }
                catch (ArgumentException) { }
            }
            if (unknown) throw new InvalidOperationException("无法确认副号的运行状态，请用与 ChatGPT 相同的 Windows 用户和权限打开管理器。");
        }
        return null;
    }

    internal static bool Running()
    {
        using (Process p = Existing(Desktop)) return p != null && !p.HasExited;
    }

    internal static void RequireClosed()
    {
        if (Running()) throw new InvalidOperationException("请先保存工作，完全退出副号后再操作。主号可以保持运行。");
    }

    // Both the portable and installed launchers cooperate with this lock.
    // The watcher does not keep it after handing off to the client.
    internal sealed class Guard : IDisposable
    {
        private readonly Mutex gate;
        internal Guard()
        {
            string sid;
            using (var identity = WindowsIdentity.GetCurrent()) sid = identity.User.Value;
            gate = new Mutex(false, @"Global\DualChatGPT.Profile." + sid);
            try
            {
                if (!gate.WaitOne(0)) { gate.Dispose(); throw new IOException("副号正在启动或处理数据。请稍后再试。"); }
            }
            catch (AbandonedMutexException) { }
        }
        public void Dispose() { gate.ReleaseMutex(); gate.Dispose(); }
    }
}

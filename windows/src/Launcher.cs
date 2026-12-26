using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyCompany("Dual launchers")]
[assembly: AssemblyVersion("3.0.0.0")]

// Each executable links this entry point with exactly one client implementation.
internal static partial class Launcher
{
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

    [STAThread]
    private static int Main(string[] args)
    {
        SetProcessDPIAware();
        bool check = args.Length == 1 && args[0] == "--check";
        bool restore = args.Length == 1 && args[0] == "--restore";
        try
        {
            bool resume = args.Length == 1 && args[0] == "--resume";
            if (!check && !restore && !resume && args.Length != 0)
                throw new ArgumentException("请直接双击启动，或使用 --check 检查安装。");

            if (restore || check)
            {
                var info = new StringBuilder();
                foreach (Process p in Process.GetProcessesByName(ClientName))
                using (p)
                {
                    try
                    {
                        if (restore)
                        {
                            if (Taskbar.Watching(Title, p.Id, false))
                            {
                                Remember(p);
                                Taskbar.Watching(Title, p.Id, true);
                            }
                        }
                        else if (p.MainWindowHandle != IntPtr.Zero || Taskbar.Watching(Title, p.Id, false))
                            info.AppendLine(Taskbar.Describe(Title, p.Id));
                    }
                    catch (InvalidOperationException) { }
                }
                if (restore) return Report("已通知图标助手恢复原窗口属性。", 0);
                ProcessStartInfo test = Prepare();
                return Report("程序路径  " + test.FileName + Environment.NewLine + Describe(test) +
                    Environment.NewLine + "主题  " + Theme.CurrentKey(Title) + Environment.NewLine + info, 0);
            }
            Process target;
            using (var gate = new DesktopClient.Guard()) target = resume ? Previous() : Launch(Prepare());
            using (target)
                if (target != null && !target.HasExited)
                {
                    Remember(target);
                    Taskbar.Track(Title, target, () => Theme.IconPath(Title));
                }
            return 0;
        }
        catch (Exception error)
        {
            if (check || restore) return Report(error.Message, 1);
            MessageBox.Show(error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    // Remember exactly the process created for the secondary window. A PID by
    // itself can be recycled, so also match the creation time and login session.
    private static string Marker()
    {
        using (var p = Process.GetCurrentProcess())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DualLaunchers", Title, "client-" + p.SessionId + ".txt");
    }

    private static void Remember(Process target)
    {
        string file = Marker();
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, target.Id + " " + target.StartTime.ToFileTimeUtc());
    }

    private static Process Previous()
    {
        string file = Marker();
        if (!File.Exists(file)) return null;
        string[] saved = File.ReadAllText(file).Split(' ');
        int pid;
        long created;
        if (saved.Length != 2 || !Int32.TryParse(saved[0], out pid) ||
            !Int64.TryParse(saved[1], out created)) return null;
        Process found;
        try { found = Process.GetProcessById(pid); }
        catch (ArgumentException) { return null; }
        using (var current = Process.GetCurrentProcess())
        {
            if (found.SessionId == current.SessionId &&
                String.Equals(found.ProcessName, ClientName, StringComparison.OrdinalIgnoreCase) &&
                found.StartTime.ToFileTimeUtc() == created) return found;
        }
        found.Dispose();
        return null;
    }

    // For a Windows GUI executable, pipe --check into Out-String in PowerShell.
    private static int Report(string message, int code)
    {
        using (var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)))
            writer.WriteLine(message);
        return code;
    }

    private static Process StartClient(ProcessStartInfo start)
    {
        Process process = Process.Start(start);
        if (process == null) throw new InvalidOperationException("未能启动客户端。请先手动打开一次官方应用。");
        return process;
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle("DualChatGPT")]
[assembly: AssemblyDescription("ChatGPT 和 Codex 的独立配置启动器")]

internal static partial class Launcher
{
    private const string Title = "DualChatGPT";
    private const string ClientName = "ChatGPT";
    private static ProcessStartInfo Prepare()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (String.IsNullOrEmpty(home)) throw new DirectoryNotFoundException("找不到当前 Windows 用户的个人文件夹。");
        return CreateProfileStart(DesktopClient.Require().Executable, home);
    }

    internal static ProcessStartInfo CreateProfileStart(string exe, string home)
    {
        string profile = Path.Combine(home, ".dualchatgpt");
        string desktop = Path.Combine(profile, "desktop");
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = home,
            UseShellExecute = false,
            Arguments = "--user-data-dir=\"" + desktop + "\""
        };
        // Keep inherited credentials, server overrides and pending links out of
        // the second client. Only the new process gets these environment changes.
        var env = start.EnvironmentVariables;
        foreach (string key in new[] {
            "CODEX_DESKTOP_RELAUNCH_OPEN_EVENTS", "CODEX_APP_SERVER_WS_URL", "CODEX_SQLITE_HOME",
            "CODEX_ACCESS_TOKEN", "CODEX_API_KEY", "OPENAI_API_KEY", "ELECTRON_RUN_AS_NODE",
            "CODEX_APP_SERVER_CHATGPT_BASE_URL", "CODEX_APP_SERVER_OPENAI_BASE_URL",
            "OPENAI_BASE_URL", "CODEX_CLI_PATH", "CODEX_APP_RUNTIME_CLI_PATH"
        }) env.Remove(key);
        env["CODEX_HOME"] = Path.Combine(profile, "codex");
        env["CODEX_ELECTRON_USER_DATA_PATH"] = desktop;
        return start;
    }

    private static string Describe(ProcessStartInfo start)
    {
        return "Codex  " + start.EnvironmentVariables["CODEX_HOME"] + Environment.NewLine +
            "Desktop  " + start.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"];
    }

    internal static bool IsSecondary(string command, string desktop)
    {
        return DesktopClient.IsSecondary(command, desktop);
    }

    private static Process Launch(ProcessStartInfo start)
    {
        Directory.CreateDirectory(start.EnvironmentVariables["CODEX_HOME"]);
        Directory.CreateDirectory(start.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"]);
        Process client = StartClient(start);
        if (!client.WaitForExit(1800)) return client;
        using (client)
        {
            // A second click can legitimately forward to an existing profile.
            if (client.ExitCode != 0)
                throw new InvalidOperationException("ChatGPT 启动失败，退出码 " + client.ExitCode +
                    "。请检查官方应用能否正常启动。");
        }
        // A forwarded activation must not accidentally retag the primary client.
        return DesktopClient.Existing(start.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"]);
    }
}

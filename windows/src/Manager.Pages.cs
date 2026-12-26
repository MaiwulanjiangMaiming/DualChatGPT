using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;

internal sealed partial class Manager
{
    private Label officialVersion, installedVersion, launcherState, location, installHint;
    private Label archiveCount, dataHint;
    private Choice install, remove, create, restore, browse, reveal;
    private ComboBox picker;
    private string[] archivePaths = new string[0];
    private string preferredBackup;
    private bool hasVersion;

    private void UpdateInstallAction()
    {
        install.Enabled = hasVersion && (!package.Installed || alive == false);
    }

    private void SoftCard(int top, int height)
    {
        host.Paint += delegate(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            RoundBox(e.Graphics, new Rectangle(Px(28), Px(top), Px(704), Px(height)), Px(13), Surface, null);
        };
    }

    private Label Field(string title, int y)
    {
        Caption(title, 47, y, 161, 34, 14, false).BackColor = Surface;
        var label = Caption("—", 211, y, 502, 34, 14, true);
        label.TextAlign = ContentAlignment.MiddleRight;
        label.BackColor = Surface;
        return label;
    }

    private void BuildOverview()
    {
        Caption("本机版本", 28, 11, 370, 32, 17, true);
        ButtonAt("检查更新", 618, 8, 114, 36, Style.Link, delegate {
            RefreshPackage();
            RefreshStatus(false);
            Tell("已于 " + DateTime.Now.ToString("HH:mm:ss") + " 重新检查本机版本。");
        });
        SoftCard(54, 193);
        officialVersion = Field("官方 ChatGPT", 66);
        installedVersion = Field("上次安装对应版本", 110);
        launcherState = Field("副号启动器", 154);
        location = Field("安装位置", 198);
        installHint = Caption("", 30, 254, 697, 73, 14, false);
        ButtonAt("选择图标", 468, 343, 124, 43, Style.Normal, () => ShowPage(Page.Icons));
        install = ButtonAt("安装副号入口", 602, 343, 130, 43, Style.Primary, Install);
    }

    private void RefreshPackage()
    {
        client = DesktopClient.Detect();
        bool installed = package.Installed;
        bool repair = installed && package.NeedsRepair;
        Version version;
        hasVersion = client != null && Version.TryParse(client.VersionName, out version);
        bool update = installed && hasVersion && (client.VersionName != package.InstalledVersion || repair);
        activePath = installed && !repair ? package.LauncherPath : File.Exists(portable) ? portable : null;
        mode = update ? "可更新" : repair ? "需要修复" : installed ? "已安装" : activePath == null ? "待安装" : "便携模式";
        string name = client == null ? "未安装" : client.VersionName;
        subtitle.Text = mode + "   ·   ChatGPT  " + name;
        officialVersion.Text = name;
        tips.SetToolTip(officialVersion, client == null ? "" : client.Root ?? client.Executable);
        installedVersion.Text = installed ? package.InstalledVersion : "尚未安装到开始菜单";
        launcherState.Text = "v" + typeof(Manager).Assembly.GetName().Version.ToString(3) + "   ·   " + mode;
        location.Text = Path.GetDirectoryName(package.LauncherPath).Replace(Local(""), "%LOCALAPPDATA%");
        tips.SetToolTip(location, package.LauncherPath);
        install.Text = !installed ? "安装副号入口" : update ? "更新副号入口" : "重新安装";
        UpdateInstallAction();
        installHint.Text = !hasVersion ? "未能获取官方版本。请先安装 Microsoft Store 的 ChatGPT 桌面应用，并打开一次。" :
            update ? "本机客户端或启动器已经变化。更新会重新部署启动入口，保留副号的主题和本地数据。" :
            installed ? "开始菜单已添加 DualChatGPT。主号和副号共用官方应用，登录数据和 Codex 设置分别保存。" :
            "安装后可从开始菜单打开 DualChatGPT。主号和副号共用官方应用，数据分开保存。" +
            (activePath == null ? "" : "\r\n也可直接使用右上角按钮，通过同目录下的便携启动器打开副号。");
        remove.Enabled = installed && alive == false;
        open.Enabled = !busy && client != null && activePath != null;
    }

    private void Install()
    {
        if (dirty && !ConfirmChanges(true, true)) return;
        if (package.Installed && !Confirm("将替换已安装的副号启动器和开始菜单入口。账号和本地数据保持不变。继续吗？", install.Text)) return;
        Work("正在写入并校验副号启动器…", delegate {
            using (var guard = new DesktopClient.Guard())
            {
                if (package.Installed) DesktopClient.RequireClosed();
                package.Install(DesktopClient.Require().VersionName);
                return "副号入口已安装并校验。可从开始菜单打开 DualChatGPT。";
            }
        });
    }

    private void BuildStorage()
    {
        Caption("本机备份", 28, 10, 220, 32, 17, true);
        archiveCount = Caption("", 442, 10, 288, 32, 14, false);
        archiveCount.TextAlign = ContentAlignment.MiddleRight;
        SoftCard(54, 192);
        dataHint = Caption("备份未加密，包含副号登录数据、Codex 历史和桌面设置。项目源文件仍在原位置。", 46, 66, 665, 33, 14, false);
        dataHint.BackColor = Surface;
        reveal = ButtonAt("查看数据", 45, 110, 115, 39, Style.Normal, () => Reveal(DesktopClient.Profile));
        browse = ButtonAt("查看备份", 169, 110, 115, 39, Style.Normal, () => Reveal(archives));
        create = ButtonAt("创建备份", 585, 110, 128, 39, Style.Primary, CreateBackup);
        Caption("恢复至", 47, 178, 75, 40, 14, true).BackColor = Surface;
        picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = UiFont(15, false),
            IntegralHeight = true, MaxDropDownItems = 8, AccessibleName = "选择本机备份" };
        Place(picker, 122, 184, 441, 35);
        restore = ButtonAt("恢复…", 585, 178, 128, 39, Style.Normal, RestoreBackup);
        foreach (Choice action in new[] { reveal, browse, create, restore }) action.BackColor = Surface;
        Caption("卸载副号入口", 28, 274, 370, 32, 17, true);
        Caption("仅移除安装的启动器和开始菜单快捷方式。\r\n官方应用、便携版、副号数据、主题和备份都会保留。", 29, 312, 540, 65, 14, false);
        remove = ButtonAt("卸载入口…", 602, 323, 130, 43, Style.Danger, Uninstall);
    }

    private static void Reveal(string path)
    {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("目录尚未创建。");
        using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
    }

    private static string BackupName(string path)
    {
        string name = Path.GetFileName(path);
        return name.Substring(0, 19).Replace('.', ':') + "   ·   " + name.Substring(name.Length - 8);
    }

    private void LoadBackups()
    {
        string selected = preferredBackup;
        if (selected == null && picker.SelectedIndex >= 0 && picker.SelectedIndex < archivePaths.Length)
            selected = archivePaths[picker.SelectedIndex];
        preferredBackup = null;
        var paths = backups.List().ToArray();
        if (!paths.SequenceEqual(archivePaths) || picker.Items.Count == 0)
        {
            picker.BeginUpdate();
            try
            {
                archivePaths = paths;
                picker.Items.Clear();
                if (paths.Length == 0) picker.Items.Add("暂无备份");
                foreach (string path in paths) picker.Items.Add(BackupName(path));
            }
            finally { picker.EndUpdate(); }
        }
        picker.SelectedIndex = Math.Max(0, Array.IndexOf(paths, selected));
        archiveCount.Text = "共 " + paths.Length + " 份备份";
        UpdateDataActions();
    }

    private void UpdateDataActions()
    {
        bool closed = alive == false;
        reveal.Enabled = Directory.Exists(DesktopClient.Profile);
        browse.Enabled = Directory.Exists(archives);
        picker.Enabled = archivePaths.Length > 0;
        restore.Enabled = closed && picker.Enabled;
        create.Enabled = closed && reveal.Enabled;
        remove.Enabled = closed && package.Installed;
    }

    private void CreateBackup()
    {
        Work("正在复制并校验副号数据，请勿打开副号…", delegate {
            using (var guard = new DesktopClient.Guard())
            {
                preferredBackup = backups.Create();
                return "已创建并选中备份 " + BackupName(preferredBackup);
            }
        });
    }

    private void RestoreBackup()
    {
        if (picker.SelectedIndex < 0 || picker.SelectedIndex >= archivePaths.Length) return;
        string chosen = archivePaths[picker.SelectedIndex];
        if (!Confirm("即将恢复副号备份 " + BackupName(chosen) +
            "。\r\n\r\n现有副号数据将先自动备份，再由所选备份替换。确认继续吗？", "备份当前数据并恢复")) return;
        Work("正在校验备份并恢复副号数据…", delegate {
            using (var guard = new DesktopClient.Guard())
            {
                string safety = backups.Restore(chosen);
                return String.IsNullOrEmpty(safety) ? "已恢复副号数据。" : "已恢复。原数据已备份至 " + BackupName(safety);
            }
        });
    }

    private void Uninstall()
    {
        if (!Confirm("确认移除安装的 DualChatGPT 启动器和开始菜单快捷方式？\r\n\r\n这不会卸载官方 ChatGPT，也不会删除副号数据、便携版、主题或备份。", "卸载副号入口")) return;
        Work("正在检查安装记录并移除副号入口…", delegate {
            using (var guard = new DesktopClient.Guard())
            {
                DesktopClient.RequireClosed();
                package.Uninstall();
                return "已移除副号入口。账号数据、本机备份和便携版已保留。";
            }
        });
    }
}

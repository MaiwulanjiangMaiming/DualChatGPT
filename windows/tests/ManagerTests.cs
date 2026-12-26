using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Net;
using System.Text;
#if !ISOLATED_TEST
#error Compile the test runner with ISOLATED_TEST to keep theme changes inside the fixture directory.
#endif
using System.Windows.Forms;

internal static class ManagerTests
{
    [STAThread]
    private static int Main(string[] args)
    {
        string root = Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures")).FullName;
        try
        {
            Manager.CheckPages(root, args.Length > 0 ? args[0] : null);
            Console.WriteLine("PASS  Four pages, ICNS import, theme save/reload, monochrome tint, selection and running-state controls");
            System.Threading.Tasks.Task.Run(() => InstallationTests.Run(root)).GetAwaiter().GetResult();
            Console.WriteLine("PASS  Install, repair, rollback and uninstall with isolated Start menu");
            ProjectSyncTests.Run(root);
            Console.WriteLine("PASS  Selective local/remote projects, categories, conflicts, repeated merges and transactions");
            ProfileBackupsTests.Run(root);
            Console.WriteLine("PASS  Backup, verification, long paths, restore and rollback");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(root, true); }
    }
}

internal sealed partial class Manager
{
    private static void AssertUI(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    // Test a hidden form directly. Never run its Shown handler or invoke a save action.
    internal static void CheckPages(string root, string output)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        CheckImages(root);
        // The test runner has its own program folder and an empty, temporary theme folder.
        string portablePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DualChatGPT.exe");
        using (var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("DualChatGPT.launcher.exe"))
        using (var file = File.Open(portablePath, FileMode.CreateNew, FileAccess.Write))
            embedded.CopyTo(file);
        try
        {
            using (var ui = new Manager()) ui.CheckPageActions(output);
        }
        finally { File.Delete(portablePath); }
    }

    private static void CheckImages(string root)
    {
        string path = Path.Combine(root, "logo.icns");
        using (var art = Theme.Load(Product, "red"))
        using (var png = new MemoryStream())
        {
            art.Save(png, ImageFormat.Png);
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(Encoding.ASCII.GetBytes("icns"));
                writer.Write(IPAddress.HostToNetworkOrder((int)png.Length + 16));
                writer.Write(Encoding.ASCII.GetBytes("ic10"));
                writer.Write(IPAddress.HostToNetworkOrder((int)png.Length + 8));
                writer.Write(png.ToArray());
            }
            using (var icon = Theme.Import(path)) AssertUI(icon.Size == art.Size, "ICNS import");
            Theme.Save(Product, "red", art);
        }
        using (var glyph = new Bitmap(32,32))
        {
            using (var g = Graphics.FromImage(glyph)) g.FillEllipse(Brushes.White, 4, 4, 24, 24);
            using (var painted = Theme.Tint(glyph, Color.Coral))
            {
                AssertUI(painted.GetPixel(16, 16).ToArgb() == Color.Coral.ToArgb(), "Monochrome glyph tint");
                AssertUI(painted.GetPixel(0, 0).A == 0 && LightGlyph(glyph), "Glyph transparency and contrast");
            }
        }
    }

    private void CheckPageActions(string output)
    {
        RefreshPackage();
        AssertUI(activePath != null && File.Exists(activePath), "Launcher detection");
        alive = true;
        UpdateActivity();
        AssertUI(!create.Enabled && !restore.Enabled && !remove.Enabled && !sync.Enabled, "Live account protection");
        alive = false;
        UpdateActivity();
        var rows = new List<ProjectEntry> {
            new ProjectEntry { Id = "one", Kind = kinds[0], Name = "桌面工具", Detail = @"D:\Projects\Tools" },
            new ProjectEntry { Id = "two", Kind = kinds[0], Name = "示例网站", Detail = @"D:\Projects\Site" },
            new ProjectEntry { Id = "three", Kind = kinds[1], Name = "示例服务", Detail = "dev  ·  /srv/demo" },
            new ProjectEntry { Id = "four", Kind = kinds[2], Name = "工作", Detail = "2 个项目" }
        };
        foreach (Page page in Enum.GetValues(typeof(Page)))
        {
            ShowPage(page);
            AssertUI(this.page == page && views[(int)page].Controls.Count > 0, "Page routing");
            if (page == Page.Icons)
            {
                SelectTheme(savedKey == "blue" ? "mint" : "blue");
                AssertUI(dirty && save.Enabled && undo.Enabled, "Theme preview");
            }
            if (page == Page.Projects)
            {
                IntPtr handle = projects.Handle;
                PopulateProjects(rows);
                SelectProjects(null, true);
                AssertUI(projects.CheckedItems.Count == 4, "Select all");
                SelectProjects(null, false);
                AssertUI(!clear.Enabled, "Clear all");
                SelectProjects(kinds[0], true);
                PopulateProjects(rows);
                AssertUI(projects.CheckedItems.Count == 2 && sync.Text.EndsWith("(2)"), "Group selection after refresh");
            }
            if (page == Page.Storage)
                AssertUI(picker.SelectedIndex >= 0 && picker.Items.Count > 0, "Backup picker has a label");
            if (output != null) RenderPage(Path.Combine(output, page + ".png"));
            if (page == Page.Icons)
            {
                string prior = Theme.IconPath(Product);
                if (client != null && client.Root != null) UseOfficial();
                LoadSaved();
                AssertUI(!dirty && !save.Enabled && Theme.IconPath(Product) == prior, "Preview reset");
                SelectTheme("blue");
                SaveChanges();
                string next = Theme.IconPath(Product);
                AssertUI(next != prior && File.Exists(next) && File.Exists(prior), "New taskbar icon is published atomically");
                SelectTheme("red");
                SaveChanges();
                AssertUI(Theme.IconPath(Product) == prior, "Theme can be switched back");
            }
        }
    }

    private void RenderPage(string path)
    {
        using (var sheet = new Bitmap(ClientSize.Width, ClientSize.Height))
        using (var g = Graphics.FromImage(sheet))
        {
            g.Clear(BackColor);
            OnPaint(new PaintEventArgs(g, ClientRectangle));
            foreach (Control c in Controls)
                if (!(c is Panel) && c != progress) DrawControl(g, c, Point.Empty);
            Panel panel = views[(int)page];
            using (var layer = new Bitmap(panel.Width, panel.Height))
            using (var canvas = Graphics.FromImage(layer))
            {
                canvas.Clear(panel.BackColor);
                var paint = typeof(Panel).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
                paint.Invoke(panel, new object[] { new PaintEventArgs(canvas, panel.ClientRectangle) });
                g.DrawImageUnscaled(layer, panel.Location);
            }
            foreach (Control c in panel.Controls)
                if (c != emptyList || projects.Items.Count == 0) DrawControl(g, c, panel.Location);
            sheet.Save(path, ImageFormat.Png);
        }
    }

    private static void DrawControl(Graphics g, Control control, Point offset)
    {
        using (var image = new Bitmap(control.Width, control.Height))
        {
            control.DrawToBitmap(image, new Rectangle(Point.Empty, control.Size));
            g.DrawImageUnscaled(image, offset.X + control.Left, offset.Y + control.Top);
        }
    }
}

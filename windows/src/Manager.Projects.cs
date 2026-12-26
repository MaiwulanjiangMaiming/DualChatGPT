using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;

internal sealed partial class Manager
{
    private readonly string[] kinds = { "本地项目", "远程项目", "分类" };
    private readonly Choice[] groups = new Choice[3];
    private ListView projects;
    private Label projectHint, emptyList;
    private Choice sync, clear, selectAll;
    private bool inventoryLoaded, populating;
    private sealed class Rows : ListView { public Rows() { DoubleBuffered = true; } }

    private void BuildProjects()
    {
        Caption("从主号合并到副号", 28, 9, 465, 32, 17, true);
        ButtonAt("刷新列表", 620, 7, 112, 36, Style.Link, ReadProjects);
        Caption("保留副号已有项目。远程项目需先连接对应主机，分类仅关联已存在或同时选中的项目。", 29, 43, 701, 31, 14, false);
        for (int i = 0; i < kinds.Length; ++i)
        {
            string kind = kinds[i];
            groups[i] = ButtonAt(kind, 28 + i * 172, 80, 164, 35, Style.Normal, () => SelectProjects(kind, true));
        }
        selectAll = ButtonAt("全选", 577, 80, 75, 35, Style.Link, () => SelectProjects(null, true));
        clear = ButtonAt("清空", 657, 80, 75, 35, Style.Link, () => SelectProjects(null, false));
        projects = new Rows { View = View.Details, HeaderStyle = ColumnHeaderStyle.None, ShowGroups = true,
            CheckBoxes = true, ShowItemToolTips = true, FullRowSelect = true, MultiSelect = false,
            BorderStyle = BorderStyle.None, Font = UiFont(14, false), AccessibleName = "项目与分类",
            ForeColor = Ink, HideSelection = false };
        projects.Columns.Add("项目", Px(245));
        projects.Columns.Add("位置", Px(415));
        projects.ItemChecked += delegate { if (!populating) UpdateSelection(); };
        Place(projects, 30, 126, 700, 177);
        emptyList = Caption("正在读取项目…", 30, 126, 700, 177, 14, false);
        emptyList.BackColor = Surface;
        emptyList.TextAlign = ContentAlignment.MiddleCenter;
        emptyList.BringToFront();
        projectHint = Caption("", 29, 316, 503, 72, 14, false);
        sync = ButtonAt("同步所选 (0)", 552, 343, 180, 43, Style.Primary, SyncProjects);
    }

    private void ReadProjects()
    {
        List<ProjectEntry> rows = null;
        if (!inventoryLoaded) emptyList.Text = "正在读取主号项目…";
        Work("正在只读加载主号项目…", delegate {
            rows = ProjectSync.List(DesktopClient.SourceCodex);
            return "共读取 " + rows.Count + " 个项目和分类。同步前将自动备份副号数据。";
        }, () => PopulateProjects(rows), delegate {
            inventoryLoaded = false;
            emptyList.Text = "暂时无法读取主号项目。请检查 Codex 是否已初始化，再点击「刷新列表」。";
            emptyList.Visible = true;
            foreach (Choice group in groups) group.Enabled = false;
        });
    }

    private void PopulateProjects(List<ProjectEntry> rows)
    {
        var selected = new HashSet<string>(projects.CheckedItems.Cast<ListViewItem>().Select(i => (string)i.Tag));
        projects.BeginUpdate();
        populating = true;
        try
        {
            projects.Items.Clear();
            projects.Groups.Clear();
            for (int i = 0; i < kinds.Length; ++i)
            {
                string kind = kinds[i];
                var matching = rows.Where(x => x.Kind == kind).ToArray();
                groups[i].Text = "全选" + kind + " (" + matching.Length + ")";
                groups[i].Enabled = matching.Length > 0;
                if (matching.Length == 0) continue;
                var group = new ListViewGroup(kind, kind + "  ·  " + matching.Length);
                projects.Groups.Add(group);
                foreach (var item in matching)
                {
                    var row = new ListViewItem(new[] { item.Name, item.Detail }, group) {
                        Tag = item.Id, Checked = selected.Contains(item.Id),
                        ToolTipText = item.Name + "\r\n" + item.Detail, UseItemStyleForSubItems = false
                    };
                    row.SubItems[1].ForeColor = Muted;
                    projects.Items.Add(row);
                }
            }
            inventoryLoaded = true;
            emptyList.Text = "主号暂无可同步的项目或分类。";
            emptyList.Visible = projects.Items.Count == 0;
        }
        finally { populating = false; projects.EndUpdate(); }
        UpdateSelection();
    }

    private void SelectProjects(string kind, bool value)
    {
        populating = true;
        try
        {
            foreach (ListViewItem row in projects.Items)
                if (kind == null || row.Group.Name == kind) row.Checked = value;
        }
        finally { populating = false; }
        UpdateSelection();
    }

    private static bool CanMerge()
    {
        return File.Exists(Path.Combine(DesktopClient.Codex, ".codex-global-state.sqlite")) &&
               File.Exists(Path.Combine(DesktopClient.Codex, "state_5.sqlite"));
    }

    private void UpdateSelection()
    {
        int count = projects.CheckedItems.Count;
        sync.Text = "同步所选 (" + count + ")";
        selectAll.Enabled = inventoryLoaded && projects.Items.Count > 0;
        clear.Enabled = inventoryLoaded && count > 0;
        bool ready = CanMerge();
        sync.Enabled = inventoryLoaded && ready && alive == false && count > 0;
        projectHint.Text = !ready ? "请先登录副号，在 Codex 中打开或创建项目，\r\n然后完全退出副号。" :
            alive != false ? "请确认副号已完全退出，再同步所选项目。" :
            "同步分类前，请在副号中创建一个分类。\r\n同步只合并侧栏信息，不复制项目源文件。";
    }

    private void SyncProjects()
    {
        string[] ids = projects.CheckedItems.Cast<ListViewItem>().Select(x => (string)x.Tag).ToArray();
        if (!inventoryLoaded || ids.Length == 0 || !CanMerge()) return;
        if (!Confirm("将主号所选的 " + ids.Length + " 项合并到副号，保留已有项目。\r\n\r\n将先在本机备份副号数据，备份中包含登录信息。确认继续吗？", "同步所选项目")) return;
        Work("正在备份并合并项目，请勿打开副号…", delegate {
            using (var guard = new DesktopClient.Guard())
            {
                DesktopClient.RequireClosed();
                string snapshot = backups.Create();
                DesktopClient.RequireClosed();
                try { return ProjectSync.Merge(DesktopClient.SourceCodex, DesktopClient.Codex, ids); }
                catch (Exception ex)
                {
                    throw new IOException(ex.Message + "\r\n同步前的备份为 " + Path.GetFileName(snapshot), ex);
                }
            }
        }, () => SelectProjects(null, false));
    }
}

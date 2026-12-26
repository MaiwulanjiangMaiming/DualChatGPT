using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using ProjectDb = ProjectSync.Database;
using JsonMap = System.Collections.Generic.Dictionary<string, object>;

internal static class ProjectSyncTests
{
    private const string Settings = ".codex-global-state.sqlite";
    private const string State = "state_5.sqlite";
    private const string Groups = "sidebar-custom-sections-v3";
    private const string Links = "app-server-project-id-by-legacy-project-id-by-host";
    private const string UnifiedOrder = "unified-sidebar-project-order-v1";
    private const string Assignments = "thread-project-assignments";
    private const string Membership = "thread-project-membership-host-ids";

    private static void Expect(bool ok, string message)
    {
        if (!ok) throw new Exception("Project sync: " + message);
    }

    private static void Refuse(Action run, string message)
    {
        try { run(); }
        catch (InvalidOperationException) { return; }
        catch (InvalidDataException) { return; }
        throw new Exception("Project sync accepted " + message);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string link, string existing, IntPtr security);

    private static void CheckHardLinks(string root, string src, string dst)
    {
        // Link only generated fixture files. The linked target looks like a
        // normal profile, but every write would also affect the other name.
        string peer = Directory.CreateDirectory(Path.Combine(root, "peer")).FullName;
        File.Copy(Path.Combine(dst, State), Path.Combine(src, State));
        foreach (string file in new[] { Settings, State, Settings + "-wal", State + "-shm", State + "-journal" })
        {
            string candidate = Directory.CreateDirectory(Path.Combine(peer, Path.GetRandomFileName())).FullName;
            foreach (string db in new[] { Settings, State })
                if (db != file) File.Copy(Path.Combine(dst, db), Path.Combine(candidate, db));
            string primary = Path.Combine(src, file == State ? State : Settings);
            byte[] before = File.ReadAllBytes(primary);
            string link = Path.Combine(candidate, file);
            if (!CreateHardLink(link, primary, IntPtr.Zero))
                throw new IOException("Cannot create test hard link: " + Marshal.GetLastWin32Error());
            try
            {
                bool refused = false;
                try { ProjectSync.Merge(src, candidate, new[] { "a" }); }
                catch (IOException error) { refused = error.Message.Contains("硬链接"); }
                Expect(refused, "should reject shared " + file);
                Expect(before.SequenceEqual(File.ReadAllBytes(primary)), "linked primary changed: " + file);
            }
            finally { File.Delete(link); }
        }
    }

    private static ProjectDb Create(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, name);
        using (File.Open(file, FileMode.CreateNew)) { }
        var db = new ProjectDb(file, false);
        try
        {
            if (name == Settings)
                db.Query("CREATE TABLE settings(scope TEXT NOT NULL,key TEXT NOT NULL,value TEXT NOT NULL," +
                    "PRIMARY KEY(scope,key)) WITHOUT ROWID");
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    private static object Local(string id, params string[] roots)
    {
        return new { id, name = "目录 ' " + id, rootPaths = roots, createdAt = 1700000000000L, updatedAt = 1700000001000L };
    }

    private static object Sections(string id, string name, string[] keys)
    {
        return new { workspace = new { sections = new[] {
            new { id, name, itemKeys = keys, appearance = new { color = "blue" } }
        } } };
    }

    private static void Seed(string src, string dst, string first, string second, string existing)
    {
        using (var db = Create(src, Settings))
        {
            db.Save("local-projects", new {
                a = Local("a", first, second),
                b = Local("b", existing.ToUpperInvariant().Replace('\\','/') + "/"),
                missing = Local("missing", Path.Combine(first, "absent")),
                ignored = Local("ignored", second)
            });
            db.Save("remote-projects", new[] {
                new { id = "r", hostId = "server", remotePath = "/src/文档/", name = "remote" },
                new { id = "offline", hostId = "other", remotePath = "/src", name = "offline" }
            });
            db.Save("project-order", new[] { "r", "a", "b" });
            db.Save("project-appearances", new { a = new { color = "blue" } });
            db.Save(Assignments, new {
                linked = new { projectId = "r" }, mismatch = new { projectId = "r" },
                occupied = new { projectId = "r" }, local = new { projectId = "a" }
            });
            db.Save(Membership, new { linked = "server", mismatch = "other", occupied = "server", local = "local" });
            db.Save(Groups, Sections("category", "开发 ' 🌐", new[] {
                "codex:project:a", "codex:project:b", "codex:project:r", "codex:project:ignored", "thread:private"
            }), "source");
            db.Save("unrelated", "must not be transferred");
        }
        using (var db = Create(dst, Settings))
        {
            db.Save("local-projects", new { a = Local("a", existing) });
            db.Save("project-order", new[] { "a" });
            db.Save("codex-managed-remote-connections", new[] { new { hostId = "server" } });
            db.Save(UnifiedOrder, new[] { "keep", "codex:project:a" }, "target");
            db.Save(Assignments, new { occupied = new { projectId = "a" } });
            db.Save("unrelated", "keep");
        }
        using (var db = Create(dst, State))
        {
            db.Query("CREATE TABLE projects(id TEXT PRIMARY KEY,name TEXT NOT NULL,metadata TEXT NOT NULL DEFAULT '{}'," +
                "position INTEGER NOT NULL,created_at_ms INTEGER NOT NULL,updated_at_ms INTEGER NOT NULL)");
            db.Query("CREATE TABLE project_roots(project_id TEXT NOT NULL REFERENCES projects(id),position INTEGER NOT NULL," +
                "path TEXT NOT NULL,PRIMARY KEY(project_id,position))");
            db.Query("CREATE TABLE thread_sections(id TEXT PRIMARY KEY,name TEXT NOT NULL,appearance TEXT)");
            db.Query("INSERT INTO projects VALUES('old','existing','{}',5,1,2)");
            db.Query("INSERT INTO project_roots VALUES('old',0,?)", existing);
        }
    }

    private static void CheckMerged(string dst, string first, string second)
    {
        using (var db = new ProjectDb(Path.Combine(dst, Settings), true))
        using (var state = new ProjectDb(Path.Combine(dst, State), true))
        {
            var local = (JsonMap)db.Read("local-projects", null);
            Expect(local.Count == 2 && local.ContainsKey("a"), "local deduplication, missing paths or selection");
            string id = local.Keys.Single(k => k != "a");
            Expect(id != "b" && (string)((JsonMap)local[id])["id"] == id, "ID collision resolution");
            Expect(((JsonMap)db.Read("project-appearances", null)).ContainsKey(id), "remapped appearance");
            var mapping = (JsonMap)((JsonMap)db.Read(Links, null))["local:" + dst];
            string sqlId = (string)mapping[id];
            var projects = state.Query("SELECT id,name,position,created_at_ms FROM projects ORDER BY position");
            Expect(projects.Count == 2 && projects[1].SequenceEqual(new[] { sqlId, "目录 ' a", "6", "1700000000000" }),
                "native project and timestamp");
            Expect(state.Query("SELECT path FROM project_roots WHERE project_id=? ORDER BY position", sqlId)
                .Select(r => r[0]).SequenceEqual(new[] { first, second }), "native roots and ordering");
            var remote = (object[])db.Read("remote-projects", null);
            Expect(remote.Length == 1 && (string)((JsonMap)remote[0])["id"] == "r", "connected remote only");
            var assignments = (JsonMap)db.Read(Assignments, null);
            Expect(assignments.Count == 2 && (string)((JsonMap)assignments["occupied"])["projectId"] == "a" &&
                (string)((JsonMap)assignments["linked"])["projectId"] == "r", "remote membership filtering");
            Expect((string)((JsonMap)db.Read(Membership, null))["linked"] == "server", "remote host linkage");
            Expect(((object[])db.Read("project-order", null)).SequenceEqual(new[] { "a", "r", id }), "source order");
            Expect(((object[])db.Read(UnifiedOrder, null, "target")).SequenceEqual(
                new[] { "keep", "codex:project:a", "codex:project:r", "codex:project:" + id }), "scoped order");
            var owner = (JsonMap)((JsonMap)db.Read(Groups, null, "target"))["workspace"];
            var sections = (object[])owner["sections"];
            Expect(sections.Length == 2 && (string)((JsonMap)sections[0])["name"] == "keep", "preserve existing section");
            var added = (JsonMap)sections[1];
            Expect(((object[])added["itemKeys"]).SequenceEqual(
                new[] { "codex:project:" + id, "codex:project:a", "codex:project:r" }), "group selection and remapping");
            var rows = state.Query("SELECT id,name FROM thread_sections");
            Expect(rows.Count == 1 && rows[0][0] == (string)((JsonMap)added["hostSectionIds"])["local"] &&
                rows[0][1] == "开发 ' 🌐", "section and UTF-8 binding");
            Expect((string)db.Read("unrelated", null) == "keep", "unrelated settings must not change");
        }
    }

    internal static void Run(string tempRoot)
    {
        string root = Path.Combine(Path.GetFullPath(tempRoot), "项目 ' " + Path.GetRandomFileName());
        string src = Path.Combine(root, "src"), dst = Path.Combine(root, "dst");
        string first = Directory.CreateDirectory(Path.Combine(root, "First & 第二")).FullName;
        string second = Directory.CreateDirectory(Path.Combine(root, "Second")).FullName;
        string existing = Directory.CreateDirectory(Path.Combine(root, "existing")).FullName;
        Seed(src, dst, first, second, existing);
        byte[] original = File.ReadAllBytes(Path.Combine(src, Settings));
        var entries = ProjectSync.List(src);
        Expect(entries.Count == 7 && entries.Count(e => e.Kind == "本地项目") == 4 &&
            entries.Count(e => e.Kind == "远程项目") == 2 && entries.Single(e => e.Kind == "分类").Name == "开发 ' 🌐",
            "list, grouping and Unicode");
        var selected = new[] { "a", "b", "r", "missing", "offline", "category" };
        Refuse(() => ProjectSync.Merge(src, src, selected), "identical directories");
        Refuse(() => ProjectSync.Merge(src, dst, new[] { "unknown" }), "stale selection");
        Refuse(() => ProjectSync.Merge(src, dst, new string[0]), "empty selection");
        Refuse(() => ProjectSync.Merge(src, root, selected), "uninitialized profile");
        Expect(!File.Exists(Path.Combine(root, Settings)), "created a missing database");
        CheckHardLinks(root, src, dst);
        // Category scope is deliberately missing. The failure comes after writes
        // to both databases, so both must have their original data on rollback.
        Refuse(() => ProjectSync.Merge(src, dst, selected), "missing workspace");
        using (var settings = new ProjectDb(Path.Combine(dst, Settings), false))
        using (var state = new ProjectDb(Path.Combine(dst, State), true))
        {
            Expect(((JsonMap)settings.Read("local-projects", null)).Count == 1 && settings.Read(Links, null) == null &&
                state.Query("SELECT id FROM projects").Count == 1, "transaction rollback");
            settings.Save(Groups, Sections("existing", "keep", new string[0]), "target");
        }
        ProjectSync.Merge(src, dst, selected);
        CheckMerged(dst, first, second);
        ProjectSync.Merge(src, dst, selected);
        CheckMerged(dst, first, second);
        Expect(original.SequenceEqual(File.ReadAllBytes(Path.Combine(src, Settings))), "source was modified");
        using (var db = new ProjectDb(Path.Combine(dst, Settings), false))
            db.Save(Groups, Sections("other", "Unknown", new string[0]), "other");
        Refuse(() => ProjectSync.Merge(src, dst, selected), "ambiguous workspaces");
        using (var db = new ProjectDb(Path.Combine(dst, Settings), false))
            db.Query("DELETE FROM settings WHERE scope=?", "other");
        using (var db = new ProjectDb(Path.Combine(dst, State), false))
            db.Query("ALTER TABLE projects RENAME TO legacy_projects");
        Refuse(() => ProjectSync.Merge(src, dst, selected), "incompatible native schema");
    }
}

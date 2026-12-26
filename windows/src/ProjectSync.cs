using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;
using Map = System.Collections.Generic.Dictionary<string, object>;

internal sealed class ProjectEntry
{
    public string Id { get; internal set; }
    public string Kind { get; internal set; }
    public string Name { get; internal set; }
    public string Detail { get; internal set; }
}

// Only merge Codex sidebar metadata. Never copy project files, credentials,
// remote connection definitions, or conversations between accounts.
internal static class ProjectSync
{
    private const string SettingsFile = ".codex-global-state.sqlite";
    private const string StateFile = "state_5.sqlite";
    private const string Sections = "sidebar-custom-sections-v3";
    private const string Links = "app-server-project-id-by-legacy-project-id-by-host";
    private const string UnifiedOrder = "unified-sidebar-project-order-v1";
    private const string Prefix = "codex:project:";
    private const string Setup = "请先登录副号，在 Codex 中打开或创建一个项目，然后完全退出副号再同步。";

    private static InvalidDataException Unsupported()
    {
        return new InvalidDataException("Codex 项目数据格式不兼容或不完整，已停止同步。请检查应用版本。");
    }

    private static InvalidDataException Ambiguous()
    {
        return new InvalidDataException("检测到多个工作区或重复标识，无法确定项目和分类的归属，已停止同步。");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Modified;
        public uint Volume, SizeHigh, SizeLow, NumberOfLinks, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, FileShare share, IntPtr security,
        FileMode mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);

    private static void RequirePrivateFile(SafeFileHandle file)
    {
        FileInformation info;
        if (!GetFileInformationByHandle(file, out info))
            throw new IOException("无法核实副号数据库的文件信息，已停止同步。");
        if ((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
            info.NumberOfLinks != 1)
            throw new IOException("副号数据库或日志含硬链接或其他链接，无法安全同步。");
    }

    // Hard links do not set FILE_ATTRIBUTE_REPARSE_POINT. Check the handle
    // itself and deny delete sharing so the database cannot be swapped out.
    private static SafeFileHandle ProtectFile(string path, bool optional)
    {
        const uint ReadAttributes = 0x80, OpenReparsePoint = 0x00200000;
        var file = CreateFile(path, ReadAttributes, FileShare.ReadWrite, IntPtr.Zero,
            FileMode.Open, OpenReparsePoint, IntPtr.Zero);
        if (file.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            file.Dispose();
            if (optional && error == 2) return null; // ERROR_FILE_NOT_FOUND
            throw new IOException("无法验证副号数据库或日志，请检查文件是否被占用（Windows " + error + "）。");
        }
        try { RequirePrivateFile(file); return file; }
        catch { file.Dispose(); throw; }
    }

    // Windows ships SQLite as winsqlite3.dll. All values, including the
    // attached filename, are bound parameters. Never open with SQLITE_OPEN_CREATE.
    internal sealed class Database : IDisposable
    {
        private const string Lib = "winsqlite3.dll";
        private const CallingConvention C = CallingConvention.Cdecl;
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_close(IntPtr db);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr s, IntPtr tail);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_bind_text(IntPtr s, int index, byte[] text, int length, IntPtr destructor);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_step(IntPtr s);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_column_count(IntPtr s);
        [DllImport(Lib, CallingConvention = C)] private static extern IntPtr sqlite3_column_text16(IntPtr s, int column);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_column_bytes16(IntPtr s, int column);
        [DllImport(Lib, CallingConvention = C)] private static extern int sqlite3_finalize(IntPtr s);
        private IntPtr handle;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        internal Database(string path, bool readOnly)
        {
            try
            {
                Check(sqlite3_open_v2(Utf8(path), out handle, readOnly ? 1 : 2, IntPtr.Zero));
                Check(sqlite3_busy_timeout(handle, 3000));
                Query("PRAGMA trusted_schema=OFF");
                Query(readOnly ? "PRAGMA query_only=ON" : "PRAGMA foreign_keys=ON");
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero) sqlite3_close(handle);
            handle = IntPtr.Zero;
        }

        private static byte[] Utf8(string text)
        {
            if (text == null || text.IndexOf('\0') >= 0) throw Unsupported();
            return Encoding.UTF8.GetBytes(text + "\0");
        }

        private static void Check(int code)
        {
            if (code == 0) return;
            if (code == 5 || code == 6)
                throw new IOException("项目数据库正被占用，请完全退出副号后重试。");
            if (code == 8 || code == 14)
                throw new IOException("无法访问 Codex 项目数据库。请检查目录和读写权限。");
            if (code == 1 || code == 11 || code == 26) throw Unsupported();
            throw new IOException("读取或写入项目数据库失败（SQLite " + code + "）。");
        }

        internal List<string[]> Query(string sql, params string[] args)
        {
            IntPtr statement;
            Check(sqlite3_prepare_v2(handle, Utf8(sql), -1, out statement, IntPtr.Zero));
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    byte[] bytes = Utf8(args[i]);
                    Check(sqlite3_bind_text(statement, i + 1, bytes, bytes.Length - 1, new IntPtr(-1)));
                }
                var rows = new List<string[]>();
                int result;
                while ((result = sqlite3_step(statement)) == 100)
                {
                    var row = new string[sqlite3_column_count(statement)];
                    for (int i = 0; i < row.Length; i++)
                    {
                        IntPtr value = sqlite3_column_text16(statement, i);
                        if (value != IntPtr.Zero)
                            row[i] = Marshal.PtrToStringUni(value, sqlite3_column_bytes16(statement, i) / 2);
                    }
                    rows.Add(row);
                }
                if (result != 101) Check(result);
                return rows;
            }
            finally { sqlite3_finalize(statement); }
        }

        internal object Decode(string raw)
        {
            try { return json.DeserializeObject(raw); }
            catch (ArgumentException) { throw Unsupported(); }
            catch (InvalidOperationException) { throw Unsupported(); }
        }

        internal object Read(string key, object fallback, string scope = "global")
        {
            var rows = Query("SELECT value FROM settings WHERE scope=? AND key=?", scope, key);
            if (rows.Count > 1) throw Unsupported();
            return rows.Count == 0 ? fallback : Decode(rows[0][0]);
        }

        internal void Save(string key, object value, string scope = "global")
        {
            Query("INSERT INTO settings(scope,key,value) VALUES(?,?,?) " +
                  "ON CONFLICT(scope,key) DO UPDATE SET value=excluded.value",
                  scope, key, json.Serialize(value));
        }

        internal void RequireTable(string db, string table, string fields)
        {
            // Only the fixed table names passed below enter the PRAGMA.
            if (Query("SELECT 1 FROM " + db + ".sqlite_master WHERE type='table' AND name=?", table).Count != 1 ||
                Query("SELECT 1 FROM " + db + ".sqlite_master WHERE type='trigger' AND tbl_name=?", table).Count != 0)
                throw Unsupported();
            var columns = Query("PRAGMA " + db + ".table_info(" + table + ")");
            if (String.Join(",", columns.Select(row => row[1])) != fields) throw Unsupported();
        }
    }

    private static Map ObjectValue(object value)
    {
        var map = value as Map;
        if (map == null) throw Unsupported();
        return map;
    }

    private static object[] ArrayValue(object value)
    {
        var items = value as object[];
        if (items == null) throw Unsupported();
        return items;
    }

    private static object Field(Map map, string key)
    {
        object value;
        if (!map.TryGetValue(key, out value)) throw Unsupported();
        return value;
    }

    private static string Text(object value)
    {
        var str = value as string;
        if (String.IsNullOrWhiteSpace(str) || str.IndexOf('\0') >= 0) throw Unsupported();
        return str;
    }

    private static string Timestamp(Map map, string name)
    {
        object value = Field(map, name);
        if (!(value is int || value is long)) throw Unsupported();
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static Map ReadMap(Database db, string key)
    {
        return ObjectValue(db.Read(key, new Map()));
    }

    private static object[] ReadArray(Database db, string key, string scope = "global")
    {
        return ArrayValue(db.Read(key, new object[0], scope));
    }

    private static string LocalKey(IEnumerable<string> paths)
    {
        // A local project is a set of Windows roots. Preserve its original
        // spelling and root order on disk, normalizing only the lookup key.
        var normalized = new List<string>();
        foreach (string path in paths)
        {
            string p = path.Replace('/', '\\');
            if (p.StartsWith(@"\\?\", StringComparison.Ordinal)) p = p.Substring(4);
            if (p.Length < 3 || p[1] != ':' || p[2] != '\\' || !Char.IsLetter(p[0])) return null;
            try { p = Path.GetFullPath(p); }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
            normalized.Add(p.TrimEnd('\\').ToUpperInvariant());
        }
        normalized.Sort(StringComparer.Ordinal);
        return normalized.Count == 0 ? null : "L\0" + String.Join("\0", normalized);
    }

    private sealed class Project
    {
        internal readonly Map Data;
        internal readonly string Id, Name, Host, RemotePath, Key;
        internal readonly string[] Roots;

        internal Project(Map data)
        {
            Data = data;
            Id = Text(Field(data, "id"));
            if (data.ContainsKey("hostId"))
            {
                Host = Text(data["hostId"]);
                RemotePath = Text(Field(data, "remotePath"));
                Key = "R\0" + Host + "\0" + RemotePath.TrimEnd('/');
            }
            else
            {
                Roots = ArrayValue(Field(data, "rootPaths")).Select(Text).ToArray();
                Key = LocalKey(Roots);
            }
            object label, name;
            data.TryGetValue("label", out label);
            data.TryGetValue("name", out name);
            Name = !String.IsNullOrWhiteSpace(label as string) ? (string)label :
                !String.IsNullOrWhiteSpace(name as string) ? (string)name : Text(RemotePath);
        }

        internal ProjectEntry Entry()
        {
            return new ProjectEntry {
                Id = Id, Name = Name, Kind = Host == null ? "本地项目" : "远程项目",
                Detail = Host == null ? String.Join(" · ", Roots) : Host + " · " + RemotePath
            };
        }
    }

    private sealed class Catalog
    {
        internal readonly Map Local, SectionData;
        internal readonly List<object> Remote, Groups = new List<object>();
        internal readonly List<Project> Items = new List<Project>();
        internal readonly HashSet<string> Ids = new HashSet<string>();
        internal readonly string Scope;

        internal Catalog(Database db)
        {
            db.RequireTable("main", "settings", "scope,key,value");
            Local = ReadMap(db, "local-projects");
            Remote = ReadArray(db, "remote-projects").ToList();
            foreach (var pair in Local)
            {
                var p = new Project(ObjectValue(pair.Value));
                if (p.Id != pair.Key || p.Host != null) throw Unsupported();
                Add(p);
            }
            foreach (object item in Remote)
            {
                var p = new Project(ObjectValue(item));
                if (p.Host == null) throw Unsupported();
                Add(p);
            }

            var rows = db.Query("SELECT scope,value FROM settings WHERE key=? LIMIT 2", Sections);
            if (rows.Count > 1) throw Ambiguous();
            if (rows.Count == 0) return;
            Scope = Text(rows[0][0]);
            SectionData = ObjectValue(db.Decode(rows[0][1]));
            if (SectionData.Count != 1) throw Ambiguous();
            var owner = ObjectValue(SectionData.Values.Single());
            Groups = ArrayValue(Field(owner, "sections")).ToList();
            owner["sections"] = Groups;
            foreach (var group in Groups.Select(ObjectValue))
            {
                if (!Ids.Add(Text(Field(group, "id")))) throw Ambiguous();
                Text(Field(group, "name"));
                ArrayValue(Field(group, "itemKeys"));
            }
        }

        private void Add(Project p)
        {
            if (!Ids.Add(p.Id)) throw Ambiguous();
            Items.Add(p);
        }
    }

    private static Database OpenSource(string directory)
    {
        string path = Path.Combine(Path.GetFullPath(directory), SettingsFile);
        if (!File.Exists(path))
            throw new FileNotFoundException("请先在官方 ChatGPT 中打开 Codex 并创建一个项目，再重新加载列表。");
        return new Database(path, true);
    }

    internal static List<ProjectEntry> List(string sourceCodexDir)
    {
        using (var db = OpenSource(sourceCodexDir))
        {
            db.Query("BEGIN");
            var catalog = new Catalog(db);
            var result = catalog.Items.Select(item => item.Entry()).ToList();
            foreach (var group in catalog.Groups.Select(ObjectValue))
                result.Add(new ProjectEntry { Id = Text(group["id"]), Name = Text(group["name"]),
                    Kind = "分类", Detail = "仅关联已存在或同时选中的项目" });
            return result;
        }
    }

    internal static string Merge(string sourceCodexDir, string targetCodexDir, IEnumerable<string> selectedIds)
    {
        var selected = new HashSet<string>(selectedIds ?? Enumerable.Empty<string>());
        if (selected.Count == 0) throw new InvalidOperationException("请先选择要同步的项目或分类。");
        string target = Path.GetFullPath(targetCodexDir).TrimEnd('\\', '/');
        string settings = Path.Combine(target, SettingsFile), state = Path.Combine(target, StateFile);
        if (String.Equals(Path.GetFullPath(sourceCodexDir).TrimEnd('\\', '/'), target, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("主号和副号不能使用同一项目目录。");
        if (!File.Exists(settings) || !File.Exists(state) ||
            new FileInfo(settings).Length < 100 || new FileInfo(state).Length < 100)
            throw new InvalidOperationException(Setup);
        if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("副号项目目录是链接，无法安全同步。");

        using (var settingsFile = ProtectFile(settings, false))
        using (var stateFile = ProtectFile(state, false))
        using (var src = OpenSource(sourceCodexDir))
        {
            src.Query("BEGIN");
            var source = new Catalog(src);
            if (!selected.IsSubsetOf(source.Ids))
                throw new InvalidOperationException("主号的项目列表已变更，请重新加载后再选择。");
            // A checkpoint or recovery can also write existing SQLite sidecars.
            // SQLite must be free to delete them during a normal transaction.
            foreach (string path in new[] { settings, state })
                foreach (string suffix in new[] { "-journal", "-wal", "-shm" })
                    using (ProtectFile(path + suffix, true)) { }
            using (var dest = new Database(settings, false))
            {
                dest.Query("ATTACH DATABASE ? AS state", state);
                dest.Query("BEGIN IMMEDIATE");
                try
                {
                    dest.RequireTable("state", "projects", "id,name,metadata,position,created_at_ms,updated_at_ms");
                    dest.RequireTable("state", "project_roots", "project_id,position,path");
                    dest.RequireTable("state", "thread_sections", "id,name,appearance");
                    var destination = new Catalog(dest);
                    string report = Copy(src, dest, source, destination, selected, target);
                    RequirePrivateFile(settingsFile);
                    RequirePrivateFile(stateFile);
                    dest.Query("COMMIT");
                    return report;
                }
                catch
                {
                    try { dest.Query("ROLLBACK"); } catch (IOException) { }
                    throw;
                }
            }
        }
    }

    private static string Copy(Database src, Database dest, Catalog source, Catalog target,
        HashSet<string> selected, string directory)
    {
        var hosts = new HashSet<string>(ReadArray(dest, "codex-managed-remote-connections")
            .Select(connection => Text(Field(ObjectValue(connection), "hostId"))));
        var known = new Dictionary<string, string>();
        foreach (Project p in target.Items)
            if (p.Key != null && !known.ContainsKey(p.Key)) known.Add(p.Key, p.Id);
        var sqlIds = new Dictionary<string, string>();
        foreach (var row in dest.Query("SELECT project_id,path FROM state.project_roots ORDER BY project_id,position")
                                .GroupBy(r => r[0]))
        {
            string key = LocalKey(row.Select(r => Text(r[1])));
            if (key != null && !sqlIds.ContainsKey(key)) sqlIds.Add(key, row.Key);
        }

        var ids = new Dictionary<string, string>();
        var remoteHosts = new Dictionary<string, string>();
        var links = ReadMap(dest, Links);
        string host = "local:" + directory;
        string hostKey = links.Keys.FirstOrDefault(k => String.Equals(k, host, StringComparison.OrdinalIgnoreCase)) ?? host;
        var mapping = links.ContainsKey(hostKey) ? ObjectValue(links[hostKey]) : new Map();
        var styles = ReadMap(src, "project-appearances");
        var appearances = ReadMap(dest, "project-appearances");
        int localAdded = 0, remoteAdded = 0, skipped = 0, existing = 0;
        foreach (var p in source.Items)
        {
            string id;
            if (p.Key != null && known.TryGetValue(p.Key, out id))
            {
                ids[p.Id] = id;
                if (selected.Contains(p.Id)) existing++;
            }
            else
            {
                if (!selected.Contains(p.Id)) continue;
                if (p.Host == null ? (p.Key == null || !p.Roots.All(Directory.Exists)) : !hosts.Contains(p.Host))
                {
                    skipped++;
                    continue;
                }
                id = p.Id;
                if (target.Ids.Contains(id) || mapping.ContainsKey(id) || appearances.ContainsKey(id))
                    id = Guid.NewGuid().ToString();
                target.Ids.Add(id);
                var copy = new Map(p.Data);
                copy["id"] = id;
                if (p.Host == null)
                {
                    string sqlId;
                    if (!sqlIds.TryGetValue(p.Key, out sqlId))
                    {
                        sqlId = Guid.NewGuid().ToString();
                        dest.Query("INSERT INTO state.projects(id,name,metadata,position,created_at_ms,updated_at_ms) " +
                            "VALUES(?,?,'{}',(SELECT coalesce(max(position),-1)+1 FROM state.projects),?,?)",
                            sqlId, Text(Field(p.Data, "name")), Timestamp(p.Data, "createdAt"), Timestamp(p.Data, "updatedAt"));
                        for (int i = 0; i < p.Roots.Length; i++)
                            dest.Query("INSERT INTO state.project_roots(project_id,position,path) VALUES(?,?,?)",
                                sqlId, i.ToString(CultureInfo.InvariantCulture), p.Roots[i]);
                        sqlIds.Add(p.Key, sqlId);
                    }
                    target.Local.Add(id, copy);
                    mapping.Add(id, sqlId);
                    localAdded++;
                }
                else
                {
                    target.Remote.Add(copy);
                    remoteAdded++;
                }
                if (styles.ContainsKey(p.Id)) appearances[id] = styles[p.Id];
                known.Add(p.Key, id);
                ids.Add(p.Id, id);
            }
            if (p.Host != null && selected.Contains(p.Id) && hosts.Contains(p.Host)) remoteHosts[p.Id] = p.Host;
        }
        if (localAdded > 0)
        {
            links[hostKey] = mapping;
            dest.Save("local-projects", target.Local);
            dest.Save(Links, links);
        }
        if (remoteAdded > 0) dest.Save("remote-projects", target.Remote);
        if (localAdded + remoteAdded > 0) dest.Save("project-appearances", appearances);
        MergeOrder(src, dest, target.Scope, source, ids, selected);
        int assignments = MergeAssignments(src, dest, ids, remoteHosts);
        int categories = MergeGroups(dest, source, target, selected, ids);
        return String.Format("新增 {0} 个项目，已有 {1} 个，合并 {2} 个分类，关联 {3} 条远程对话。跳过 {4} 个路径或主机不可用的项目。",
            localAdded + remoteAdded, existing, categories, assignments, skipped);
    }

    private static void MergeOrder(Database src, Database dest, string scope, Catalog source,
        Dictionary<string, string> ids, HashSet<string> selected)
    {
        if (!selected.Any(ids.ContainsKey)) return;
        var order = ReadArray(dest, "project-order").Select(Text).ToList();
        int before = order.Count;
        var seen = new HashSet<string>(order);
        foreach (var key in ReadArray(src, "project-order").Select(Text).Concat(source.Items.Select(p => p.Id)))
        {
            string id;
            if (selected.Contains(key) && ids.TryGetValue(key, out id) && seen.Add(id)) order.Add(id);
        }
        if (order.Count != before) dest.Save("project-order", order);
        var scopes = dest.Query("SELECT scope FROM settings WHERE key=? LIMIT 2", UnifiedOrder);
        if (scopes.Count > 1 || (scopes.Count == 1 && scope != null && scope != scopes[0][0])) throw Ambiguous();
        if (scope == null && scopes.Count != 0) scope = Text(scopes[0][0]);
        if (scope == null || order.Count == 0) return;
        var unified = ReadArray(dest, UnifiedOrder, scope).Select(Text).ToList();
        seen = new HashSet<string>(unified);
        before = unified.Count;
        foreach (var id in order)
            if (seen.Add(Prefix + id)) unified.Add(Prefix + id);
        if (before != unified.Count) dest.Save(UnifiedOrder, unified, scope);
    }

    private static int MergeAssignments(Database src, Database dest, Dictionary<string, string> ids,
        Dictionary<string, string> hosts)
    {
        if (hosts.Count == 0) return 0;
        var assignments = ReadMap(dest, "thread-project-assignments");
        var membership = ReadMap(dest, "thread-project-membership-host-ids");
        var sourceHosts = ReadMap(src, "thread-project-membership-host-ids");
        int added = 0;
        foreach (var pair in ReadMap(src, "thread-project-assignments"))
        {
            if (assignments.ContainsKey(pair.Key)) continue;
            var entry = ObjectValue(pair.Value);
            object old, sourceHost, existing;
            string host;
            if (!entry.TryGetValue("projectId", out old) || !(old is string) ||
                !hosts.TryGetValue((string)old, out host) ||
                !sourceHosts.TryGetValue(pair.Key, out sourceHost) || sourceHost as string != host ||
                (membership.TryGetValue(pair.Key, out existing) && existing as string != host)) continue;
            entry["projectId"] = ids[(string)old];
            assignments.Add(pair.Key, entry);
            membership[pair.Key] = host;
            added++;
        }
        if (added > 0)
        {
            dest.Save("thread-project-assignments", assignments);
            dest.Save("thread-project-membership-host-ids", membership);
        }
        return added;
    }

    private static int MergeGroups(Database dest, Catalog source, Catalog target,
        HashSet<string> selected, Dictionary<string, string> ids)
    {
        int merged = 0;
        foreach (var group in source.Groups.Select(ObjectValue))
        {
            if (!selected.Contains((string)group["id"])) continue;
            if (target.Scope == null)
                throw new InvalidOperationException("请先在副号的 Codex 中创建一个分类，完全退出副号后再同步分类。");
            string name = (string)group["name"];
            var match = target.Groups.Select(ObjectValue).Where(item => (string)item["name"] == name).ToList();
            if (match.Count > 1) throw Ambiguous();
            Map section;
            if (match.Count == 0)
            {
                var existing = dest.Query("SELECT id FROM state.thread_sections WHERE name=? LIMIT 2", name);
                if (existing.Count > 1) throw Ambiguous();
                string local = existing.Count == 0 ? Guid.NewGuid().ToString() : Text(existing[0][0]);
                if (existing.Count == 0) dest.Query("INSERT INTO state.thread_sections(id,name) VALUES(?,?)", local, name);
                section = new Map { { "id", Guid.NewGuid().ToString() }, { "name", name },
                    { "hostSectionIds", new Map { { "local", local } } }, { "itemKeys", new object[0] } };
                if (group.ContainsKey("appearance")) section["appearance"] = group["appearance"];
                target.Groups.Add(section);
            }
            else section = match[0];
            var values = ArrayValue(section["itemKeys"]).Select(Text).ToList();
            var seen = new HashSet<string>(values);
            foreach (string item in ArrayValue(group["itemKeys"]).Select(Text))
            {
                string id;
                if (item.StartsWith(Prefix, StringComparison.Ordinal) &&
                    ids.TryGetValue(item.Substring(Prefix.Length), out id) && seen.Add(Prefix + id))
                    values.Add(Prefix + id);
            }
            section["itemKeys"] = values.ToArray();
            merged++;
        }
        if (merged > 0) dest.Save(Sections, target.SectionData, target.Scope);
        return merged;
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Windows PowerShell and .NET Framework programs may still enforce MAX_PATH.
// Only the fixed root directories use System.IO paths. Descendants use Unicode
// Win32 calls and extended paths, including staging and rollback cleanup.
internal sealed class ProfileBackups
{
    private const string Format = "DualChatGPT.Profile.v1";
    private const string DateFormat = "yyyy-MM-dd HH.mm.ss.fffffff";
    private const string Marker = "snapshot.txt";
    private readonly string profile, archive;
    private readonly Action requireClosed;
    private static readonly StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

    internal ProfileBackups(string profileRoot, string archiveRoot, Action requireClosed)
    {
        this.profile = Root(profileRoot);
        this.archive = Root(archiveRoot);
        if ((profile + "\\").StartsWith(archive + "\\", IgnoreCase) ||
            (archive + "\\").StartsWith(profile + "\\", IgnoreCase))
            throw new ArgumentException("备份和副号数据目录不能重叠。");
        if (requireClosed == null) throw new ArgumentNullException("requireClosed");
        this.requireClosed = requireClosed;
    }

    private static string Root(string input)
    {
        if (String.IsNullOrWhiteSpace(input) || input.Length < 4 || input[1] != ':' || input[2] != '\\' ||
            !Char.IsLetter(input[0]) || input[0] > 127)
            throw new ArgumentException("需要本地磁盘上的绝对路径。");
        string path = input.TrimEnd('\\');
        if (path.Length < 4) throw new ArgumentException("请选择磁盘根目录以外的文件夹。");
        char[] invalid = Path.GetInvalidFileNameChars();
        foreach (var part in path.Substring(3).Split('\\'))
            if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") || part.IndexOfAny(invalid) >= 0)
                throw new ArgumentException("请选择完整且不含相对路径的文件夹。");
        return path;
    }

    private static string Parent(string path) { return path.Substring(0, path.LastIndexOf('\\')); }
    private static string Leaf(string path) { return path.Substring(path.LastIndexOf('\\') + 1); }

    internal List<string> List()
    {
        var results = new List<string>();
        if (!CheckPath(archive, false)) return results;
        foreach (var item in Children(archive))
        {
            if (!item.Directory || item.Link || !ValidName(item.Name)) continue;
            string path = archive + "\\" + item.Name;
            try { ReadMarker(path); results.Add(path); }
            catch (IOException) { } // A missing, incomplete or unreadable archive is not a restore option.
            catch (InvalidDataException) { }
        }
        results.Sort((a, b) => String.CompareOrdinal(b, a));
        return results;
    }

    internal string Create()
    {
        requireClosed();
        if (!CheckPath(profile, false) || !IsProfile(profile))
            throw new IOException("找不到副号数据，请先启动一次 DualChatGPT。");
        CheckPath(archive, true);
        string name = DateTime.Now.ToString(DateFormat, CultureInfo.InvariantCulture) + " " + Token();
        string target = archive + "\\" + name, stage = archive + "\\.creating-" + Token();
        Make(stage);
        try
        {
            string checksum = CopyTree(profile, stage + "\\data");
            using (FileStream file = OpenFile(stage + "\\" + Marker, true))
            using (var writer = new StreamWriter(file, Encoding.ASCII))
                writer.Write(Format + "\n" + name + "\n" + checksum);
            requireClosed();
            Move(stage, target); // A partial snapshot never appears in List().
            return target;
        }
        finally { Cleanup(stage); }
    }

    // Return the safety snapshot made immediately before replacing the profile.
    internal string Restore(string backupPath)
    {
        requireClosed();
        string backup = Root(backupPath);
        if (!String.Equals(Parent(backup), archive, IgnoreCase) ||
            !ValidName(Leaf(backup)) || !CheckPath(archive, false))
            throw InvalidBackup();
        string expected = ReadMarker(backup);
        string parent = Parent(profile);
        if (parent.Length > 2) CheckPath(parent, true);
        string stage = parent + "\\.dual-restore-" + Token();
        string previous = parent + "\\.dual-previous-" + Token();
        string safety = String.Empty;
        try
        {
            // Validate the bytes actually being installed, not an earlier read.
            if (CopyTree(backup + "\\data", stage) != expected) throw InvalidBackup();
            requireClosed();
            string identity = Identity(profile);
            bool exists = identity != null;
            if (exists) safety = Create();
            requireClosed();
            if (Identity(profile) != identity)
                throw new IOException("副号数据目录已发生变化，请重新检查后再试。");

            // Windows cannot atomically exchange two nonempty directories.
            // Each same-volume rename is atomic. Keep the old directory until
            // the new one is in place and never overwrite a concurrent arrival.
            if (exists) Move(profile, previous);
            try
            {
                requireClosed();
                Move(stage, profile);
            }
            catch (Exception failure)
            {
                if (exists)
                {
                    try { Move(previous, profile); }
                    catch (Exception rollback)
                    {
                        throw new IOException("恢复中断，原数据保存在 " + previous + "，自动备份在 " + safety +
                            "。请先退出副号并检查目录。", new AggregateException(failure, rollback));
                    }
                }
                throw;
            }
            if (exists) Cleanup(previous);
            return safety;
        }
        finally { Cleanup(stage); }
    }

    private static string Token() { return Guid.NewGuid().ToString("N"); }

    private static bool ValidName(string name)
    {
        DateTime stamp;
        Guid id;
        int n = DateFormat.Length;
        return name.Length == n + 33 && name[n] == ' ' &&
            DateTime.TryParseExact(name.Substring(0, n), DateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out stamp) && Guid.TryParseExact(name.Substring(n + 1), "N", out id);
    }

    private static InvalidDataException InvalidBackup()
    {
        return new InvalidDataException("所选备份无效、已损坏或内容发生变化。原有副号数据未替换。");
    }

    private static bool IsProfile(string path)
    {
        return CheckPath(path + "\\codex", false) || CheckPath(path + "\\desktop", false);
    }

    // List verifies the identity and layout without reading every profile file.
    // Restore additionally checks the full content digest and every descendant.
    private static string ReadMarker(string path)
    {
        if (!CheckPath(path + "\\data", false) || !IsProfile(path + "\\data"))
            throw InvalidBackup();
        using (FileStream file = OpenFile(path + "\\" + Marker, false))
        using (var reader = new StreamReader(file, Encoding.ASCII, false))
        {
            if (file.Length > 256 || reader.ReadLine() != Format || reader.ReadLine() != Leaf(path))
                throw InvalidBackup();
            string digest = reader.ReadToEnd();
            if (digest.Length != 64 || !Array.TrueForAll(digest.ToCharArray(), Uri.IsHexDigit))
                throw InvalidBackup();
            return digest;
        }
    }

    private static string CopyTree(string source, string destination)
    {
        Make(destination);
        using (var sha = SHA256.Create())
        using (var stream = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write))
        using (var digest = new BinaryWriter(stream, new UTF8Encoding(false, true)))
        {
            CopyDirectory(source, destination, digest, new byte[128 * 1024], 0);
            stream.FlushFinalBlock();
            return BitConverter.ToString(sha.Hash).Replace("-", "");
        }
    }

    // Frame names, file lengths and directory boundaries in the digest so an
    // empty folder, moved file or truncated file cannot silently disappear.
    private static void CopyDirectory(string source, string destination, BinaryWriter digest, byte[] buffer, int depth)
    {
        if (depth > 512) throw new IOException("目录层级过深，备份未完成。");
        using (var guard = Open(source, true, false))
        {
            var children = Children(source);
            children.Sort((a, b) => String.CompareOrdinal(a.Name, b.Name));
            digest.Write(children.Count);
            foreach (var item in children)
            {
                string from = source + "\\" + item.Name, to = destination + "\\" + item.Name;
                if (item.Link) throw LinkError(from);
                digest.Write(item.Name);
                digest.Write(item.Directory);
                if (item.Directory)
                {
                    Make(to);
                    CopyDirectory(from, to, digest, buffer, depth + 1);
                    continue;
                }
                using (var input = OpenFile(from, false))
                using (var output = OpenFile(to, true))
                {
                    digest.Write(input.Length);
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        digest.Write(buffer, 0, read);
                    }
                    output.Flush();
                    Stamp created = item.Created, modified = item.Modified;
                    if (!SetFileTime(output.SafeFileHandle, ref created, IntPtr.Zero, ref modified))
                        throw Error(to);
                }
                const FileAttributes preserved = FileAttributes.ReadOnly | FileAttributes.Hidden |
                    FileAttributes.Archive | FileAttributes.System;
                var attributes = item.Attributes & preserved;
                if (attributes != 0 && !SetFileAttributes(Long(to), attributes)) throw Error(to);
            }
        }
    }

    private static IOException LinkError(string path)
    {
        return new IOException("检测到链接、目录连接点或云端占位文件，已停止以免访问外部内容。\n" + path);
    }

    private static IOException Error(string path)
    {
        int code = Marshal.GetLastWin32Error();
        var cause = new Win32Exception(code);
        string message = code == 32 || code == 33 || code == 5
            ? "文件被占用或没有访问权限。请完全退出副号和使用该目录的进程后重试。"
            : cause.Message;
        return new IOException(message + "\n" + path, cause);
    }

    // Inspect each existing path component before descending into it.
    private static bool CheckPath(string path, bool create)
    {
        string current = path.Substring(0, 2);
        foreach (string part in path.Substring(3).Split('\\'))
        {
            current += "\\" + part;
            FileAttributes attrs = GetFileAttributes(Long(current));
            if ((int)attrs == -1)
            {
                int code = Marshal.GetLastWin32Error();
                if (code != 2 && code != 3) throw Error(current);
                if (!create) return false;
                Make(current);
                continue;
            }
            if ((attrs & FileAttributes.ReparsePoint) != 0) throw LinkError(current);
            if ((attrs & FileAttributes.Directory) == 0) throw new IOException("路径不是目录。\n" + current);
        }
        return true;
    }

    private static string Long(string path) { return @"\\?\" + path; }
    private static string Identity(string path)
    {
        if (!CheckPath(path, false)) return null;
        using (var directory = Open(path, true, false))
        {
            Info item;
            if (!GetFileInformationByHandle(directory, out item)) throw Error(path);
            return item.Volume + ":" + item.IndexHigh + ":" + item.IndexLow;
        }
    }
    private static void Make(string path)
    {
        if (!CreateDirectory(Long(path), IntPtr.Zero)) throw Error(path);
    }

    private static void Move(string from, string to)
    {
        if (!MoveFile(Long(from), Long(to))) throw Error(from);
    }

    private static SafeFileHandle Open(string path, bool folder, bool write)
    {
        // OPEN_REPARSE_POINT targets the link itself. Deny delete-sharing to
        // prevent renaming a source directory while its children are read.
        const uint NoFollow = 0x00200000, DirectoryFlag = 0x02000000;
        SafeFileHandle handle = CreateFile(Long(path), folder ? 0x80u : write ? 0x40000000u : 0x80000000u,
            folder ? 3u : 1u, IntPtr.Zero, write ? 1u : 3u, NoFollow | (folder ? DirectoryFlag : 0u), IntPtr.Zero);
        if (handle.IsInvalid) throw Error(path);
        Info info;
        if (!GetFileInformationByHandle(handle, out info))
        {
            IOException error = Error(path);
            handle.Dispose();
            throw error;
        }
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            ((info.Attributes & FileAttributes.Directory) != 0) != folder)
        {
            handle.Dispose();
            throw LinkError(path);
        }
        return handle;
    }

    private static FileStream OpenFile(string path, bool write)
    {
        return new FileStream(Open(path, false, write), write ? FileAccess.Write : FileAccess.Read);
    }

    private static List<Entry> Children(string path)
    {
        var result = new List<Entry>();
        Entry entry;
        IntPtr find = FindFirstFile(Long(path) + "\\*", out entry);
        if (find == new IntPtr(-1))
        {
            if (Marshal.GetLastWin32Error() == 2) return result;
            throw Error(path);
        }
        try
        {
            do
            {
                if (entry.Name != "." && entry.Name != "..") result.Add(entry);
            } while (FindNextFile(find, out entry));
            if (Marshal.GetLastWin32Error() != 18) throw Error(path);
        }
        finally { FindClose(find); }
        return result;
    }

    // Only called on our own uniquely named stage, or the old directory after
    // a successful install and an independent safety copy. Never follow links.
    private static void Cleanup(string path)
    {
        try
        {
            if (!CheckPath(path, false)) return;
            using (var guard = Open(path, true, false))
            foreach (var item in Children(path))
            {
                if (item.Link) continue;
                string child = path + "\\" + item.Name;
                if (item.Directory) Cleanup(child);
                else
                {
                    if ((item.Attributes & FileAttributes.ReadOnly) != 0)
                        SetFileAttributes(Long(child), FileAttributes.Normal);
                    DeleteFile(Long(child));
                }
            }
            RemoveDirectory(Long(path));
        }
        catch (IOException) { } // Leave an inaccessible staging folder, never mask a primary failure.
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Stamp { public uint Low, High; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public FileAttributes Attributes;
        public Stamp Created, Accessed, Modified;
        public uint Volume, HighSize, LowSize, Links, IndexHigh, IndexLow;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public FileAttributes Attributes;
        public Stamp Created, Accessed, Modified;
        public uint HighSize, LowSize, Reserved0, Reserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
        internal bool Link { get { return (Attributes & FileAttributes.ReparsePoint) != 0; } }
        internal bool Directory { get { return (Attributes & FileAttributes.Directory) != 0; } }
    }
    private const string Kernel = "kernel32.dll";
    [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern FileAttributes GetFileAttributes(string path);
    [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetFileAttributes(string path, FileAttributes attributes);
    [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateDirectory(string path, IntPtr security);
    [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFile(string from, string to);
    [DllImport(Kernel, CharSet = CharSet.Unicode)]
    private static extern bool DeleteFile(string path);
    [DllImport(Kernel, CharSet = CharSet.Unicode)]
    private static extern bool RemoveDirectory(string path);
    [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint creation, uint flags, IntPtr template);
    [DllImport(Kernel, SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out Info info);
    [DllImport(Kernel, SetLastError = true)]
    private static extern bool SetFileTime(SafeFileHandle file, ref Stamp creation, IntPtr access, ref Stamp modified);
    [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstFile(string path, out Entry result);
    [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool FindNextFile(IntPtr find, out Entry result);
    [DllImport(Kernel)] private static extern bool FindClose(IntPtr find);
}

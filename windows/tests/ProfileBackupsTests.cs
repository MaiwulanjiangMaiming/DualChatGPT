using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static class ProfileBackupsTests
{
    private static void Check(bool pass, string label)
    {
        if (!pass) throw new Exception("ProfileBackups failed: " + label);
    }

    private static void Reject(Action action, string label)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        catch (IOException) { return; }
        catch (ArgumentException) { return; }
        throw new Exception("Expected rejection: " + label);
    }

    internal static void Run(string tempRoot)
    {
        string root = Path.Combine(tempRoot, "bk-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        string profile = root + "\\副号", archives = root + "\\backups";
        string file = profile + "\\codex\\sample.txt";
        string emptyFolder = profile + "\\desktop\\empty";
        int checks = 0;
        var service = new ProfileBackups(profile, archives, delegate { checks++; });
        Check(service.List().Count == 0, "empty list");
        Reject(delegate { service.Create(); }, "missing profile");
        Reject(delegate { new ProfileBackups(profile, profile + "\\child", delegate { }); }, "overlap");
        Reject(delegate { new ProfileBackups(profile, profile + "\\..\\child", delegate { }); }, "relative segments");
        Directory.CreateDirectory(profile + "\\codex");
        Directory.CreateDirectory(emptyFolder);
        File.WriteAllText(file, "version 1");
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Reject(delegate { service.Create(); }, "exclusive file lock");
        Check(service.List().Count == 0 && Directory.GetDirectories(archives).Length == 0, "failed snapshot cleanup");

        var stopped = new ProfileBackups(profile, archives, delegate {
            if (Directory.Exists(archives) && Directory.GetDirectories(archives, ".creating-*").Length != 0)
                throw new IOException("fixture app restarted during snapshot");
        });
        Reject(delegate { stopped.Create(); }, "client restarted");
        Check(service.List().Count == 0, "no partial commit");
        string first = service.Create();
        Check(service.List().Count == 1 && service.List()[0] == first, "published snapshot");
        Reject(delegate { service.Restore(profile); }, "outside archive");
        Reject(delegate { service.Restore(first + "\\data"); }, "not a direct child");
        Reject(delegate { service.Restore(archives + "\\..\\backups\\" + Path.GetFileName(first)); }, "traversal");

        File.WriteAllText(file, "version 2");
        Directory.Delete(emptyFolder);
        string automatic = service.Restore(first);
        Check(File.ReadAllText(file) == "version 1" && Directory.Exists(emptyFolder), "restored content and empty folder");
        Check(service.List().Count == 2 && service.List()[0] == automatic, "automatic snapshot newest");
        service.Restore(automatic);
        Check(File.ReadAllText(file) == "version 2" && !Directory.Exists(emptyFolder), "automatic snapshot usable");
        Check(checks >= 10, "closed state checked repeatedly");

        bool afterMove = false;
        var rollback = new ProfileBackups(profile, archives, delegate {
            if (!Directory.Exists(profile))
            {
                afterMove = true;
                throw new IOException("fixture failure between renames");
            }
        });
        Reject(delegate { rollback.Restore(first); }, "failed commit");
        Check(afterMove && File.ReadAllText(file) == "version 2", "rollback restored the original");
        Check(Directory.GetDirectories(root, ".dual-*").Length == 0, "rollback cleanup");
        string missing = root + "\\fresh";
        var fresh = new ProfileBackups(missing, archives, delegate { });
        Check(String.IsNullOrEmpty(fresh.Restore(first)), "first install has no automatic snapshot");
        Check(File.ReadAllText(missing + "\\codex\\sample.txt") == "version 1", "first install");

        // A 230-character file name fits NTFS but takes the full path beyond MAX_PATH.
        string suffix = "\\codex\\" + new String('a', 230) + ".txt";
        string longBackup = null;
        try
        {
            Put(profile + suffix, 42);
            longBackup = service.Create();
            var deep = new ProfileBackups(root + "\\deep", archives, delegate { });
            deep.Restore(longBackup);
            using (FileStream saved = FileAt(root + "\\deep" + suffix, false))
                Check(saved.ReadByte() == 42, "extended path roundtrip");
        }
        finally
        {
            DeleteFile(Long(profile + suffix));
            DeleteFile(Long(root + "\\deep" + suffix));
            if (longBackup != null) DeleteFile(Long(longBackup + "\\data" + suffix));
        }

        int before = service.List().Count;
        Put(first + "\\data\\codex\\sample.txt", 99);
        Reject(delegate { service.Restore(first); }, "damaged content");
        Check(File.ReadAllText(file) == "version 2" && service.List().Count == before, "validated before replacement");
        Put(first + "\\snapshot.txt", 0);
        Check(!service.List().Contains(first), "invalid manifest");

        // Symlink creation needs Developer Mode or SeCreateSymbolicLinkPrivilege.
        // This optional case never changes privileges or machine settings.
        string link = profile + "\\codex\\linked";
        if (CreateSymbolicLink(link, missing, 3))
        {
            try { Reject(delegate { service.Create(); }, "directory symlink"); }
            finally { Directory.Delete(link); }
            Check(File.ReadAllText(missing + "\\codex\\sample.txt") == "version 1", "external target unchanged");
        }
    }

    private static string Long(string path) { return @"\\?\" + path; }
    private static FileStream FileAt(string path, bool write)
    {
        SafeFileHandle file = CreateFile(Long(path), write ? 0x40000000u : 0x80000000u, 1,
            IntPtr.Zero, write ? 2u : 3u, 0, IntPtr.Zero);
        if (file.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        return new FileStream(file, write ? FileAccess.Write : FileAccess.Read);
    }
    private static void Put(string path, byte value)
    {
        using (FileStream file = FileAt(path, true)) file.WriteByte(value);
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool DeleteFile(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool CreateSymbolicLink(string path, string target, uint flags);
}

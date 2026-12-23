using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32.SafeHandles;

sealed class Finding
{
    public string Full { get; init; }
    public long Bytes { get; init; }
    public DateTime Stamp { get; init; }
    public DateTime Access, Created;
    public long Allocated;
    public bool Folder, LowReuse;
    public bool Marked { get; set; }
    public bool Eligible { get; set; }
    public Finding Keeper;
    public string Digest;
    public string Name => Path.GetFileName(Full);
    public string Size => Entry.Format(Bytes);
    public string Volume => Path.GetPathRoot(Full).TrimEnd('\\');
    public string Detail => Keeper != null ? "Extra copy" : LowReuse ? "Old download" : Folder ? "Folder" : Stamp.ToLocalTime().ToString("dd MMM yyyy");
    public string Reason => Keeper != null ? "SHA-256 match. Keep this copy in place\n" + Keeper.Full :
        Access == default ? $"{(Folder ? "Folder" : "File")}  ·  Last modified {Stamp.ToLocalTime():dd MMM yyyy}" :
        $"Last access {Access.ToLocalTime():dd MMM yyyy}   ·   Modified {Stamp.ToLocalTime():dd MMM yyyy}   ·   Created {Created.ToLocalTime():dd MMM yyyy}" +
        (LowReuse ? "\nOlder installer or archive in Downloads. Check for anything unique before recycling." : "");
}
sealed class SpaceReport
{
    public List<Finding> Copies = new(), Old = new(), Matches = new();
    public int Skipped, Visited, Groups;
    public string Scope;
    public long Savings => Copies.Sum(x => x.Allocated);
    public long Possible => Old.Sum(x => x.Allocated);
    public string Summary => $"{Copies.Count:N0} extra copies · {Entry.Format(Savings)} estimated savings\n{Old.Count:N0} other inactive files · {Entry.Format(Possible)} to review";
}

static partial class Cleanup
{
    static readonly HashSet<string> excluded = new(StringComparer.OrdinalIgnoreCase){
        "Windows","Program Files","Program Files (x86)","ProgramData","AppData","Recovery","System Volume Information",
        "$Recycle.Bin","WindowsApps","WpSystem","MSOCache","Program Files (Arm)","Windows.old","PerfLogs",
        "node_modules","__pycache__","venv","site-packages","OneDrive","iCloudDrive","iCloud Photos","Dropbox","Google Drive","$WinREAgent"};
    static readonly HashSet<string> packages = new(StringComparer.OrdinalIgnoreCase) { ".zip", ".rar", ".7z", ".tar", ".gz", ".msi", ".exe", ".iso", ".msix", ".dmg", ".cab" };
    static readonly string[] protectedTrees = new[]{
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetEnvironmentVariable("OneDrive"),Environment.GetEnvironmentVariable("OneDriveCommercial"),
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)
    }.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
    internal static bool Restricted(string path, string name, FileAttributes attrs)
    {
        if ((attrs & (FileAttributes.System | FileAttributes.Hidden | FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x440000)) != 0) return true;
        if (name.StartsWith('.') || name.StartsWith('$') || excluded.Contains(name) || name.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase)) return true;
        if ((attrs & FileAttributes.Directory) != 0 && protectedTrees.Contains(path, StringComparer.OrdinalIgnoreCase)) return true;
        return false;
    }
    static bool Local(DriveInfo d) => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && !d.VolumeLabel.Equals("Google Drive", StringComparison.OrdinalIgnoreCase);
    static bool Expected(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;
    public static List<string> Roots()
    {
        var roots = new List<string>();
        foreach (var d in DriveInfo.GetDrives()) try { if (Local(d)) roots.Add(d.Name); } catch (Exception e) when (Expected(e)) { }
        return roots;
    }
    internal static bool Fixed(string file) { try { return new DriveInfo(Path.GetPathRoot(file)).DriveType == DriveType.Fixed; } catch { return false; } }
    public static bool Safe(string path, bool folder = false, bool checkedDrive = false)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase)) return false;
            var root = Path.GetPathRoot(path);
            if (root.Length != 3 || (!checkedDrive && !Local(new DriveInfo(root))) || path.AsSpan(2).Contains(':')) return false;
            bool dir = folder;
            for (string p = path; p != root; p = Path.GetDirectoryName(p))
            {
                var attr = File.GetAttributes(p);
                if (Restricted(p, Path.GetFileName(p), attr) || dir != attr.HasFlag(FileAttributes.Directory)) return false;
                dir = true;
            }
            return folder || path != root;
        }
        catch { return false; }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Standard { public long Allocation, Length; public uint Links; public byte Pending, Directory; }
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out Standard result, int size);
    static long Check(SafeFileHandle h, Finding f)
    {
        if (!GetFileInformationByHandleEx(h, 1, out var s, Marshal.SizeOf<Standard>()) || s.Links != 1 || s.Pending != 0 || s.Directory != 0 ||
            s.Length != f.Bytes || s.Allocation < 0 || File.GetLastWriteTimeUtc(h) != f.Stamp)
            throw new IOException("File changed, has multiple links or is unavailable. Scan again.");
        return s.Allocation;
    }
    static FileStream Open(Finding f, bool checkedDrive = false)
    {
        if (!Safe(f.Full, false, checkedDrive)) throw new IOException("Protected, linked or unavailable file.");
        var stream = new FileStream(f.Full, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        try { f.Allocated = Check(stream.SafeFileHandle, f); return stream; } catch { stream.Dispose(); throw; }
    }
    static string Hash(FileStream input, byte[] buffer, CancellationToken ct, bool sample = false)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        if (sample)
        {
            foreach (long at in new[] { 0L, input.Length / 2 - 4096, input.Length - 8192 })
            {
                ct.ThrowIfCancellationRequested(); input.Position = at;
                input.ReadExactly(buffer, 0, 8192); h.AppendData(buffer, 0, 8192);
            }
        }
        else
        {
            int n; while ((n = input.Read(buffer, 0, buffer.Length)) > 0) { ct.ThrowIfCancellationRequested(); h.AppendData(buffer, 0, n); }
        }
        return Convert.ToHexString(h.GetHashAndReset());
    }
    static bool Downloads(string path) => path.Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase);
    static bool Package(Finding f) => Downloads(f.Full) && packages.Contains(Path.GetExtension(f.Full));
    internal static Entry AsEntry(Finding f)
    {
        var file = new Entry { Full = f.Full, Bytes = f.Bytes, Stamp = f.Stamp, Count = 1 };
        var next = file;
        for (var d = new FileInfo(f.Full).Directory; d != null; d = d.Parent)
        {
            next.Parent = new Entry { Full = d.FullName, Dirs = new(), Files = new() }; next = next.Parent;
        }
        return file;
    }
    internal static FileStream LockOld(Finding f)
    {
        if (!Safe(f.Full) || f.Folder || f.Keeper != null) throw new IOException("Protected, linked or missing item.");
        var lease = new FileStream(f.Full, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try { Check(lease.SafeFileHandle, f); return lease; }
        catch { lease.Dispose(); throw; }
    }
    internal static FileStream LockMatching(Finding f, bool keep, CancellationToken ct)
    {
        if (f.Folder || !Safe(f.Full)) throw new IOException("Protected, linked or missing file. Scan again.");
        var stream = new FileStream(f.Full, FileMode.Open, FileAccess.Read,
            keep ? FileShare.Read : FileShare.Read | FileShare.Delete, 65536, FileOptions.SequentialScan);
        try
        {
            Check(stream.SafeFileHandle, f);
            var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(262144);
            try
            {
                if (Hash(stream, buffer, ct) != f.Digest) throw new IOException("A copy changed. Scan again before recycling.");
            }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer, true); }
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }
    internal static FileStream ValidateCopies(Finding f)
    {
        var kept = f.Keeper == null ? null : Open(f.Keeper);
        try
        {
            using var source = Open(f);
            if (kept != null)
            {
                var buffer = new byte[262144];
                if (Hash(kept, buffer, default) != f.Digest || Hash(source, buffer, default) != f.Digest)
                    throw new IOException("The two copies no longer match. Run a new scan.");
            }
            return kept;
        }
        catch { kept?.Dispose(); throw; }
    }
    // Called only after a person approves the exact source and destination.
    public static async System.Threading.Tasks.Task Apply(Finding f, string destination, IntPtr owner)
    {
        if (f.Folder || !Safe(f.Full)) throw new IOException("Only regular files in local review locations can be changed here.");
        using var kept = await System.Threading.Tasks.Task.Run(() => ValidateCopies(f));
        if (!Safe(f.Full) || File.GetLastWriteTimeUtc(f.Full) != f.Stamp) throw new IOException("File changed. Scan again.");
        if (destination == null)
        {
            var file = AsEntry(f);
            Bin.Recycle(file, owner);
        }
        else
        {
            if (!Safe(Path.GetDirectoryName(destination), true) || Path.GetFileName(destination) != f.Name || File.Exists(destination) || Directory.Exists(destination))
                throw new IOException("Choose another local folder. Branch will not replace an existing item.");
            await System.Threading.Tasks.Task.Run(() => File.Move(f.Full, destination, false));
        }
        if (File.Exists(f.Full)) throw new IOException("The original file is still present. No change was recorded.");
    }
}

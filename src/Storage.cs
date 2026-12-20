using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;

class Entry
{
    string path;
    public string Full { get => path ?? Path.Combine(Parent.Full, Label); set => path = value; }
    public bool Pending;
    public static long Seen;
    public string Label;
    public bool PC => Full == "";
    public bool Root => !PC && Path.GetPathRoot(Full) == Full;
    public static Entry Computer() => new() { Full = "", Label = "This PC", Dirs = new(), Files = new() };
    public void Update(Entry e, int sign)
    {
        foreach (var p in Line())
        {
            p.Count += sign * e.Count; p.Bytes += sign * e.Bytes; p.Skipped += sign * e.Skipped;
            if (p.Dirs.Count > 1) p.Dirs.Sort((a, b) => b.Bytes != a.Bytes ? b.Bytes.CompareTo(a.Bytes) : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        }
    }
    public Entry Find(string path)
    {
        if (path.Equals(Full, StringComparison.OrdinalIgnoreCase)) return this;
        if (PC) return Dirs.FirstOrDefault(d => path.StartsWith(d.Full, StringComparison.OrdinalIgnoreCase))?.Find(path);
        if (!path.StartsWith(Root ? Full : Full + "\\", StringComparison.OrdinalIgnoreCase)) return null;
        Entry dir = this;
        foreach (var part in path.Substring(Full.Length).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            dir = dir.Dirs.FirstOrDefault(d => part.Equals(d.Name, StringComparison.OrdinalIgnoreCase));
            if (dir == null) break;
        }
        return dir;
    }
    public string Name => Label ?? (Path.GetFileName(Full) is { Length: > 0 } n ? n : Full);
    public long Bytes;
    public DateTime Stamp;
    public int Count, Skipped;
    public Entry Parent;
    public Snapshot.Segment Region;
    public int ContentStart, CachedChildren, CachedFiles;
    List<Entry> dirs, files;
    public List<Entry> Dirs { get => dirs ??= Region.Owner?.Children(this); set => dirs = value; }
    public List<Entry> Files { get => files ??= Region.Owner?.Direct(this); set => files = value; }
    public bool Folder => dirs != null || Region.Owner != null;
    public string Size => Format(Bytes);
    public string Caption => $"{Count:N0} file{(Count == 1 ? "" : "s")}";
    public static string Format(long n)
    {
        double v = n; int i = 0;
        while (v >= 1024 && i < 5) { v /= 1024; i++; }
        return v.ToString(i == 0 ? "N0" : v >= 100 ? "0" : v >= 10 ? "0.#" : "0.##") + " " + new[] { "B", "KB", "MB", "GB", "TB", "PB" }[i];
    }
    public IEnumerable<Entry> All(bool folders = false)
    {
        var stack = new Stack<Entry>(); stack.Push(this);
        while (stack.TryPop(out var dir))
        {
            foreach (var e in folders ? dir.Dirs : dir.Files) yield return e;
            for (int i = dir.Dirs.Count - 1; i >= 0; i--) stack.Push(dir.Dirs[i]);
        }
    }
    public IEnumerable<Entry> Line()
    {
        for (Entry e = this; e != null; e = e.Parent) yield return e;
    }
    public static bool Link(FileAttributes a) => (a & FileAttributes.ReparsePoint) != 0;
    public static Entry Scan(DirectoryInfo d, CancellationToken ct, Entry parent = null)
    {
        var t = new Entry { Parent = parent, Full = d.FullName, Dirs = new(), Files = new() };
        try
        {
            if (Link(d.Attributes)) throw new IOException("Select a local folder that isn't a link or cloud placeholder.");
            t.Stamp = d.LastWriteTimeUtc;
            foreach (var f in d.EnumerateFileSystemInfos())
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (Snapshot.IsIndex(f.FullName)) continue;
                    if (Link(f.Attributes) && f is DirectoryInfo) { t.Skipped++; continue; }
                    if (f is DirectoryInfo sub)
                    {
                        var child = Scan(sub, ct, t);
                        t.Dirs.Add(child); t.Count += child.Count; t.Bytes += child.Bytes; t.Skipped += child.Skipped;
                    }
                    else
                    {
                        var file = new Entry { Parent = t, Label = f.Name, Bytes = ((FileInfo)f).Length, Stamp = f.LastWriteTimeUtc, Count = 1 };
                        Interlocked.Increment(ref Seen); t.Files.Add(file); t.Count++; t.Bytes += file.Bytes;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { t.Skipped++; }
            }
        }
        catch (Exception ex) when (parent != null && ex is IOException or UnauthorizedAccessException) { t.Skipped++; }
        t.Dirs = t.Dirs.OrderByDescending(x => x.Bytes).ThenBy(x => x.Name).ToList();
        return t;
    }
}

static class Bin
{
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Operations
    {
        void Advise(); void Unadvise(); void SetOperationFlags(uint flags);
        void ProgressMessage(); void ProgressDialog(); void Properties();
        void SetOwnerWindow(IntPtr owner);
        void Apply(); void ApplyMany(); void Rename(); void RenameMany(); void Move(); void MoveMany(); void Copy(); void CopyMany();
        void DeleteItem(IntPtr item, IntPtr sink);
        void DeleteItems(); void NewItem(); void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IntPtr item);
    public static bool Allowed(Entry e)
    {
        if (e == null || e.PC || e.Root || e.Pending || e.Parent == null || e.Skipped > 0) return false;
        if (e.Line().Any(a => a.Name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase))) return false;
        var drive = new DriveInfo(Path.GetPathRoot(e.Full));
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed || drive.VolumeLabel == "Google Drive") return false;
        foreach (var key in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory })
        {
            string p = Environment.GetFolderPath(key);
            if (p.Length > 0 && (p.Equals(e.Full, StringComparison.OrdinalIgnoreCase) || p.StartsWith(e.Full + "\\", StringComparison.OrdinalIgnoreCase) || ((key == Environment.SpecialFolder.Windows || key == Environment.SpecialFolder.ProgramFiles || key == Environment.SpecialFolder.ProgramFilesX86 || key == Environment.SpecialFolder.CommonApplicationData) && e.Full.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)))) return false;
        }
        return true;
    }
    static void Validate(Entry e)
    {
        if (!Allowed(e) || e.Parent == null || e.Root || e.Skipped > 0 || new DriveInfo(Path.GetPathRoot(e.Full)).DriveType != DriveType.Fixed)
            throw new IOException("Only fully scanned items on local fixed drives can be recycled.");
        foreach (var ancestor in e.Line().Where(a => !a.PC && !a.Root))
        {
            var a = File.GetAttributes(ancestor.Full);
            if (Entry.Link(a) || a.HasFlag(FileAttributes.System) || a.HasFlag(FileAttributes.Directory) != ancestor.Folder)
                throw new IOException("Protected, linked or changed item. Refresh and try again.");
        }
        if (File.GetLastWriteTimeUtc(e.Full) != e.Stamp || (!e.Folder && new FileInfo(e.Full).Length != e.Bytes))
            throw new IOException("The item changed. Refresh before recycling.");
    }
    public static void Recycle(Entry e, IntPtr owner) => RecycleMany(new[] { e }, owner);
    public static void RecycleMany(IReadOnlyList<Entry> entries, IntPtr owner)
    {
        if (entries.Count == 0) return;
        foreach (var e in entries) Validate(e);
        Guid iid = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        Operations op = null;
        try
        {
            op = (Operations)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
            op.SetOwnerWindow(owner);
            // Recycle, warn on permanent deletion, disable connected-file handling and allow undo.
            op.SetOperationFlags(0x80000 | 0x4000 | 0x2000 | 0x40);
            foreach (var e in entries)
            {
                SHCreateItemFromParsingName(e.Full, IntPtr.Zero, ref iid, out var item);
                try { op.DeleteItem(item, IntPtr.Zero); } finally { Marshal.Release(item); }
            }
            op.PerformOperations(); op.GetAnyOperationsAborted(out bool aborted);
            if (aborted) throw new OperationCanceledException("Windows canceled the operation.");
        }
        finally { if (op != null) Marshal.ReleaseComObject(op); }
    }
}

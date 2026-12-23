using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

sealed class Entry
{
    string path;
    public string Full { get => path ?? Path.Combine(Parent.Full, Label); set => path = value; }
    public string Name => Label ?? (Full == "/" ? "Macintosh HD" : Path.GetFileName(Full));
    public Entry Parent;
    public string Label;
    public List<Entry> Dirs, Files;
    public int Count, Skipped;
    public long Bytes;
    public DateTime Stamp;
    public bool Folder => Dirs != null;
    public static long Seen;
    public static bool Link(FileAttributes a) => a.HasFlag(FileAttributes.ReparsePoint);
    public string Size => Format(Bytes);
    public static string Format(long bytes)
    {
        double n = bytes;
        int i = 0;
        while (n >= 1000 && i < 5) { n /= 1000; i++; }
        return n.ToString(n >= 100 || i == 0 ? "N0" : "0.#") + " " + new[]{"B","KB","MB","GB","TB","PB"}[i];
    }
    public IEnumerable<Entry> All(bool folders = false)
    {
        var todo = new Stack<Entry>();
        todo.Push(this);
        while (todo.TryPop(out var dir))
        {
            foreach (var e in dir.Files) yield return e;
            foreach (var e in dir.Dirs) { if (folders) yield return e; todo.Push(e); }
        }
    }
}

// Avoid counting the same APFS data volume twice, pseudo-filesystems and Branch's own data.
static class Snapshot
{
    internal static bool IsIndex(string path) => path is "/System/Volumes" or "/dev" or "/private/var/vm" or "/Volumes" ||
        path == MacPlatform.State || path.EndsWith("/.Trash", StringComparison.Ordinal) || path.EndsWith("/.Trashes", StringComparison.Ordinal);
}

internal static class MacPlatform
{
    public static string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string State = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Branch");
    internal static string ToolPath => Path.Combine(Home, ".local/bin") + ":/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin";
    internal static string Cli(string name)
    {
        foreach (string dir in ToolPath.Split(':'))
        {
            string path = Path.Combine(dir, name);
            if (File.Exists(path)) return path;
        }
        throw new IOException($"Install {name} and then return to Agent setup.");
    }
    public static void Open(string path, bool reveal = false)
    {
        var start = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
        if (reveal) start.ArgumentList.Add("-R");
        start.ArgumentList.Add(path);
        using var process = Process.Start(start);
    }

    // Foundation moves a single item to the correct volume's Trash. No permanent-delete fallback.
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] static extern nint objc_getClass(string name);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint StringCall(nint receiver, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint UrlCall(nint receiver, nint selector, nint value);
    [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern byte TrashCall(nint receiver, nint selector, nint url, nint result, nint error);
    public static void Trash(Entry file)
    {
        if (!OperatingSystem.IsMacOS() || !Review.Allowed(file)) throw new IOException("That item changed or is protected.");
        var manager = Send(objc_getClass("NSFileManager"), sel_registerName("defaultManager"));
        var path = StringCall(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), file.Full);
        var url = UrlCall(objc_getClass("NSURL"), sel_registerName("fileURLWithPath:"), path);
        if (url == 0 || TrashCall(manager, sel_registerName("trashItemAtURL:resultingItemURL:error:"), url, 0, 0) == 0)
            throw new IOException("Finder could not move this item to the Trash. Check its permissions.");
    }
}

record Copy(Entry Keep, Entry Extra, string Digest);
static class Review
{
    // Restrict changes and automatic content reads to ordinary, visible files in the home folder.
    internal static bool Candidate(Entry entry)
    {
        string full = entry.Full;
        if (!full.StartsWith(MacPlatform.Home + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return false;
        for (string path = full; path != MacPlatform.Home; path = Path.GetDirectoryName(path))
        {
            if (string.IsNullOrEmpty(path)) return false;
            string name = Path.GetFileName(path);
            if (name.StartsWith('.') || name is "Library" or "Applications" or "node_modules" ||
                name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".photoslibrary", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
    internal static bool Allowed(Entry entry)
    {
        if (!Candidate(entry)) return false;
        if (entry.Folder && Path.GetDirectoryName(entry.Full)==MacPlatform.Home &&
            entry.Name is "Desktop" or "Downloads" or "Documents" or "Pictures" or "Movies" or "Music" or "Public") return false;
        try
        {
            for (string path = entry.Full; path != MacPlatform.Home; path = Path.GetDirectoryName(path))
            {
                var attrs = File.GetAttributes(path);
                if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Offline | FileAttributes.Hidden)) != 0) return false;
            }
            if (entry.Folder) return Directory.Exists(entry.Full) && Directory.GetLastWriteTimeUtc(entry.Full) == entry.Stamp;
            var file = new FileInfo(entry.Full);
            return file.Exists && file.Length == entry.Bytes && file.LastWriteTimeUtc == entry.Stamp;
        }
        catch { return false; }
    }
    static string Digest(Entry file, CancellationToken ct)
    {
        if (!Allowed(file)) throw new IOException("A file changed or is unavailable.");
        using var stream = File.Open(file.Full, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(262144);
        try
        {
            int n;
            while ((n = stream.Read(buffer)) > 0) { ct.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, n); }
            if (stream.Length != file.Bytes || !Allowed(file)) throw new IOException("File changed.");
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer, true); }
    }
    internal static List<Copy> Duplicates(Entry folder, CancellationToken ct, long minimum = 1_000_000)
    {
        var found = new List<Copy>();
        foreach (var set in folder.All().Where(f => f.Bytes >= minimum && Candidate(f)).GroupBy(f => f.Bytes)
            .Where(g => g.Count() > 1).OrderByDescending(g => g.Key))
        {
            var keep = new Dictionary<string,Entry>();
            foreach (var file in set.OrderBy(f => f.Full.Contains("/Downloads/")).ThenBy(f => f.Full.Length).ThenBy(f => f.Full, StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    string hash = Digest(file, ct);
                    if (keep.TryGetValue(hash, out var first)) found.Add(new(first, file, hash));
                    else keep[hash] = file;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        return found;
    }
    internal static void Validate(Copy[] plan, CancellationToken ct)
    {
        var keepers = plan.Select(x => x.Keep.Full).ToHashSet(StringComparer.Ordinal);
        if (plan.Any(c => keepers.Contains(c.Extra.Full)) || plan.Select(c => c.Extra.Full).Distinct().Count() != plan.Length)
            throw new IOException("Invalid duplicate selection.");
        foreach (var group in plan.GroupBy(x => x.Keep))
        {
            var match = Digest(group.Key, ct);
            foreach (var copy in group)
                if (match != copy.Digest || Digest(copy.Extra, ct) != match)
                    throw new IOException("A copy changed. Scan again before moving anything.");
        }
    }
}

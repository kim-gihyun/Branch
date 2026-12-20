using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Text;

partial class Snapshot
{
    public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Branch", "Index");
    static string FileName(string root) => Path.Combine(Home, root[0] + "-v2.idx");
    const int Signature = 0x42524332;
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Ref(long Bytes, int Offset, int Parent);
    public readonly record struct Segment(Snapshot Owner, int Start, int End);
    public Ref[] Sorted;
    readonly FileStream stream;
    readonly BinaryReader reader;
    public Entry Root;
    public readonly DateTime Saved;
    public double Share;
    public string Free;
    readonly Dictionary<int, Entry> known = new();
    public static bool IsIndex(string p) => p.StartsWith(Home + "\\", StringComparison.OrdinalIgnoreCase) || p.Equals(Home, StringComparison.OrdinalIgnoreCase);
    public static List<Snapshot> Load()
    {
        var all = new List<Snapshot>();
        if (Directory.Exists(Home)) foreach (var p in Directory.GetFiles(Home, "?-v2.idx"))
        {
            try { all.Add(new Snapshot(p)); } catch { }
        }
        return all.OrderByDescending(x => x.Root.Bytes).ToList();
    }
    public static void Write(Entry root, double share, string free, CancellationToken ct)
    {
        Directory.CreateDirectory(Home);
        var dest = FileName(root.Full); var tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1048576))
            {
                using var writer = new BinaryWriter(fs, Encoding.UTF8, true);
                int Pos() => checked((int)fs.Position);
                writer.Write(Signature); writer.Write(0); writer.Write(DateTime.Now.Ticks); writer.Write(share); writer.Write(free); writer.Write(root.Full); writer.Write(root.Name);
                var records = new List<Ref>(root.Count);
                var offsets = new List<(int start, int end)>();
                int WriteDir(Entry dir, int parent)
                {
                    ct.ThrowIfCancellationRequested();
                    int at = Pos(); int i = offsets.Count; offsets.Add(default);
                    writer.Write(i); writer.Write(parent); writer.Write(dir.Root ? "" : dir.Name); writer.Write(dir.Stamp.Ticks); writer.Write(dir.Bytes); writer.Write(dir.Count); writer.Write(dir.Skipped); writer.Write(dir.Dirs.Count); writer.Write(dir.Files.Count);
                    foreach (var f in dir.Files)
                    {
                        records.Add(new(f.Bytes, Pos(), at));
                        writer.Write(f.Name); writer.Write(f.Stamp.Ticks); writer.Write(f.Bytes);
                    }
                    foreach (var child in dir.Dirs) WriteDir(child, at);
                    offsets[i] = (at, Pos());
                    return at;
                }
                WriteDir(root, 0);
                ct.ThrowIfCancellationRequested(); int table = Pos();
                writer.Write(offsets.Count);
                foreach (var x in offsets) writer.Write(x.end);
                records.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
                writer.Write(records.Count);
                fs.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(records)));
                fs.Position = 4; writer.Write(table);
            }
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(dest)) { File.Move(tmp, dest); return; }
            string prior = tmp + ".prior";
            File.Move(dest, prior);
            try { File.Move(tmp, dest); }
            catch { if (!File.Exists(dest)) File.Move(prior, dest); throw; }
            try { File.Delete(prior); } catch (IOException) { }
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    int[] ends;
    Snapshot(string file)
    {
        stream = new(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 16384, FileOptions.RandomAccess);
        reader = new(stream);
        if (reader.ReadInt32() != Signature) throw new InvalidDataException();
        int table = reader.ReadInt32(); Saved = new(reader.ReadInt64()); Share = reader.ReadDouble(); Free = reader.ReadString();
        var root = reader.ReadString(); var label = reader.ReadString(); int start = (int)stream.Position;
        if (root.Length != 3 || !Path.IsPathFullyQualified(root) || FileName(root) != file) throw new InvalidDataException();
        stream.Position = table; int count = reader.ReadInt32(); if (count <= 0 || count > stream.Length / 35) throw new InvalidDataException();
        ends = new int[count]; stream.ReadExactly(MemoryMarshal.AsBytes(ends.AsSpan()));
        count = reader.ReadInt32(); if (count < 0 || stream.Length - stream.Position != 16L * count) throw new InvalidDataException();
        Sorted = new Ref[count]; stream.ReadExactly(MemoryMarshal.AsBytes(Sorted.AsSpan()));
        Root = DirectoryAt(start, null, root); Root.Label = label;
    }
    Entry DirectoryAt(int offset, Entry parent = null, string root = null)
    {
        lock (reader)
        {
            if (known.TryGetValue(offset, out var existing)) return existing;
            stream.Position = offset; int id = reader.ReadInt32(), up = reader.ReadInt32();
            var name = reader.ReadString();
            var e = new Entry { Stamp = new DateTime(reader.ReadInt64(), DateTimeKind.Utc), Bytes = reader.ReadInt64(), Count = reader.ReadInt32(), Skipped = reader.ReadInt32(), Region = new Segment(this, offset, ends[id]) };
            e.CachedChildren = reader.ReadInt32(); e.CachedFiles = reader.ReadInt32(); e.ContentStart = (int)stream.Position;
            e.Parent = parent ?? (up > 0 ? DirectoryAt(up) : null);
            e.Full = root ?? Path.Combine(e.Parent.Full, name);
            known[offset] = e; return e;
        }
    }
    public List<Entry> Children(Entry e)
    {
        lock (reader)
        {
            var dirs = new List<Entry>(e.CachedChildren);
            if (e.CachedChildren == 0) return dirs;

            stream.Position = e.ContentStart;
            for (int i = 0; i < e.CachedFiles; i++) { var len = reader.Read7BitEncodedInt(); stream.Position += len + 16; }
            int pos = (int)stream.Position;
            for (int i = 0; i < e.CachedChildren; i++)
            {
                var sub = DirectoryAt(pos, e); dirs.Add(sub); pos = sub.Region.End;
            }
            return dirs;
        }
    }
    Entry NextFile(Entry parent) => new() { ContentStart = (int)stream.Position, Label = reader.ReadString(), Stamp = new(reader.ReadInt64(), DateTimeKind.Utc), Bytes = reader.ReadInt64(), Count = 1, Parent = parent };
    public List<Entry> Direct(Entry e)
    {
        lock (reader)
        {
            stream.Position = e.ContentStart;
            var files = new List<Entry>(e.CachedFiles);
            for (int i = 0; i < e.CachedFiles; i++) files.Add(NextFile(e));
            return files;
        }
    }
    public Entry FileAt(Ref item)
    {
        lock (reader)
        {
            var dir = DirectoryAt(item.Parent);
            stream.Position = item.Offset; return NextFile(dir);
        }
    }
}
class Ranked : IReadOnlyList<Entry>
{
    public IEnumerator<Entry> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    readonly Snapshot[] owners;
    readonly int[] indexes;
    readonly byte[] drives;
    public int Count { get; }
    readonly List<Entry> extras = new();
    public Entry this[int index]
    {
        get
        {
            int k = indexes[index]; if (k < 0) return extras[~k];
            var s = owners[drives[index]]; return s.FileAt(s.Sorted[k]);
        }
    }
    public Ranked(Entry focus, bool ascending, CancellationToken token)
    {
        owners = focus.PC ? focus.Dirs.Select(d => d.Region.Owner).ToArray() : [focus.Region.Owner];
        var deltas = owners.Select(s => s.Changes(focus)).ToArray();
        foreach (var d in deltas) extras.AddRange(d.added);
        extras.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
        int capacity = focus.Count + extras.Count + 32;
        indexes = new int[capacity]; drives = new byte[capacity];
        int used = 0, next = 0;
        var cursors = new int[owners.Length];
        int begin = focus.PC ? 0 : focus.Region.Start, end = focus.PC ? int.MaxValue : focus.Region.End;
        while (true)
        {
            int best = -1; long size = -1;
            for (int i = 0; i < owners.Length; i++)
            {
                var items = owners[i].Sorted; int cur = cursors[i];
                if (cur < items.Length && items[cur].Bytes > size) { size = items[cur].Bytes; best = i; }
            }
            if (best < 0) break;
            int j = cursors[best]++;
            if ((j & 16383) == 0) token.ThrowIfCancellationRequested();
            var item = owners[best].Sorted[j];
            if (item.Parent < begin || item.Parent >= end) continue;
            var d = deltas[best]; if (d.hidden.Count != 0 && d.hidden.Contains(item.Offset)) continue;
            bool skip = false;
            for (int i = 0; i < d.ranges.Count; i++) { var r = d.ranges[i]; if (item.Parent >= r.Start && item.Parent < r.End) { skip = true; break; } }
            if (skip) continue;
            while (next < extras.Count && extras[next].Bytes >= size) indexes[used++] = ~next++;
            indexes[used] = j; drives[used++] = (byte)best;
        }
        while (next < extras.Count) indexes[used++] = ~next++;
        Count = used;
        if (ascending) { Array.Reverse(indexes, 0, Count); Array.Reverse(drives, 0, Count); }
    }
}

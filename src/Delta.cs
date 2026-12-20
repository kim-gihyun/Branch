using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

partial class Snapshot
{
    public static Snapshot Reload(string root) => new Snapshot(FileName(root));
    public static async Task Rebuild(DriveInfo drive, CancellationToken token)
    {
        var t = new Entry { Full = drive.Name, Label = drive.Name.TrimEnd('\\') + "   " + drive.VolumeLabel, Files = new(), Dirs = new() };
        var items = drive.RootDirectory.GetFileSystemInfos();
        foreach (var file in items.OfType<FileInfo>())
        {
            try
            {
                var f = new Entry { Parent = t, Label = file.Name, Bytes = file.Length, Stamp = file.LastWriteTimeUtc, Count = 1 };
                t.Files.Add(f); t.Update(f, 1);
            }
            catch (IOException) { t.Skipped++; }
        }
        bool google = drive.VolumeLabel == "Google Drive";
        var dirs = items.OfType<DirectoryInfo>().Where(d => !Entry.Link(d.Attributes)).ToList();
        t.Skipped += items.OfType<DirectoryInfo>().Count() - dirs.Count;
        await Parallel.ForEachAsync(dirs, new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = token }, (d, ct) =>
        {
            Entry child;
            if (google && d.Name.Equals("Other computers", StringComparison.OrdinalIgnoreCase))
            {
                child = new Entry { Full = d.FullName, Parent = t, Stamp = d.LastWriteTimeUtc, Dirs = new(), Files = new() };
                foreach (var computer in d.GetDirectories())
                {
                    child.Dirs.Add(new Entry { Full = computer.FullName, Parent = child, Stamp = computer.LastWriteTimeUtc, Dirs = new(), Files = new(), Skipped = 1 });
                    child.Skipped++;
                }
            }
            else child = Entry.Scan(d, ct, t);
            lock (t) { t.Dirs.Add(child); t.Update(child, 1); }
            return ValueTask.CompletedTask;
        });
        token.ThrowIfCancellationRequested();
        Write(t, 1 - (double)drive.TotalFreeSpace / drive.TotalSize, Entry.Format(drive.AvailableFreeSpace), token);
    }
    readonly HashSet<Entry> additions = new();
    readonly HashSet<int> removed = new();
    readonly List<Segment> ranges = new();
    public void Update(Entry parent, Entry old, Entry fresh)
    {
        lock (additions)
        {
            if (old?.Folder == true)
            {
                if (old.Region.Owner != null) ranges.Add(old.Region);
                additions.RemoveWhere(a => a == old || a.Line().Contains(old));
            }
            else if (old != null)
            {
                if (old.ContentStart > 0) removed.Add(old.ContentStart);
                additions.Remove(old);
            }
            if (fresh != null && parent.Region.Owner != null) additions.Add(fresh);
        }
    }
    public (HashSet<int> hidden, List<Segment> ranges, List<Entry> added) Changes(Entry focus, bool dirs = false)
    {
        lock (additions)
        {
            var more = new List<Entry>();
            foreach (var e in additions)
            {
                if (!focus.PC && !e.Line().Contains(focus)) continue;
                if (!e.Folder) { if (!dirs) more.Add(e); }
                else { if (dirs) more.Add(e); more.AddRange(e.All(dirs)); }
            }
            return (new(removed), new(ranges), more);
        }
    }
    public IEnumerable<Entry> Matching(Entry focus, string text, bool folders, CancellationToken token)
    {
        var changes = Changes(focus, folders);
        foreach (var e in Search(focus, text, folders, token))
        {
            int pos = e.Folder ? e.Region.Start : e.ContentStart;
            if (!changes.hidden.Contains(pos) && !changes.ranges.Any(r => pos >= r.Start && pos < r.End)) yield return e;
        }
        foreach (var e in changes.added) yield return e;
        if (!folders && text != "") foreach (var e in Changes(focus, true).added) yield return e;
    }
}

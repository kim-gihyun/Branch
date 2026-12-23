using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Threading;
using System.Threading.Tasks;

// Schedule folders across the entire tree, even when one top-level folder dominates.
internal static class FastScan
{
    internal static readonly int Width = Math.Clamp(Environment.ProcessorCount, 3, 12);
    static readonly SemaphoreSlim Extra = new(Width - 1);
    internal static void Walk<T>(IEnumerable<T> roots, Action<T, Action<T>> visit, CancellationToken ct)
    {
        var wave = new List<T>(roots);
        while (wave.Count != 0)
        {
            ct.ThrowIfCancellationRequested();
            var next = new List<T>();
            int slots = 1;
            while (slots < Math.Min(wave.Count, Width) && Extra.Wait(0)) slots++;
            try
            {
                if (slots == 1)
                {
                    foreach (var folder in wave) { ct.ThrowIfCancellationRequested(); visit(folder, next.Add); }
                }
                else
                {
                    Parallel.ForEach(wave, new ParallelOptions { MaxDegreeOfParallelism = slots, CancellationToken = ct },
                        () => new List<T>(),
                        (item, _, local) => { visit(item, local.Add); return local; },
                        local => { lock (next) next.AddRange(local); });
                }
            }
            finally { if (slots > 1) Extra.Release(slots - 1); }
            wave = next;
        }
    }

    internal static FileSystemEnumerable<bool> Entries(string path, FileSystemEnumerable<bool>.FindTransform transform)
        => new(path, transform, new EnumerationOptions
        {
            AttributesToSkip = 0, RecurseSubdirectories = false, IgnoreInaccessible = false,
            ReturnSpecialDirectories = false, BufferSize = 32768
        });

    internal static Entry Read(DirectoryInfo dir, CancellationToken token, Entry parent)
    {
        var root = new Entry { Parent = parent, Full = dir.FullName, Dirs = new(), Files = new() };
        try
        {
            if (Entry.Link(dir.Attributes)) throw new IOException("Choose a folder that is not a link.");
            root.Stamp = dir.LastWriteTimeUtc;
        }
        catch (Exception ex) when (parent != null && ex is IOException or UnauthorizedAccessException)
        { root.Skipped = 1; return root; }

        if (Snapshot.IsIndex(root.Full)) return root;
        Walk(new[] { root }, (folder, enqueue) =>
        {
            try
            {
                bool ReadItem(ref FileSystemEntry e)
                {
                    token.ThrowIfCancellationRequested();
#if BRANCH_MAC
                    if (Entry.Link(e.Attributes)) { folder.Skipped++; return false; }
#endif
                    if (e.IsDirectory)
                    {
                        if (Entry.Link(e.Attributes)) { folder.Skipped++; return false; }
                        string path = e.ToFullPath();
                        if (Snapshot.IsIndex(path)) return false;
                        var child = new Entry { Full = path, Stamp = e.LastWriteTimeUtc.UtcDateTime, Parent = folder, Dirs = new(), Files = new() };
                        folder.Dirs.Add(child);
                        enqueue(child);
                    }
                    else
                    {
                        var f = new Entry { Label = e.FileName.ToString(), Bytes = e.Length, Parent = folder, Stamp = e.LastWriteTimeUtc.UtcDateTime, Count = 1 };
                        folder.Files.Add(f); folder.Count++; folder.Bytes += f.Bytes;
                    }
                    return true;
                }
                foreach (var _ in Entries(folder.Full, ReadItem)) { }
            }
            catch (Exception ex) when (folder.Parent != null && ex is IOException or UnauthorizedAccessException)
            { folder.Skipped++; }
            Interlocked.Add(ref Entry.Seen, folder.Count);
        }, token);

        void Total(Entry folder)
        {
            token.ThrowIfCancellationRequested();
            foreach (var d in folder.Dirs)
            {
                Total(d);
                folder.Count += d.Count; folder.Bytes += d.Bytes; folder.Skipped += d.Skipped;
            }
            if (folder.Dirs.Count > 1) folder.Dirs.Sort((a, b) =>
                a.Bytes != b.Bytes ? b.Bytes.CompareTo(a.Bytes) : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        }
        Total(root);
        return root;
    }
}

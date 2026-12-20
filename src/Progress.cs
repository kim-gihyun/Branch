using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

public partial class Main
{
    bool redraw;
    async Task ScanDrive(DriveInfo drive, CancellationToken ct)
    {
        Disk(drive); Watch(drive.Name);
        var pc = tree;
        string name = drive.Name.TrimEnd('\\');
        try { name += "   " + drive.VolumeLabel; } catch { }
        var volume = new Entry { Full = drive.Name, Label = name, Pending = true, Dirs = new(), Files = new(), Parent = pc };
        lock (gate) { pc.Dirs.Add(volume); }
        animateNext = true;
        Render();
        using var pool = new SemaphoreSlim(4);
        await Level(volume, drive.RootDirectory, ct, pool, name.Contains("Google Drive"));
    }
    async Task Level(Entry volume, DirectoryInfo dir, CancellationToken ct, SemaphoreSlim semaphore, bool split)
    {
        var pc = volume.Parent;
        try
        {
            var items = await Task.Run(() => dir.GetFileSystemInfos(), ct);
            ct.ThrowIfCancellationRequested();
            var dirs = items.OfType<DirectoryInfo>().Where(x => !Entry.Link(x.Attributes)).ToList();
            lock (gate)
            {
                volume.Skipped = items.OfType<DirectoryInfo>().Count() - dirs.Count;
                foreach (var f in items.OfType<FileInfo>())
                {
                    try
                    {
                        volume.Files.Add(new Entry { Parent = volume, Label = f.Name, Bytes = f.Length, Stamp = f.LastWriteTimeUtc, Count = 1 });
                        volume.Count++; volume.Bytes += f.Length; Interlocked.Increment(ref Entry.Seen);
                    }
                    catch { volume.Skipped++; }
                }
                pc.Update(volume, 1);
            }

            var jobs = dirs.Select(async d =>
            {
                if (split)
                {
                    var child = new Entry { Parent = volume, Full = d.FullName, Dirs = new(), Files = new(), Pending = true, Stamp = d.LastWriteTimeUtc };
                    lock (gate) { volume.Dirs.Add(child); }
                    redraw = true;
                    await Level(child, d, ct, semaphore, false);
                    return;
                }
                await semaphore.WaitAsync(ct);
                try
                {
                    var result = await Task.Run(() => Entry.Scan(d, ct, volume), ct);
                    ct.ThrowIfCancellationRequested();
                    lock (gate) { volume.Dirs.Add(result); volume.Update(result, 1); }
                    if (volume.Line().Contains(current)) redraw = true;
                }
                finally { semaphore.Release(); }
            }).ToArray();
            await Task.WhenAll(jobs);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var e in volume.Line()) e.Skipped++;
        }
        ct.ThrowIfCancellationRequested(); volume.Pending = false; redraw = true;
        if (volume.Root && disks.TryGetValue(volume.Full, out var info))
        {
            try { await Task.Run(() => Snapshot.Write(volume, info.Share, info.Free, ct), ct); }
            catch (IOException) { missed = true; }
        }
    }
}

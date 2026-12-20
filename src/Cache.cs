using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

public partial class Main
{
    bool indexed, updating;
    int version;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> replay = new(StringComparer.OrdinalIgnoreCase);
    string cacheNote;
    static Task<List<Snapshot>> preload;
    static Ranked firstRank;
    static void Prefetch()
    {
        preload = Task.Run(() =>
        {
            var indexes = Snapshot.Load();
            if (indexes.Count > 0)
            {
                var t = Entry.Computer();
                foreach (var s in indexes) { t.Dirs.Add(s.Root); t.Count += s.Root.Count; }
                firstRank = new Ranked(t, false, default);
            }
            return indexes;
        });
    }
    void Mount(List<Snapshot> loaded)
    {
        disks.Clear();
        tree = Entry.Computer();
        foreach (var index in loaded)
        {
            var item = index.Root; item.Parent = tree; tree.Dirs.Add(item); tree.Update(item, 1);
            disks[item.Full] = (0, index.Share, index.Free);
        }
        cacheNote = "Index " + loaded.Min(x => x.Saved).ToString("dd MMM HH:mm");
    }
    async void Boot(bool refresh = false)
    {
        scan.Cancel(); scan = new(); var ct = scan.Token;
        string target = refresh ? current?.Full : "";
        start = ""; missed = false; Unwatch(); replay.Clear();
        try
        {
            var stored = preload ?? Task.Run(Snapshot.Load); preload = null;
            var loaded = await stored; ct.ThrowIfCancellationRequested();
            if (loaded.Count == 0)
            {
                Start("", target); return;
            }
            loading = false; indexed = true; updating = true;
            Mount(loaded);
            current = null; Go(tree.Find(target ?? "") ?? tree, false); LiveState();
            await Task.Delay(140, ct);
            var drives = await Task.Run(() => DriveInfo.GetDrives().Where(d => d.DriveType != DriveType.Network && d.IsReady).ToArray(), ct);
            ct.ThrowIfCancellationRequested();
            foreach (var d in drives) Watch(d.Name);
            var present = loaded.Where(x => drives.Any(d => d.Name == x.Root.Full)).ToList();
            if (present.Count != loaded.Count)
            {
                Mount(present.Count == 0 ? loaded : present);
                if (present.Count == 0) { Start(""); return; }
                Go(tree.Find(current.Full) ?? tree, false);
            }
            await Task.WhenAll(drives.Select(async d =>
            {
                try
                {
                    await Task.Run(() => Snapshot.Rebuild(d, ct), ct);
                    ct.ThrowIfCancellationRequested();
                    var newer = await Task.Run(() => Snapshot.Reload(d.Name), ct);
                    ct.ThrowIfCancellationRequested();
                    while (changing || dialog) await Task.Delay(100, ct);
                    var keep = current.Full;
                    var old = tree.Dirs.FirstOrDefault(x => x.Full == d.Name);
                    if (old != null) { tree.Dirs.Remove(old); tree.Update(old, -1); }
                    newer.Root.Parent = tree; tree.Dirs.Add(newer.Root); tree.Update(newer.Root, 1);
                    disks[d.Name] = (0, newer.Share, newer.Free);
                    foreach (var path in replay.Keys.Where(p => p.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase))) changes.TryAdd(path, 0);
                    version++;
                    if (current.PC || keep.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        var active = tree.Find(keep) ?? tree;
                        if (current != active)
                        {
                            current = active; BuildTrail(active);
                        }
                        Render(); ShowList(false);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception err) { if (!ct.IsCancellationRequested) Fault(err); }
            }));
            ct.ThrowIfCancellationRequested(); updating = false; replay.Clear();
            cacheNote = "Index " + tree.Dirs.Min(x => x.Region.Owner.Saved).ToString("dd MMM HH:mm");
            LiveState();
        }
        catch (OperationCanceledException) { }
        catch { if (!ct.IsCancellationRequested) Start("", target); }
    }
    void RefreshAll()
    {
        if (start == "") Boot(true); else Start(start, current?.Full);
    }
    static IEnumerable<Entry> QueryCached(Entry dir, int m, string q, CancellationToken ct)
    {
        if (m == 1) return dir.Files;
        if (m == 2 && q == "") return dir.Dirs;
        if (dir.PC) return dir.Dirs.ToArray().SelectMany(d => QueryCached(d, m, q, ct)).Concat(q != "" ? dir.Dirs.ToArray().Where(d => d.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) : Enumerable.Empty<Entry>());
        var snap = dir.Region.Owner;
        if (snap == null) return m == 2 ? dir.All(true) : q == "" ? dir.All() : dir.All().Concat(dir.All(true));
        return snap.Matching(dir, q, m == 2, ct);
    }
}

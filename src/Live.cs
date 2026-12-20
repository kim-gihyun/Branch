using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;

class Program
{
    [STAThread] static void Main() { if (!UpdateEngine.LaunchCached()) global::Main.MainEntry(); }
}
public partial class Main
{
    readonly object gate = new();
    void Fault(Exception ex)
    {
        missed = true;
    }
    List<FileSystemWatcher> watches = new();
    ConcurrentDictionary<string, byte> changes = new(StringComparer.OrdinalIgnoreCase);
    volatile bool missed;
    int ticks;
    void Unwatch() { foreach (var w in watches) w.Dispose(); watches.Clear(); changes.Clear(); }
    void Watch(string path)
    {
        try
        {
            var watcher = new FileSystemWatcher(path) { IncludeSubdirectories = true, InternalBufferSize = 65536, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite };
            void Add(string p) { if (Snapshot.IsIndex(p)) return; if (updating && replay.Count < 30000) replay.TryAdd(p, 0); if (changes.Count < 20000) changes.TryAdd(p, 0); else missed = true; }
            watcher.Created += (_, a) => Add(a.FullPath); watcher.Changed += (_, a) => Add(a.FullPath);
            watcher.Deleted += (_, a) => Add(a.FullPath); watcher.Renamed += (_, a) => { Add(a.OldFullPath); Add(a.FullPath); };
            watcher.Error += (_, e) => Fault(e.GetException()); watches.Add(watcher); watcher.EnableRaisingEvents = true;
        }
        catch (Exception why) { Fault(why); }
    }
    void Disk(DriveInfo d) { try { disks[d.Name] = (d.TotalSize, 1.0 - (double)d.TotalFreeSpace / Math.Max(1, d.TotalSize), Entry.Format(d.AvailableFreeSpace)); } catch (Exception why) { Fault(why); } }
    async void Start(string path, string restore = null)
    {
        indexed = false; updating = false; version++; scan.Cancel(); scan = new(); var ct = scan.Token;
        Unwatch(); missed = false; loading = true; start = path; disks.Clear(); Entry.Seen = 0;
        tree = Entry.Computer(); current = null; Go(tree, false); animateNext = true; State.Text = "Scanning…"; Dot.Fill = B("Clay");
        try
        {
            if (path == "")
            {
                var drives = DriveInfo.GetDrives().Where(d => d.DriveType != DriveType.Network && d.IsReady).ToArray();
                await Task.WhenAll(drives.Select(d => ScanDrive(d, ct)));
            }
            else
            {
                Disk(new DriveInfo(Path.GetPathRoot(path))); Watch(path);
                var root = await Task.Run(() => Entry.Scan(new DirectoryInfo(path), ct), ct);
                ct.ThrowIfCancellationRequested(); tree = root;
            }
            ct.ThrowIfCancellationRequested(); loading = false;
            if (current == tree && restore != null && tree.Find(restore) is Entry r) Go(r, false);
            else if (path != "") Go(tree, false); else { Render(); ShowList(false); }
            LiveState();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!ct.IsCancellationRequested) { loading = false; missed = true; LiveState(); Warn(ex.Message); } }
    }
    void LiveState()
    {
        State.Text = missed ? "Refresh needed" : indexed ? (updating ? cacheNote + "   ·   Updating" : "Live   ·   " + cacheNote) : "Live";
        Dot.Fill = B(missed ? "Clay" : "Jade");
        State.ToolTip = missed ? "Some changes may be missing. Press F5 to rescan." : "Watching for file changes";
    }
    async void Tick()
    {
        if (loading)
        {
            var names = string.Join(", ", tree.Dirs.Where(d => d.Pending).Select(d => d.Full.TrimEnd('\\')));
            State.Text = $"Scanning {names}   ·   {Entry.Seen:N0} seen"; if (redraw) { redraw = false; Render(); ShowList(false); }
            if (dirty && !busy) ShowList(false); if (!tree.PC || tree.Dirs.All(d => d.Pending)) return;
        }
        if (dialog || changing || current == null) return;
        if (!loading) LiveState(); ticks++;
        if (dirty && ticks % (indexed ? 2 : 4) == 0) ShowList(false);
        if (changes.IsEmpty) return;
        changing = true; var token = scan.Token;
        try
        {
            var pending = tree.Dirs.Where(x => x.Pending).Select(x => x.Full).ToArray();
            var batch = changes.Keys.Where(p => !pending.Any(d => p.StartsWith(d, StringComparison.OrdinalIgnoreCase))).Take(800).OrderBy(p => p.Length).ToArray();
            foreach (var p in batch) changes.TryRemove(p, out _);
            var model = tree; int generation = version;
            var updates = await Task.Run(() =>
            {
                var rows = new List<(Entry parent, Entry old, Entry fresh)>();
                foreach (string p in batch)
                {
                    token.ThrowIfCancellationRequested();
                    var parent = model.Find(Path.GetDirectoryName(p) ?? ""); if (parent == null) continue;
                    var old = parent.Dirs.FirstOrDefault(x => x.Full.Equals(p, StringComparison.OrdinalIgnoreCase)) ?? parent.Files.FirstOrDefault(x => x.Name.Equals(Path.GetFileName(p), StringComparison.OrdinalIgnoreCase));
                    try
                    {
                        var a = File.GetAttributes(p);
                        Entry fresh;
                        if (a.HasFlag(FileAttributes.Directory))
                        {
                            if (old?.Folder == true && old.Full == p) continue;
                            if (Entry.Link(a)) continue;
                            fresh = Entry.Scan(new DirectoryInfo(p), token, parent);
                        }
                        else
                        {
                            var f = new FileInfo(p);
                            if (old != null && old.Full == p && old.Bytes == f.Length && old.Stamp == f.LastWriteTimeUtc) continue;
                            fresh = new Entry { Full = p, Parent = parent, Count = 1, Bytes = f.Length, Stamp = f.LastWriteTimeUtc };
                        }
                        rows.Add((parent, old, fresh));
                    }
                    catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                    {
                        if (old != null) rows.Add((parent, old, null));
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { if (old != null) Fault(ex); }
                }
                return rows;
            }, token);
            if (token.IsCancellationRequested || version != generation || updates.Count == 0) return;
            bool changed = false;
            lock (gate)
            {
                foreach (var (parent, old, fresh) in updates)
                {
                    if (tree.Find(parent.Full) != parent) continue;
                    if (old != null)
                    {
                        if (!(old.Folder ? parent.Dirs : parent.Files).Remove(old)) continue;
                        parent.Update(old, -1);
                    }
                    if (fresh != null) { (fresh.Folder ? parent.Dirs : parent.Files).Add(fresh); parent.Update(fresh, 1); }
                    if (indexed) parent.Line().FirstOrDefault(a => a.Region.Owner != null)?.Region.Owner.Update(parent, old, fresh);
                    if (parent.Line().Contains(current))
                    {
                        changed = true; dirty = true;
                        if (old != null) deltaRemove.Add(old);
                        if (fresh != null) deltaAdd.Add(fresh);
                    }
                }
            }
            if (tree.Find(current.Full) != current) { Go(current.Line().FirstOrDefault(x => tree.Find(x.Full) == x) ?? tree, false); return; }
            if (changed)
            {
                foreach (string d in disks.Keys.ToArray()) Disk(new DriveInfo(d));
                Render(); if (current.Count < 100000) ShowList(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception why) { Fault(why); }
        finally { changing = false; }
    }
}

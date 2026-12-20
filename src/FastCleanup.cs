using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

static partial class Cleanup
{
    [StructLayout(LayoutKind.Sequential)]
    struct Basic { public long Creation, Access, Write, Change; public uint Attributes; }
    [StructLayout(LayoutKind.Sequential)]
    struct Identity { public long Volume, Low, High; }
    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx")]
    static extern bool GetBasic(SafeFileHandle h, int kind, out Basic value, int length);
    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx")]
    static extern bool GetIdentity(SafeFileHandle h, int kind, out Identity value, int length);

    // Digest hints never authorize recycling. LockMatching and ValidateCopies always re-read content.
    static string Fingerprint(FileStream input, Finding f, string sample)
    {
        if (!GetBasic(input.SafeFileHandle, 0, out var b, Marshal.SizeOf<Basic>()) || b.Change <= 0 ||
            !GetIdentity(input.SafeFileHandle, 18, out var id, Marshal.SizeOf<Identity>()) || (id.Low == 0 && id.High == 0)) return null;
        var text = $"{id.Volume}/{id.High}/{id.Low}/{b.Creation}/{b.Write}/{b.Change}/{f.Bytes}/{sample}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    sealed class DigestCache
    {
        readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Branch", "digests-v1.bin");
        readonly Dictionary<string, string> previous = new();
        readonly ConcurrentDictionary<string, string> current = new();
        int entries;
        public DigestCache()
        {
            try
            {
                using var input = File.OpenRead(file);
                if (input.Length % 64 != 0 || input.Length > 6400000) return;
                var pair = new byte[64];
                while (input.Position < input.Length)
                {
                    input.ReadExactly(pair);
                    previous[Convert.ToHexString(pair, 0, 32)] = Convert.ToHexString(pair, 32, 32);
                }
            }
            catch (Exception e) when (Expected(e)) { }
        }
        public string Full(FileStream input, Finding f, string sample, byte[] buffer, CancellationToken ct)
        {
            var key = Fingerprint(input, f, sample);
            string digest;
            if (key == null || !previous.TryGetValue(key, out digest))
            {
                input.Position = 0;
                digest = Hash(input, buffer, ct);
            }
            if (key != null && Interlocked.Increment(ref entries) <= 100000) current[key] = digest;
            return digest;
        }
        public void Save()
        {
            if (current.IsEmpty) return;
            var tmp = file + "." + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (var output = File.Open(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    foreach (var p in current) { output.Write(Convert.FromHexString(p.Key)); output.Write(Convert.FromHexString(p.Value)); }
                File.Move(tmp, file, true);
            }
            catch (Exception e) when (Expected(e)) { }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }

    public static SpaceReport Analyze(IEnumerable<string> roots, long minimum, int days, Action<string> report, CancellationToken ct)
    {
        var paths = roots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var root in paths) if (!Safe(root, true)) throw new IOException("Choose a local review location.");
        var result = new SpaceReport { Scope = string.Join("   ", paths) };
        var cutoff = DateTime.UtcNow.AddDays(-days);
        var bags = new ConcurrentBag<List<Finding>>();
        using var local = new ThreadLocal<List<Finding>>(() => { var list = new List<Finding>(); bags.Add(list); return list; });
        long last = 0;
        bool Notify()
        {
            long now = Environment.TickCount64, seen = Interlocked.Read(ref last);
            return now - seen > 220 && Interlocked.CompareExchange(ref last, now, seen) == seen;
        }
        FastScan.Walk(paths, (path, enqueue) =>
        {
            int seen = 0, skipped = 0;
            var files = local.Value;
            bool Collect(ref FileSystemEntry item)
            {
                ct.ThrowIfCancellationRequested();
                if (!item.IsDirectory && (item.Length < minimum || item.Length == 0))
                {
                    if ((item.Attributes & (FileAttributes.System | FileAttributes.Hidden | FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x440000)) != 0 ||
                        item.FileName.StartsWith(".") || item.FileName.StartsWith("$")) skipped++;
                    else seen++;
                    return false;
                }
                string name = item.FileName.ToString(), full = item.ToFullPath();
                if (Restricted(full, name, item.Attributes)) { skipped++; return false; }
                if (item.IsDirectory) enqueue(full);
                else
                {
                    seen++;
                    files.Add(new Finding { Full = full, Bytes = item.Length, Stamp = item.LastWriteTimeUtc.UtcDateTime,
                        Access = item.LastAccessTimeUtc.UtcDateTime, Created = item.CreationTimeUtc.UtcDateTime });
                }
                return true;
            }
            try { foreach (var _ in FastScan.Entries(path, Collect)) { } }
            catch (Exception e) when (Expected(e)) { skipped++; }
            Interlocked.Add(ref result.Skipped, skipped);
            var n = Interlocked.Add(ref result.Visited, seen);
            if (Notify()) report($"Checking dates and sizes  ·  {n:N0} files");
        }, ct);
        var all = bags.SelectMany(x => x).ToArray();
        var matches = all.GroupBy(f => f.Bytes).Where(g => g.Count() > 1).SelectMany(g => g).OrderByDescending(f => f.Bytes).ToArray();
        const int threshold = 262144;
        var cache = new DigestCache();
        var options = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Min(6, FastScan.Width) };
        void ReadSet(Finding[] set, bool first)
        {
            int completed = 0;
            Parallel.ForEach(set, options, () => new byte[262144], (f, _, buffer) =>
            {
                try
                {
                    using var stream = Open(f, true);
                    if (f.Bytes <= threshold) f.Digest = Hash(stream, buffer, ct);
                    else
                    {
                        var sample = Hash(stream, buffer, ct, true);
                        f.Digest = first ? sample : cache.Full(stream, f, sample, buffer, ct);
                    }
                }
                catch (Exception e) when (Expected(e)) { f.Digest = ""; Interlocked.Increment(ref result.Skipped); }
                int n = Interlocked.Increment(ref completed);
                if (Notify()) report($"{(first ? "Comparing samples" : "Verifying matches")}  ·  {n:N0} of {set.Length:N0}");
                return buffer;
            }, _ => { });
        }
        ReadSet(matches, true);
        var candidates = matches.Where(f => f.Digest != "").GroupBy(f => (f.Bytes, f.Digest)).Where(g => g.Count() > 1).SelectMany(g => g).ToArray();
        ReadSet(candidates.Where(f => f.Bytes > threshold).ToArray(), false);
        var reserved = new HashSet<Finding>();
        foreach (var group in candidates.Where(f => f.Digest != "").GroupBy(f => (f.Bytes, f.Digest)).Where(g => g.Count() > 1))
        {
            var keep = group.OrderBy(x => Downloads(x.Full)).ThenByDescending(x => x.Access).ThenBy(x => x.Full.Length).ThenBy(x => x.Full, StringComparer.OrdinalIgnoreCase).First();
            result.Groups++;
            foreach (var f in group)
            {
                reserved.Add(f);
                if (f != keep) { f.Keeper = keep; result.Copies.Add(f); }
            }
        }
        var old = new ConcurrentBag<Finding>();
        Parallel.ForEach(all, options, f =>
        {
            if (f.Digest == "" || reserved.Contains(f) || f.Access.Year < 1980 || f.Created.Year < 1980 || f.Stamp.Year < 1980 ||
                f.Created > cutoff || f.Stamp > cutoff || f.Access > cutoff) return;
            try
            {
                if (Notify()) report($"Checking inactive files  ·  {old.Count:N0} found");
                if (f.Digest == null)
                {
                    if (!Safe(f.Full, false, true)) throw new IOException();
                    using var h = File.OpenHandle(f.Full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    f.Allocated = Check(h, f);
                }
                f.LowReuse = Package(f); old.Add(f);
            }
            catch (Exception e) when (Expected(e)) { Interlocked.Increment(ref result.Skipped); }
        });
        ct.ThrowIfCancellationRequested();
        result.Old = old.OrderByDescending(f => f.Bytes).ToList();
        foreach (var drive in result.Copies.GroupBy(f => f.Volume))
        {
            bool fixedDrive = Fixed(drive.First().Full);
            foreach (var f in drive) f.Eligible = fixedDrive;
        }
        cache.Save();
        return result;
    }
}

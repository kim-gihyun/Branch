using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

internal sealed class BatchPlan
{
    internal sealed record Line(bool Keep, string Full, string Size)
    {
        public string Label => Keep ? "Keep" : "Recycle";
        public string PathText => Full;
        public string SizeText => Size;
        public bool Retained => Keep;
    }
    public Finding[] Files { get; }
    public Finding[] Keepers { get; }
    public Line[] Lines { get; }
    public long Bytes { get; }
    public int RemainingExtras { get; }

    internal BatchPlan(IReadOnlyCollection<Finding> report, IEnumerable<Finding> marked)
    {
        Files = marked.ToArray();
        if (Files.Length == 0) throw new InvalidOperationException("Select at least one extra copy.");
        var rows = report.ToHashSet();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var protectedNames = report.Where(x => x.Keeper != null).Select(x => x.Keeper.Full).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Files)
        {
            if (!rows.Contains(f) || f.Keeper == null || f.Folder || f.Keeper.Folder || f.Keeper.Keeper != null ||
               string.IsNullOrEmpty(f.Digest) || f.Digest != f.Keeper.Digest || f.Bytes != f.Keeper.Bytes ||
               protectedNames.Contains(f.Full) || !names.Add(f.Full))
                throw new InvalidOperationException("Inconsistent group or selection. Run a new scan.");
        }
        var groups = Files.GroupBy(f => f.Keeper).ToArray();
        Keepers = groups.Select(g => g.Key).ToArray();
        Bytes = Files.Sum(f => f.Allocated);
        Lines = groups.SelectMany(g => g.Prepend(g.Key).Select(f => new Line(f == g.Key, f.Full, f.Size))).ToArray();
        var included = Keepers.ToHashSet();
        RemainingExtras = report.Count(f => included.Contains(f.Keeper)) - Files.Length;
    }

    // No file operation is queued until all members have passed the second read.
    // Hold each retained copy without delete or write sharing through the shell call.
    internal async Task Execute(Func<BatchPlan, bool> confirm, Action<IReadOnlyList<Entry>> recycle,
                                IProgress<int> progress, CancellationToken token)
    {
        if (!confirm(this)) return;
        var leases = new List<FileStream>();
        try
        {
            var entries = await Task.Run(() =>
            {
                int n = 0;
                var work = new List<Entry>(Files.Length);
                foreach (var f in Keepers.Concat(Files))
                {
                    token.ThrowIfCancellationRequested();
                    bool keep = f.Keeper == null;
                    if (!keep && !Cleanup.Fixed(f.Full)) throw new IOException("Only fixed local drives support recycling here.");
                    leases.Add(Cleanup.LockMatching(f, keep, token));
                    if (!keep) work.Add(Cleanup.AsEntry(f));
                    progress?.Report(++n);
                }
                return work;
            }, token);
            token.ThrowIfCancellationRequested();
            recycle(entries);
        }
        finally
        {
            foreach (var lease in leases) lease.Dispose();
        }
    }
}

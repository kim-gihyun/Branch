using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;

internal sealed record Suggestion(Asset File, Asset Keep, long Bytes, string Digest, string Reason)
{
    internal bool IsCopy => Keep!=null;
}

internal static class SpaceGoal
{
    internal static string Size(long n) => n>=1_000_000_000 ? $"{n/1e9:0.##} GB" : n>=1_000_000 ? $"{n/1e6:0.##} MB" : $"{n:N0} bytes";
    internal static long Target(string input)
    {
        if (string.IsNullOrWhiteSpace(input))return 0;
        if (!decimal.TryParse(input.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out var gb) &&
            !decimal.TryParse(input.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out gb))return 0;
        return gb is >=0.001m and <=100000m ? (long)(gb*1_000_000_000) : 0;
    }
    static string ExtraKind(Asset file)
    {
        if(file.Ext==".tsbuildinfo" || (file.Ext is ".pek" or ".cfa") && file.Folder.Contains("Media Cache",StringComparison.OrdinalIgnoreCase))
            return "Old build or media cache";
        if(file.Folder.Split(Path.DirectorySeparatorChar).Any(p=>p.Equals("Downloads",StringComparison.OrdinalIgnoreCase)) &&
            file.Ext is ".msi" or ".msix" or ".pkg" or ".dmg" or ".exe") return "Old installer candidate";
        return null;
    }
    static string CopyKind(Asset file) => file.Ext is ".pdf" or ".mp4" or ".png" or ".jpg" or ".csv" ?
        "Duplicate export" : "Duplicate file";
    internal static List<Suggestion> Scan(CancellationToken ct,Action<string> progress)
    {
        const long min=1_000_000;
        var result=new List<Suggestion>();
#if BRANCH_MAC
        progress("Looking for duplicate files in Home…");
        var assets=Connections.Scan(ct,progress).Where(f=>f.Bytes>=min).ToArray();
        var virtualRoot=new Entry {Files=assets.Select(a=>a.Entry()).ToList(),Dirs=new()};
        var excluded=new HashSet<string>();
        progress("Comparing file contents…");
        foreach(var pair in Review.Duplicates(virtualRoot,ct))
        {
            var file=new Asset(pair.Extra.Full,pair.Extra.Bytes,pair.Extra.Stamp);
            var keep=new Asset(pair.Keep.Full,pair.Keep.Bytes,pair.Keep.Stamp);
            excluded.Add(file.Full); excluded.Add(keep.Full);
            result.Add(new(file,keep,file.Bytes,pair.Digest,CopyKind(file)));
        }
        var cutoff=DateTime.UtcNow.AddDays(-180);
        foreach(var file in assets.Where(f=>!excluded.Contains(f.Full) && f.Stamp<cutoff))
        {
            ct.ThrowIfCancellationRequested();
            if(ExtraKind(file) is not string kind || !file.Current())continue;
            if(File.GetCreationTimeUtc(file.Full)>cutoff || File.GetLastAccessTimeUtc(file.Full)>cutoff)continue;
            result.Add(new(file,null,file.Bytes,null,kind));
        }
#else
        var report=Cleanup.Analyze(Connections.Roots(),min,180,progress,ct);
        static Asset AssetFor(Finding f)=>new(f.Full,f.Bytes,f.Stamp);
        foreach(var f in report.Copies.Where(f=>f.Eligible && f.Allocated>0))
        {
            var file=AssetFor(f);
            result.Add(new(file,AssetFor(f.Keeper),f.Allocated,f.Digest,CopyKind(file)));
        }
        foreach(var f in report.Old.Where(f=>f.Allocated>0))
        {
            var file=AssetFor(f);
            if (ExtraKind(file) is string kind)result.Add(new(file,null,f.Allocated,null,kind));
        }
#endif
        return result;
    }

    internal static List<Suggestion> Propose(IEnumerable<Suggestion> pool,long target,bool includeUnique)
    {
        var source=pool.Where(s=>s.Bytes>0).ToList();
        var keepers=source.Where(s=>s.IsCopy).Select(s=>s.Keep.Full).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var chosen=new List<Suggestion>();
        long remaining=target;
        foreach(var group in source.Where(s=>!keepers.Contains(s.File.Full) && (includeUnique||s.IsCopy))
            .OrderByDescending(s=>s.IsCopy).ThenByDescending(s=>s.Bytes).ThenBy(s=>s.File.Full,StringComparer.Ordinal)
            .DistinctBy(s=>s.File.Full,StringComparer.OrdinalIgnoreCase).GroupBy(s=>s.IsCopy))
        {
            if(remaining<=0)break;
            var picked=new List<Suggestion>();
            Suggestion nearestOver=null;
            long gap=remaining;
            foreach(var file in group)
            {
                if(file.Bytes>gap){nearestOver=file;continue;}
                picked.Add(file);
                gap-=file.Bytes;
                if(gap==0)break;
            }
            if(gap>0 && nearestOver!=null)
            {
                picked.Add(nearestOver);
                gap-=nearestOver.Bytes;
                // Drop redundant small picks when an exact fit was unavailable.
                for(int i=picked.Count-2;i>=0;i--)
                {
                    if(gap+picked[i].Bytes>0)break;
                    gap+=picked[i].Bytes;
                    picked.RemoveAt(i);
                }
            }
            chosen.AddRange(picked);
            remaining=gap;
        }
        return chosen;
    }

    internal static void ValidateSelection(Suggestion[] plan)
    {
        var keep=plan.Where(f=>f.IsCopy).Select(f=>f.Keep.Full).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(plan.Length==0 || plan.Any(x=>keep.Contains(x.File.Full) || x.Bytes<=0 ||
            (x.IsCopy ? x.Keep.Bytes!=x.File.Bytes || string.IsNullOrEmpty(x.Digest) : ExtraKind(x.File)==null)) ||
            plan.Select(x=>x.File.Full).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=plan.Length)
            throw new IOException("Invalid selection. Build a fresh plan.");
    }

    // Recheck after the confirmation. No shell call occurs until the whole selection passes.
    internal static async Task Execute(Suggestion[] plan,bool confirmed,Action<Entry[]> recycle,CancellationToken token)
    {
        if(!confirmed)return;
        ValidateSelection(plan);
        var leases=new List<FileStream>();
        try
        {
            var entries=await Task.Run(()=>{
                var outgoing=new List<Entry>();
                var verified=new Dictionary<string,string>(StringComparer.Ordinal);
                void Check(Asset file,bool keep,string digest)
                {
                    token.ThrowIfCancellationRequested();
                    if(!file.Current())throw new IOException("A file changed or became unavailable. Rescan.");
#if BRANCH_MAC
                    if(digest!=null && file.Hash(token)!=digest)throw new IOException("A duplicate changed. Rescan.");
                    if(!keep)outgoing.Add(file.Entry());
#else
                    if(!Cleanup.Fixed(file.Full))throw new IOException("Only local fixed drives are eligible.");
                    var f=new Finding{Full=file.Full,Bytes=file.Bytes,Stamp=file.Stamp,Digest=digest};
                    leases.Add(digest!=null ? Cleanup.LockMatching(f,keep,token) : Cleanup.LockOld(f));
                    if(!keep)outgoing.Add(Cleanup.AsEntry(f));
#endif
                }
                foreach(var s in plan)
                {
                    if(s.IsCopy)
                    {
                        if(!verified.TryGetValue(s.Keep.Full,out var hash))
                        {
                            Check(s.Keep,true,s.Digest);
                            verified[s.Keep.Full]=s.Digest;
                        }
                        else if(hash!=s.Digest)throw new IOException("Inconsistent copies. Rescan.");
                    }
                    else
                    {
                        var cutoff=DateTime.UtcNow.AddDays(-180);
                        if(s.File.Stamp>cutoff || !s.File.Current() || File.GetCreationTimeUtc(s.File.Full)>cutoff ||
                            File.GetLastAccessTimeUtc(s.File.Full)>cutoff)throw new IOException("An old file is active again. Build a fresh plan.");
                    }
                    Check(s.File,false,s.Digest);
                }
                return outgoing.ToArray();
            },token);
            token.ThrowIfCancellationRequested();
            recycle(entries);
        }
        finally { foreach(var stream in leases)stream.Dispose(); }
    }
}

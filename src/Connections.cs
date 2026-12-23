using System;
using System.IO;
using System.IO.Enumeration;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;

internal sealed record Asset(string Full, long Bytes, DateTime Stamp)
{
    public string Name => Path.GetFileName(Full);
    public string Folder => Path.GetDirectoryName(Full);
    public string Ext => Path.GetExtension(Full).ToLowerInvariant();
    public string Kind => Ext switch
    {
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".svg" or ".heic" or ".webp" or ".psd" or ".ai" or ".fig" or ".blend" or ".stl" or ".step" or ".dwg" or ".dxf" => "Design",
        ".mp4" or ".mov" or ".wav" or ".m4a" or ".mp3" or ".avi" or ".mkv" or ".aep" or ".prproj" => "Media",
        ".cs" or ".py" or ".js" or ".ts" or ".tsx" or ".jsx" or ".swift" or ".html" or ".css" or ".h" or ".cpp" or ".ino" or ".rs" or ".java" or ".m" or ".ipynb" or ".go" => "Code",
        ".csv" or ".xlsx" or ".tsv" or ".xls" or ".json" or ".mat" or ".parquet" => "Data",
        ".pdf" or ".txt" or ".md" or ".docx" or ".doc" or ".pptx" or ".ppt" or ".pages" or ".key" or ".rtf" or ".tex" or ".odt" => "Documents",
        _ => "Other"
    };
    internal Entry Entry() => new Entry { Full=Full, Bytes=Bytes, Stamp=Stamp, Count=1 };
    public bool Current()
    {
#if BRANCH_MAC
        return Review.Allowed(Entry());
#else
        if (!Cleanup.Safe(Full)) return false;
        var f = new FileInfo(Full);
        return f.Exists && f.Length==Bytes && f.LastWriteTimeUtc==Stamp;
#endif
    }
    internal string Hash(CancellationToken ct)
    {
        if (!Current()) throw new IOException("A file changed or is no longer accessible.");
        using var input=File.Open(Full,FileMode.Open,FileAccess.Read,FileShare.Read);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(262144);
        try
        {
            int n;
            while ((n=input.Read(buffer))>0) {ct.ThrowIfCancellationRequested();hash.AppendData(buffer,0,n);}
            if (!Current() || input.Length!=Bytes) throw new IOException("File changed while comparing.");
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally {System.Buffers.ArrayPool<byte>.Shared.Return(buffer,true);}
    }
}

internal sealed record FileCluster(string Title, string Evidence, Asset[] Members)
{
    internal readonly long Bytes=Members.Sum(f=>f.Bytes);
    internal readonly int Places=Members.Select(f=>f.Folder).Distinct().Count();
}
internal sealed record Relationship(Asset File,string Type,string Evidence);

internal static class Connections
{
    static readonly Regex Terms = new(@"[\p{L}\p{Nd}]+",RegexOptions.Compiled);
    static readonly Regex VersionSuffix = new(@"^(?:v(?:er(?:sion)?)?|rev(?:ision)?|draft|copy|final|edit|export|release|backup)\d*$|^\d+$",
        RegexOptions.IgnoreCase|RegexOptions.Compiled|RegexOptions.CultureInvariant);
    static readonly HashSet<string> Noise = new(("the and for from with this that new old my file files folder folders untitled copy " +
        "work working school home users documents pictures music videos movies desktop computer downloads download camera roll " +
        "chatgpt claude codex antigravity branch chatbots output outputs project projects personal archive archives backup backups " +
        "report reports assignment assignments presentation presentations notes note research design image images screenshot screenshots " +
        "data dataset datasets source sources code main temp tmp build testing test tests src dist bin obj library sample samples " +
        "final draft exports export editing assets media resources common public private tools install setup installer manual index readme " +
        "results script scripts example examples photo photos scan scans draft version updated slides slide summary document text " +
        "video audio page cover appendix analysis experiment model training figure figures table chapter meeting paper " +
        "draft document workbook spreadsheet package config license changelog node modules pdf docx xlsx jpg jpeg png zip csv " +
        "img dsc vid pexels whatsapp microsoft windows apple google default cache content system logs local shared team images archive " +
        "img raw user app apps output presentation letter personal screen shot edited").Split(' '),StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> ExtraSkip = new(new[]{"node_modules","Library","Applications","Pods","Cache","Caches","AppData","site-packages","__pycache__","venv","obj","bin","dist","bower_components","vendor","OneDrive","Dropbox","Google Drive"},StringComparer.OrdinalIgnoreCase);

    internal static string[] Roots()
    {
#if BRANCH_MAC
        return new[]{MacPlatform.Home};
#else
        return Cleanup.Roots().Where(Cleanup.Fixed).ToArray();
#endif
    }
    internal static Asset[] Scan(CancellationToken ct, Action<string> progress)
    {
        var files=new ConcurrentBag<Asset>();
        int count=0;
        FastScan.Walk(Roots(), (path,enqueue)=>{
            try
            {
                bool Collect(ref FileSystemEntry entry)
                {
                    ct.ThrowIfCancellationRequested();
                    var attrs=entry.Attributes;
                    if ((attrs & (FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Offline|(FileAttributes)0x440000))!=0 ||
                        entry.FileName.StartsWith(".") || entry.FileName.StartsWith("$"))return false;
                    var name=entry.FileName.ToString();
                    var full=entry.ToFullPath();
#if !BRANCH_MAC
                    if (Cleanup.Restricted(full,name,attrs))return false;
#endif
                    if (entry.IsDirectory)
                    {
                        if (!ExtraSkip.Contains(name) && !name.EndsWith(".app",StringComparison.OrdinalIgnoreCase) &&
                            !name.EndsWith(".photoslibrary",StringComparison.OrdinalIgnoreCase)) enqueue(full);
                    }
                    else if (entry.Length>0)
                    {
                        files.Add(new Asset(full,entry.Length,entry.LastWriteTimeUtc.UtcDateTime));
                        int n=Interlocked.Increment(ref count);
                        if(n%25000==0)progress($"Reading names   ·   {n:N0} files");
                    }
                    return false;
                }
                foreach(var _ in FastScan.Entries(path,Collect)) { }
            }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        },ct);
        return files.ToArray();
    }
    internal static string Stem(string name)
    {
        var parts=Terms.Matches(Path.GetFileNameWithoutExtension(name).ToLowerInvariant()).Select(m=>m.Value).ToList();
        while (parts.Count>1 && VersionSuffix.IsMatch(parts[^1])) parts.RemoveAt(parts.Count-1);
        return string.Join(" ",parts);
    }
    static readonly string UserName=Environment.UserName;
    static bool Meaningful(string key) => key.Length is >=3 and <=36 && key.Any(char.IsLetter) && !Noise.Contains(key) &&
        !VersionSuffix.IsMatch(key) && !key.Equals(UserName,StringComparison.OrdinalIgnoreCase) &&
        !Guid.TryParse(key,out _) && !(key.Length>10 && key.All(char.IsAsciiHexDigit));

    internal static List<FileCluster> Projects(IEnumerable<Asset> files,CancellationToken token)
    {
        // Group by distinctive shared terms. No file contents or cloud calls are needed.
        var buckets=new Dictionary<string,List<Asset>>(StringComparer.Ordinal);
        foreach(var f in files)
        {
            token.ThrowIfCancellationRequested();
            if(f.Kind=="Other")continue;
            var keys=new HashSet<string>();
            foreach(var term in Stem(f.Name).Split(' ').Where(Meaningful).Take(5))keys.Add(term);
            var folder=f.Folder;
            for(int i=0;i<2 && !string.IsNullOrEmpty(folder);i++,folder=Path.GetDirectoryName(folder))
                foreach(Match m in Terms.Matches(Path.GetFileName(folder).ToLowerInvariant()))
                    if(Meaningful(m.Value)) keys.Add(m.Value);
            foreach(var k in keys)
            {
                if(!buckets.TryGetValue(k,out var set))buckets[k]=set=new();
                if(set.Count<=2500)set.Add(f);
            }
        }
        var suggestions=new List<(int Score,FileCluster Cluster)>();
        foreach(var (key,set) in buckets)
        {
            token.ThrowIfCancellationRequested();
            if(set.Count<2 || set.Count>2500)continue;
            int folders=set.Select(f=>f.Folder).Distinct().Count();
            int kinds=set.Select(f=>f.Kind).Distinct().Count();
            int named=set.Count(f=>f.Name.Contains(key,StringComparison.OrdinalIgnoreCase));
            if(folders<2 || (named==0 && (kinds<2 || set.Count<3)) || (folders>100 && named<2))continue;
            var title=char.ToUpperInvariant(key[0])+key.Substring(1);
            var cluster=new FileCluster(title,$"Shared “{key}” in file or folder names",set.OrderByDescending(f=>f.Stamp).ThenBy(f=>f.Full,StringComparer.Ordinal).ToArray());
            suggestions.Add((kinds*8+Math.Min(8,folders)*3+Math.Min(12,named)*3+(named>0?20:0),cluster));
        }
        var result=new List<FileCluster>();
        var covered=new HashSet<string[]>(new SameSet());
        foreach(var (_,c) in suggestions.OrderByDescending(x=>x.Score).ThenBy(x=>x.Cluster.Title,StringComparer.Ordinal))
        {
            if(!covered.Add(c.Members.Select(f=>f.Full).ToArray()))continue;
            result.Add(c);
        }
        return result;
    }

    sealed class SameSet : IEqualityComparer<string[]>
    {
        public bool Equals(string[] a,string[] b)=>a.SequenceEqual(b);
        public int GetHashCode(string[] paths)=>HashCode.Combine(paths.Length,paths[0],paths[^1]);
    }

    static bool CanCompare(Asset f) => f.Bytes<=4_000_000 && Assistant.CanRead(f.Full);
    static string Excerpt(Asset f)
    {
        try {return CanCompare(f) && f.Current()?Assistant.Excerpt(f.Full):"";}
        catch (Exception ex) when(ex is not OutOfMemoryException){return "";}
    }
    static HashSet<string> Tokens(string s) => Terms.Matches(s.ToLowerInvariant()).Select(m=>m.Value).Where(x=>x.Length>=3).ToHashSet();
    internal static List<Relationship> Family(Asset source,Asset[] files,CancellationToken ct,Action<string> progress)
    {
        if(!source.Current())throw new IOException("Select a current, unprotected local file.");
        var results=new List<Relationship>();
        string stem=Stem(source.Name),sample=Excerpt(source);
        var words=Tokens(sample);
        var tags=stem.Split(' ').Where(Meaningful).ToHashSet();
        string digest=null;
        int checkedText=0,n=0;
        foreach(var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if(file.Full.Equals(source.Full,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))continue;
            if(file.Bytes==source.Bytes)
            {
                if(++n%25==1) progress($"Comparing matching sizes   ·   {n:N0}");
                digest??=source.Hash(ct);
                try
                {
                    if(digest==file.Hash(ct))
                    {results.Add(new(file,"Identical","Full SHA-256 match"));continue;}
                }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){continue;}
            }
            if(file.Kind=="Other" && file.Ext!=source.Ext)continue;
            var candidate=Stem(file.Name);
            bool same=stem.Length>1 && candidate==stem;
            bool shared=tags.Count>0 && candidate.Split(' ').Any(tags.Contains);
            bool nearby=file.Folder==source.Folder;
            if(file.Name.Length>5 && sample.Contains(file.Name,StringComparison.OrdinalIgnoreCase))
            {results.Add(new(file,"Referenced",$"Filename mentioned in {source.Name}"));continue;}
            if(same && (tags.Count>0 || nearby || stem.Length>9 || (stem.Length>=4 && source.Name.Length>stem.Length+source.Ext.Length)))
            {
                bool export=file.Ext!=source.Ext;
                results.Add(new(file,export?"Possible export":"Possible revision",export?"Same base name, different format":file.Stamp<source.Stamp?"Matching name · older timestamp":"Matching name · same or newer timestamp"));
                continue;
            }
            if(!nearby && !shared)continue;
            if(checkedText<250 && CanCompare(file))
            {
                checkedText++;
                var other=Excerpt(file);
                if(source.Name.Length>5 && other.Contains(source.Name,StringComparison.OrdinalIgnoreCase))
                {results.Add(new(file,"Referenced","Mentions the selected filename"));continue;}
                if(words.Count>=12)
                {
                    var comparison=Tokens(other);
                    int overlap=comparison.Count(words.Contains);
                    double fraction=overlap/(double)(words.Count+comparison.Count-overlap);
                    if(overlap>=12 && fraction>=.45){ results.Add(new(file,"Similar text",$"{fraction:P0} word overlap in excerpts"));continue; }
                }
            }
            if(shared && (nearby || candidate.Split(' ').Count(tags.Contains)>=2))
                results.Add(new(file,"Related name","Shared project terms"));
        }
        return results.OrderByDescending(f=>f.Type=="Identical").ThenByDescending(f=>f.File.Stamp).ThenBy(f=>f.File.Full).ToList();
    }
}

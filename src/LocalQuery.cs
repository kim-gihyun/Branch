using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Text.RegularExpressions;

enum Shelf { Copies, Inactive, Downloads, Find, Projects, DNA, Goal }
record LocalQuery(Shelf Tab, string Text = "", int Days = 180)
{
    public static LocalQuery Parse(string text)
    {
        string q = text.Replace('’', '\'').Trim().TrimEnd('?', '.').Trim();
        bool Has(string pattern) => Regex.IsMatch(q, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var quoted = Regex.Match(q, "[\"“]([^\"”]+)[\"”]");
        if (quoted.Success && Has(@"\b(find|search|locate|show|look for)\b")) return new(Shelf.Find, quoted.Groups[1].Value);
        if(Has(@"^(?:show(?: me)? |open )?(?:my )?(?:project constellations|projects)$"))return new(Shelf.Projects);
        if(Has(@"^(?:show(?: me)? |open )?(?:file dna|related files|versions of this file)$"))return new(Shelf.DNA);
        var goal=Regex.Match(q,@"\b(?:free(?: up)?|reclaim|clear|save)\s+(?:at least |about )?(\d+(?:[.,]\d+)?)\s*(?:gb|gigabytes?)\b",RegexOptions.IgnoreCase);
        if(goal.Success)return new(Shelf.Goal,goal.Groups[1].Value.Replace(',','.'));
        bool copies = Has(@"\b(dupes?|duplicat\w*|redundant files?|identical (files?|copies)|multiple copies|extra copies|same files?)\b");
        bool unused = Has(@"\b(unused|old files?|old downloads?|stale|inactive|rarely|seldom|haven.t (?:been )?(used|opened)|not (?:been )?(?:used|opened)|untouched|forgotten|unopened|no longer|don.t use|never use)\b");
        bool unlikely = Has(@"\b(unlikely|won.t (?:ever )?(use|need)|use again|probably (?:will not|won.t|never)|predict\w* (?:to |future |which )|old (?:installers?|archives?))\b");
        if (copies || unused || unlikely || Has(@"\b(clean ?up|free up|reclaim|save (?:disk )?(storage|space)|space (?:can|could) i (?:save|recover)|storage (?:can|could) i save|storage review)\b"))
        {
            var m = Regex.Match(q, @"\b(\d{1,4})\s*(days?|months?|years?)\b", RegexOptions.IgnoreCase);
            int days = m.Success ? Math.Clamp(int.Parse(m.Groups[1].Value) * (char.ToLowerInvariant(m.Groups[2].Value[0]) switch { 'y' => 365, 'm' => 30, _ => 1 }), 1, 3650) : 180;
            return new(copies ? Shelf.Copies : unused ? Shelf.Inactive : unlikely ? Shelf.Downloads : Shelf.Copies, "", days);
        }
        if (Has(@"\b(largest|biggest|heaviest|taking up (?:the )?(?:most )?space|using the most space)\b")) return new(Shelf.Find);
        var search = Regex.Match(q, @"^(?:(?:can|could|would) you |please )?(?:find|locate|search(?: (?:my |this |the )?(?:entire )?(?:pc|computer|drives?))?(?: for)?|look for|list|show(?: me)?|search:)\s+(?:me )?(?:(?:all|any|my|the) )?(?:(?:files?|folders?|documents?) (?:named|called|containing|matching|with|for) )?(.+)$", RegexOptions.IgnoreCase);
        if (!search.Success) return null;
        var term = Regex.Replace(search.Groups[1].Value, @"\s+(?:on|across|in|from) (?:my |this |the )?(?:entire |whole )?(?:computer|pc|drives?)$", "", RegexOptions.IgnoreCase).Trim();
        if (Regex.IsMatch(term, @"^[.]?[a-z0-9]{2,6} files?$", RegexOptions.IgnoreCase)) term = "." + term.Split(' ')[0].TrimStart('.');
        if (Regex.IsMatch(term, @"^(pdf|docx|jpg|png|zip|xlsx|pptx|mp4|csv)s?$", RegexOptions.IgnoreCase)) term = "." + term.TrimEnd('s', 'S');
        if (term.Equals("files", StringComparison.OrdinalIgnoreCase)) term = "";
        return new(Shelf.Find, term.Trim('"', '*', ' '));
    }
}
#if !BRANCH_MAC && !BRANCH_CHECKS
public partial class Main
{
    // Take a stable list of drives on the dispatcher. Search the snapshot on a worker.
    internal Func<CancellationToken, SpaceReport> MakeSearch(string term)
    {
        var roots = indexed && tree?.PC == true ? tree.Dirs.Where(e => e.Region.Owner != null).ToArray() : Array.Empty<Entry>();
        return ct =>
        {
            var drives = roots.Length > 0 ? roots : Snapshot.Load().Select(x => x.Root).ToArray();
            if (drives.Length == 0) throw new IOException("The first index is still being built. Try again once the drive scan finishes.");
            var r = new SpaceReport { Scope = string.Join("  ", drives.Select(x => x.Full)) };
            var heap = new PriorityQueue<Finding, long>();
            const int cap = 3000;
            foreach (var drive in drives)
            {
                ct.ThrowIfCancellationRequested();
                bool largest = term.Length == 0;
                IEnumerable<Entry> files = largest ? new Ranked(drive, false, ct).Take(cap) : drive.Region.Owner.Matching(drive, term, false, ct);
                if (largest) r.Visited += drive.Count;
                foreach (var e in files)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!largest)
                    {
                        if (!e.Name.Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
                        if (term.StartsWith('.') && !e.Name.EndsWith(term, StringComparison.OrdinalIgnoreCase)) continue;
                        r.Visited++;
                    }
                    if (heap.Count == cap) { heap.TryPeek(out _, out long smallest); if (e.Bytes <= smallest) continue; heap.Dequeue(); }
                    heap.Enqueue(new Finding { Full = e.Full, Bytes = e.Bytes, Stamp = e.Stamp, Folder = e.Folder }, e.Bytes);
                }
                r.Skipped += drive.Skipped;
            }
            r.Matches = heap.UnorderedItems.Select(p => p.Element).OrderByDescending(f => f.Bytes).ToList();
            return r;
        };
    }
}
#endif

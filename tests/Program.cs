// Synthetic paths only. These checks never call the Windows shell.
static void Check(bool test, string description)
{
    if (!test) throw new Exception(description);
    Console.WriteLine("PASS " + description);
}

static Finding FileRow(string id, string name, Finding keeper = null) => new()
{
    Full = @"V:\Demo\" + name, Digest = id, Bytes = 600, Allocated = 4096, Keeper = keeper, Folder = false
};

var a = FileRow("group1", "book");
var b = FileRow("group2", "notes");
var extras = new[] {
    FileRow("group1", "book 1", a),
    FileRow("group1", "book 2", a),
    FileRow("group2", "notes 1", b)
};
var all = new BatchPlan(extras, extras);
Check(!Bin.Allowed(new Entry { Full = @"V:\Demo\pending", Pending = true }), "pending scan cannot be recycled");
Check(all.Keepers.Length == 2 && all.Lines.Length == 5, "one keep row per group");
Check(all.Files.All(f => !all.Keepers.Contains(f)), "keeper paths are excluded");
Check(all.Bytes == 12288, "on-disk sum excludes retained copies");
var partial = new BatchPlan(extras, extras.Take(1));
Check(partial.RemainingExtras == 1 && partial.Keepers.Length == 1, "partial selection");
bool rejected = false;
try { _ = new BatchPlan(extras, new[] { a }); }
catch (InvalidOperationException) { rejected = true; }
Check(rejected, "direct keeper selection refused");

var alias = FileRow("group1", "BOOK", a);
rejected = false;
try { _ = new BatchPlan(new[] { alias }, new[] { alias }); }
catch (InvalidOperationException) { rejected = true; }
Check(rejected, "case variant of a keeper refused");
var invoked = false;
await all.Execute(_ => false, _ => invoked = true, null, CancellationToken.None);
Check(!invoked, "declining submits no changes");
try { await all.Execute(_ => true, _ => invoked = true, null, new CancellationToken(true)); }
catch (OperationCanceledException) { }
Check(!invoked, "canceling verification submits no changes");

Check(AgentLogin.Arguments(Agents.Codex, true).SequenceEqual(new[] { "login" }), "Codex browser login");
Check(AgentLogin.Arguments(Agents.Claude, true).SequenceEqual(new[] { "auth", "login", "--claudeai" }), "Claude subscription login");
Check(AgentLogin.SignedIn(Agents.Codex, 0, "", "Logged in using ChatGPT"), "Codex sign-in on stderr");
Check(!AgentLogin.SignedIn(Agents.Codex, 0, "Logged in using an API key", "") && !AgentLogin.SignedIn(Agents.Codex, 1, "", "Logged in using ChatGPT"), "reject key and failed login");
Check(AgentLogin.SignedIn(Agents.Claude, 0, """{"loggedIn":true,"authMethod":"claude.ai"}""", ""), "Claude account sign-in");
Check(!AgentLogin.SignedIn(Agents.Claude, 0, """{"loggedIn":true,"authMethod":"api_key"}""", "") &&
    !AgentLogin.SignedIn(Agents.Claude, 0, "invalid", "") && !AgentLogin.SignedIn(Agents.Search, 0, "", ""), "reject wrong or malformed sign-in");
Check(Agents.ParseClaude("""{"result":"OK","is_error":false}""") == "OK", "Claude response");
Check(Agents.ParseClaude("""{"result":"error","is_error":true}""") == null, "Claude errors stay out of chat");
var psi = new System.Diagnostics.ProcessStartInfo();
psi.Environment["ANTHROPIC_API_KEY"] = "fixture";
Agents.ConfigureClaude(psi);
Check(!psi.Environment.ContainsKey("ANTHROPIC_API_KEY") && psi.ArgumentList[psi.ArgumentList.IndexOf("--tools") + 1] == "" &&
    psi.ArgumentList.Contains("--no-session-persistence"), "Claude explanation settings");
Check(Agents.IsModel("Ollama · example") && !Agents.IsModel(Agents.Search), "Ollama choice isolated from search");
Check(UpdateEngine.ParseTag("v1.2.3") == new Version(1, 2, 3), "stable version accepted");
Check(new[] { "v1.2.0-beta", "1.0.0", "v1.2.0/extra", "v1.2", "v1.2.3.4", "v01.2.3" }.All(s => UpdateEngine.ParseTag(s) == null), "invalid update tags rejected");
var prefs = Directory.CreateTempSubdirectory("branch-update-");
try
{
    var folder = Path.Combine(prefs.FullName, "Updates");
    var preference = Path.Combine(folder, "automatic.txt");
    Check(UpdateEngine.ReadAutomatic(preference), "automatic updates default on for a fresh profile");
    Directory.CreateDirectory(folder);
    Check(UpdateEngine.ReadAutomatic(preference), "automatic updates default on without a saved setting");
    File.WriteAllText(preference, "off");
    Check(!UpdateEngine.ReadAutomatic(preference), "explicit opt-out survives upgrade");
    using (File.Open(preference, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        Check(!UpdateEngine.ReadAutomatic(preference), "unreadable setting never enables automatic checks");
    File.WriteAllText(preference, "on");
    Check(UpdateEngine.ReadAutomatic(preference), "explicit opt-in survives upgrade");
    File.WriteAllText(preference, "unknown");
    Check(!UpdateEngine.ReadAutomatic(preference), "invalid setting leaves automatic checks off");
}
finally { prefs.Delete(true); }
var fixture = Directory.CreateTempSubdirectory("branch-scan-");
try
{
    for (int i = 1; i <= 32; i++)
    {
        var nested = fixture.CreateSubdirectory($"folder-{i}/nested");
        File.WriteAllBytes(Path.Combine(nested.FullName, "data.bin"), new byte[i]);
        File.WriteAllBytes(Path.Combine(nested.Parent.FullName, "empty.bin"), Array.Empty<byte>());
    }
    var tree = Entry.Scan(fixture, default);
    Check(tree.Count == 64 && tree.Bytes == 528 && tree.Dirs.Count == 32 && tree.Skipped == 0, "parallel scan totals");
    Check(tree.Dirs.First().Bytes == 32 && tree.Dirs.Last().Bytes == 1 && tree.All().Count() == 64, "nested folder order and contents");
    rejected = false;
    try { Entry.Scan(fixture, new CancellationToken(true)); }
    catch (OperationCanceledException) { rejected = true; }
    Check(rejected, "scan cancellation");
}
finally { fixture.Delete(true); }
Check(LocalQuery.Parse("Free up 10 GB") is { Tab:Shelf.Goal,Text:"10" } &&
    LocalQuery.Parse("reclaim 2.5 gigabytes") is {Tab:Shelf.Goal,Text:"2.5"} &&
    LocalQuery.Parse("Show my projects")?.Tab==Shelf.Projects && LocalQuery.Parse("Show file DNA")?.Tab==Shelf.DNA,"local insight commands");
Check(SpaceGoal.Target("10")==10_000_000_000 && SpaceGoal.Target("0.75")==750_000_000 &&
    SpaceGoal.Target("-1")==0 && SpaceGoal.Target("NaN")==0,"decimal GB target validation");
Asset Sample(string name,long bytes)=>new Asset(Path.Combine(@"D:\Example",name),bytes,DateTime.UtcNow);
Suggestion Dup(string name,long bytes)=>new(Sample(name,bytes),Sample(name+".keep",bytes),bytes,"fixture","duplicate");
var suggestions=new[]{Dup("massive",999),Dup("small",4),Dup("medium",6),new Suggestion(Sample(@"Downloads\setup.exe",15),null,15,null,"installer")};
Check(SpaceGoal.Propose(suggestions,10,false).Sum(x=>x.Bytes)==10,"avoid a large overshoot when smaller copies fit");
Check(SpaceGoal.Propose(suggestions.Skip(1),20,false).Sum(x=>x.Bytes)==10,"shortfall excludes unique files by default");
Check(SpaceGoal.Propose(suggestions.Skip(1),20,true).Sum(x=>x.Bytes)==25,"optional installer only fills a gap");
Check(SpaceGoal.Propose(suggestions.Concat(suggestions),2000,true).Count==4,"no repeated savings");
var badPlan=new[]{suggestions[0],new Suggestion(suggestions[0].Keep,Sample("k",999),999,"fixture","duplicate")};
rejected=false;
try{SpaceGoal.ValidateSelection(badPlan);}catch(IOException){rejected=true;}
Check(rejected,"protected keeper cannot enter a goal batch");
await SpaceGoal.Execute(suggestions[..1],false,_=>invoked=true,default);
Check(!invoked,"declining a space plan leaves the shell untouched");
var demo=Directory.CreateDirectory(Path.GetFullPath("branch-insights-"+Guid.NewGuid().ToString("N")));
try
{
    Asset Write(string name,string text)
    {
        string p=Path.GetFullPath(Path.Combine(demo.FullName,name)); Directory.CreateDirectory(Path.GetDirectoryName(p));
        File.WriteAllText(p,text);var fi=new FileInfo(p);return new Asset(p,fi.Length,fi.LastWriteTimeUtc);
    }
    const string doc="robotic payload testing platform measurement sensor voltage force design prototype autonomous vehicle acceleration stability controller";
    var origin=Write("Documents/Orion_report_final_v7.txt",doc);
    var copy=Write("Archive/unrelated.txt",doc);
    var revision=Write("Desktop/Orion report v3.txt","earlier content");
    var export=Write("Downloads/Orion_report.pdf","output bytes");
    var source=Write("Orion/main.ino","firmware");
    var reference=Write("Documents/Orion_brief.md","See Orion_report_final_v7.txt for details.");
    var near=Write("Documents/Orion_appendix.txt",doc+" calibration");
    var other=Write("Other/other.txt","unrelated");
    Asset[] index={origin,copy,revision,export,source,reference,near,other};
    var group=Connections.Projects(index,default).Single(c=>c.Title=="Orion");
    Check(group.Places>=4 && group.Members.Contains(source) && !group.Members.Contains(other),"cross-folder project with firmware and no unrelated item");
    Check(Connections.Stem("Orion_report_final_v7.txt")=="orion report","revision suffixes");
    if(!origin.Current()) Console.WriteLine("SKIP file verification fixtures under a protected path");
    else
    {
        var relatives=Connections.Family(origin,index,default,_=>{});
        Check(relatives.Single(x=>x.Type=="Identical").File==copy,"renamed duplicate verified by content");
        Check(relatives.Any(x=>x.File==revision && x.Type=="Possible revision") && relatives.Any(x=>x.File==export && x.Type=="Possible export"),"version and export evidence");
        Check(relatives.Any(x=>x.File==near && x.Type=="Similar text") && relatives.Any(x=>x.File==reference && x.Type=="Referenced"),"local excerpt comparison and filename references");
        string hash=origin.Hash(default);
        var plan=new[]{new Suggestion(copy,origin,copy.Bytes,hash,"duplicate")};
        bool simulated=false;
        await SpaceGoal.Execute(plan,true,rows=>simulated=rows.Length==1 && rows[0].Full==copy.Full,default);
        Check(simulated && File.Exists(copy.Full),"verified extra passed to a simulated recycle callback");
        File.WriteAllText(copy.Full,new string('x',doc.Length));File.SetLastWriteTimeUtc(copy.Full,copy.Stamp);
        simulated=false;rejected=false;
        try{await SpaceGoal.Execute(plan,true,_=>simulated=true,default);}catch(IOException){rejected=true;}
        Check(rejected && !simulated,"changed copy with same size and timestamp blocks entire plan");
    }
}
finally {demo.Delete(true);}
if (args.Length == 3)
{
    using var exe = File.OpenRead(args[0]);
    string signature = File.ReadAllText(args[1]);
    var version = Version.Parse(args[2]);
    Check(UpdateEngine.Verify(exe, version, signature), "release signed with pinned key");
    exe.Position = 0;
    Check(!UpdateEngine.Verify(exe, new Version(version.Major, version.Minor, version.Build + 1), signature), "substituted version rejected");
    using var other = new MemoryStream(new byte[] { 1, 2, 3 });
    Check(!UpdateEngine.Verify(other, version, signature), "substituted executable rejected");
}

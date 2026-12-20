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

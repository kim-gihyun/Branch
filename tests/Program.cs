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

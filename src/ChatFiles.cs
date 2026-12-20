using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

record OutputFile(string Source, string Full, string Project, long Bytes, DateTime Stamp)
{
    public string Name => Path.GetFileName(Full);
    public string Date => Stamp.ToString("dd MMM yyyy");
    public string Time => Stamp.ToString("HH:mm");
    public string Size => Entry.Format(Bytes);
    public Row Badge => new Row(new Entry { Full = Full }, null);
    string Tone => Source == "Claude" ? "Clay" : Source == "Codex" ? "Jade" : "Blue";
    public Brush Ink => Palette.Get(Tone + "Ink");
    public Brush Tint => Palette.Get(Tone + "Tint");
    public int Category => Path.GetExtension(Full).ToLowerInvariant() switch
    {
        ".pdf" or ".doc" or ".docx" or ".ppt" or ".pptx" or ".xls" or ".xlsx" or ".csv" or ".txt" or ".md" or ".rtf" or ".odt" => 1,
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".tiff" or ".heic" or ".svg" or ".webp" or ".mov" or ".mp4" or ".wav" or ".m4a" or ".mp3" => 2,
        ".zip" or ".rar" or ".7z" or ".tar" or ".gz" => 3,
        _ => 4
    };
    public bool CanOpen => Path.GetExtension(Full).ToLowerInvariant() is ".pdf" or ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".txt" or ".md" or ".docx" or ".xlsx" or ".pptx" or ".mp4" or ".mp3" or ".wav" or ".mov";
}
class OutputIndex
{
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Codex = Path.Combine(Docs, "Codex"),
        Claude = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "local-agent-mode-sessions"),
        Brain = Path.Combine(Home, ".gemini", "antigravity", "brain");
    public List<OutputFile> Files = new();
    public int Skipped;
    HashSet<string> ignore = new(StringComparer.OrdinalIgnoreCase) { "node_modules", "__pycache__", "venv", "obj", "coverage", "target", "browser_sandbox", "vendor", "bower_components" };
    CancellationToken token;
    IEnumerable<FileSystemInfo> Children(string dir)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var root = new DirectoryInfo(dir);
            if (!root.Exists || Entry.Link(root.Attributes)) return [];
            return root.GetFileSystemInfos().Where(f => !Entry.Link(f.Attributes) && !f.Name.StartsWith('.') && !f.Name.StartsWith("~$") && !ignore.Contains(f.Name)).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Skipped++; return []; }
    }
    IEnumerable<DirectoryInfo> Dirs(string dir) => Children(dir).OfType<DirectoryInfo>();
    void Collect(string source, string path, string project)
    {
        foreach (var x in Children(path))
        {
            token.ThrowIfCancellationRequested();
            if (x is DirectoryInfo dir) { Collect(source, dir.FullName, project + " / " + dir.Name); continue; }
            if (x is not FileInfo file || x.Name.EndsWith(".metadata.json", StringComparison.OrdinalIgnoreCase) || x.Name is "desktop.ini" or "Thumbs.db" or "package-lock.json" or "pnpm-lock.yaml" or "yarn.lock") continue;
            try { Files.Add(new(source, x.FullName, project, file.Length, x.LastWriteTime)); } catch (IOException) { Skipped++; }
        }
    }
    public OutputIndex(CancellationToken ct)
    {
        token = ct;
        foreach (var date in Dirs(Codex))
        {
            foreach (var project in Dirs(date.FullName))
                Collect("Codex", Path.Combine(project.FullName, "outputs"), project.Name + "   ·   " + date.Name);
        }
        foreach (var account in Dirs(Claude))
            foreach (var user in Dirs(account.FullName))
                foreach (var session in Dirs(user.FullName).Where(s => s.Name.StartsWith("local_")))
                    Collect("Claude", Path.Combine(session.FullName, "outputs"), "Cowork   ·   " + session.CreationTime.ToString("dd MMM yyyy") + "   ·   " + session.Name.Substring(6, Math.Min(6, session.Name.Length - 6)));
        foreach (var session in Dirs(Brain))
            Collect("Antigravity", session.FullName, "Session   ·   " + session.CreationTime.ToString("dd MMM yyyy") + "   ·   " + session.Name[..Math.Min(6, session.Name.Length)]);
        Files.Sort((a, b) => b.Stamp != a.Stamp ? b.Stamp.CompareTo(a.Stamp) : string.CompareOrdinal(a.Full, b.Full));
    }
}
public partial class ChatFiles : UserControl
{
    public event Action<string> Navigate;
    public event Action Back;
    readonly string[] sources = { "All outputs", "Claude", "Codex", "Antigravity" };
    readonly string[] sorts = { "Newest first", "Largest first", "Oldest first", "Name A–Z" };
    readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(15) };
    CancellationTokenSource job;
    int provider, order, category;
    readonly string[] kinds = { "All types", "Documents", "Media", "Archives", "Other files" };
    List<OutputFile> data = new();
    OutputFile FileRow => Results.SelectedItem as OutputFile;
    public ChatFiles()
    {
        InitializeComponent();
        ReturnMap.Click += (_, _) => Back?.Invoke();
        Reload.Click += (_, _) => Refresh();
        poll.Tick += (_, _) => Refresh();
        Reset.Click += (_, _) => Filter.Clear();
        Filter.TextChanged += (_, _) => Display();
        Results.SelectionChanged += (_, _) => Actions();
        Results.MouseDoubleClick += (_, a) => { if (ItemsControl.ContainerFromElement(Results, a.OriginalSource as DependencyObject) != null) Activate(); };
        Results.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Activate(); e.Handled = true; } };
        Open.Click += (_, _) => Activate(); Locate.Click += (_, _) => Reveal();
        Folder.Click += (_, _) => { if (FileRow is { } f) Navigate?.Invoke(Path.GetDirectoryName(f.Full)); };
        Copy.Click += (_, _) => { if (FileRow is { } f) Try(() => Clipboard.SetText(f.Full)); };
        Types.Click += (_, _) => Main.Options(Types, kinds, category, n => { category = n; Display(); });
        Ordering.Click += (_, _) => Main.Options(Ordering, sorts, order, n => { order = n; Display(); });
        foreach (var s in sources)
        {
            int i = Providers.Children.Count;
            var b = new Button { Margin = new Thickness(0, 1, 0, 1), Padding = new Thickness(9, 9, 9, 9) };
            b.Click += (_, _) => { provider = i; category = 0; Filter.Clear(); Sidebar(); Display(); };
            Providers.Children.Add(b);
        }
        Actions(); Sidebar();
    }
    public void Enter() { Visibility = Visibility.Visible; poll.Start(); Refresh(); }
    public void Leave() { Visibility = Visibility.Collapsed; poll.Stop(); job?.Cancel(); job = null; }
    public void Find() { Filter.Focus(); Filter.SelectAll(); }
    public async void Refresh()
    {
        if (job != null) return;
        var mine = job = new(); var ct = mine.Token;
        Reload.IsEnabled = false;
        try
        {
            var index = await Task.Run(() => new OutputIndex(ct), ct);
            if (ct.IsCancellationRequested) return;
            if (!data.SequenceEqual(index.Files) || data.Count == 0) { data = index.Files; Sidebar(); Display(true); }
            Sync.Text = (index.Skipped > 0 ? $"{index.Skipped} skipped   ·   " : "") + $"Updated {DateTime.Now:HH:mm:ss}\nChecks every 15 seconds";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!ct.IsCancellationRequested) { Sync.Text = "Refresh failed"; Sync.ToolTip = ex.Message; } }
        finally { if (job == mine) { job = null; Reload.IsEnabled = true; } }
    }
    void Sidebar()
    {
        for (int i = 0; i < sources.Length; i++)
        {
            var b = (Button)Providers.Children[i];
            b.Background = i == provider ? Palette.Get("Active") : Brushes.Transparent;
            var line = new Grid { Width = 166 };
            line.Children.Add(new TextBlock { Text = sources[i] });
            line.Children.Add(new TextBlock { Text = (i == 0 ? data.Count : data.Count(f => f.Source == sources[i])).ToString("N0"), HorizontalAlignment = HorizontalAlignment.Right, FontWeight = FontWeights.Normal });
            b.Content = line;
        }
        Title.Text = provider == 0 ? sources[0] : sources[provider] + " outputs";
        Scope.Text = new[] { "Saved files from Claude, Codex and Antigravity", "Cowork session outputs", "Dated project output folders", "Session artifacts and browser evidence" }[provider];
        Locations.Children.Clear();
        void Link(string label, string path)
        {
            if (!Directory.Exists(path)) return;
            var b = new Button { Content = label + "   →", ToolTip = path, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(7, 7, 7, 7), FontWeight = FontWeights.Normal };
            b.Click += (_, _) => Navigate?.Invoke(path);
            Locations.Children.Add(b);
        }
        if (provider is 0 or 1) Link("Claude sessions", OutputIndex.Claude);
        if (provider == 1) Link("Claude uploads", Path.Combine(OutputIndex.Home, ".claude", "uploads"));
        if (provider is 0 or 2) Link("Codex projects", OutputIndex.Codex);
        if (provider is 0 or 3) Link("Antigravity files", OutputIndex.Brain);
        if (provider == 3) Link("Documents workspace", OutputIndex.Docs);
        if (provider == 0) Link("ChatGPT projects", Path.Combine(OutputIndex.Docs, "ChatGPT"));
    }
    void Display(bool keep = false)
    {
        var q = Filter.Text.Trim();
        Prompt.Visibility = Filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Types.Content = kinds[category] + "  ▾";
        var filtered = data.Where(f => (category == 0 || f.Category == category) && (provider == 0 || f.Source == sources[provider]) && (q.Length == 0 || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || f.Project.Contains(q, StringComparison.OrdinalIgnoreCase) || f.Source.Contains(q, StringComparison.OrdinalIgnoreCase)));
        var list = (order switch { 1 => filtered.OrderByDescending(x => x.Bytes), 2 => filtered.OrderBy(x => x.Stamp), 3 => filtered.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase), _ => filtered }).ToList();
        Ordering.Content = sorts[order] + "  ▾";
        var prev = FileRow;
        Results.ItemsSource = list;
        if (keep && prev != null) Results.SelectedItem = list.FirstOrDefault(f => f.Full == prev.Full);
        if (!keep && list.Count > 0) Results.ScrollIntoView(list[0]);
        Notice.Text = list.Count == 0 ? "No matching outputs" : "";
        Summary.Text = $"{list.Count:N0} files   ·   {Entry.Format(list.Sum(f => f.Bytes))}";
        Actions();
    }
    void Actions()
    {
        Copy.IsEnabled = Locate.IsEnabled = Folder.IsEnabled = FileRow != null;
        Open.IsEnabled = FileRow?.CanOpen == true;
        Open.ToolTip = Open.IsEnabled ? "Open with the default viewer" : "Select a document, image or media file. Use Locate for other types.";
    }
    void Try(Action act) { try { act(); } catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Branch"); } }
    void Reveal() { if (FileRow is { } f) Try(() => Process.Start("explorer.exe", "/select,\"" + f.Full + "\"")); }
    void Activate()
    {
        if (FileRow is not { } f) return;
        if (!f.CanOpen) { Reveal(); return; }
        Try(() => { if (!File.Exists(f.Full)) throw new IOException("The file has moved. Refresh this list."); Process.Start(new ProcessStartInfo(f.Full) { UseShellExecute = true }); });
    }
}

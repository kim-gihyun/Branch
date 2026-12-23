using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

class Row(Entry e, Entry parent)
{
    public Entry Item => e;
    public string Full => e.Full;
    public string Name => e.Name;
    public string Size => e.Size;
    public string Detail => e.Folder ? e.Caption + (e.Skipped > 0 ? "  ·  Partial" : "") : e.Parent == parent ? e.Stamp.ToLocalTime().ToString("dd MMM yyyy   HH:mm") : e.Parent.Full;
    public string Kind
    {
        get
        {
            var s = e.Folder ? e.Root ? "VOL" : "DIR" : Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
            return s.Length == 0 ? "FILE" : s[..Math.Min(4, s.Length)];
        }
    }
    string Tone => Kind switch
    {
        "DIR" or "VOL" => "Clay",
        "PNG" or "JPG" or "JPEG" or "HEIC" => "Blue",
        "PDF" or "PPTX" => "Clay",
        "ZIP" or "RAR" or "7Z" => "Clay",
        "EXE" or "MSI" or "DLL" => "Blue",
        "MOV" or "MP4" => "Clay",
        _ => "Jade"
    };
    public Brush Ink => Palette.Get(Tone + "Ink");
    public Brush Tint => Palette.Get(Tone + "Tint");
}
public partial class Main : Window
{
    Entry tree, current;
    Stack<string> history = new();
    int mode, order;
    Dictionary<string, (long Capacity, double Share, string Free)> disks = new();
    CancellationTokenSource scan = new(), query = new();
    bool loading, changing, dirty, dialog;
    string start = "";
    Entry Selected => (Rows.SelectedItem as Row)?.Item;
    DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(100) };
    [STAThread]
    public static void MainEntry()
    {
        Launch();
    }
    public Main()
    {
        Palette.Start(); InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 30); Height = Math.Min(Height, SystemParameters.WorkArea.Height - 30);
        void Place(string title, string code, Func<string> path)
        {
            var b = new Button { DataContext = (title, code), Tag = path(), FontSize = 13, FontFamily = Face, Height = 37, Margin = new Thickness(0, 1, 0, 1) }; Places.Children.Add(b);
            b.Click += (_, _) => { ToggleChats(false); Visit(path()); };
        }
        Place("This PC", "\uE950", () => "");
        Place("Downloads", "\uE896", () => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) as string ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        Place("Documents", "\uE8A5", () => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Place("Desktop", "\uE7F4", () => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Label(Trash, "\uE74D", "Recycle Bin"); Label(Choose, "\uE8DA", "Open folder");
        Label(Previous, "\uE76B"); Label(Next, "\uE76C"); Label(Plus, "\uE710"); Label(Minus, "\uE738");
        Label(Back, "\uE72B"); Label(Up, "\uE74A"); Label(Refresh, "\uE72C"); Label(ShowFolder, "\uE8A7");
        Label(RecycleFolder, "\uE74D"); Label(Remove, "\uE74D", "Recycle"); Label(Reveal, "\uE8A7", "Locate");
        Previous.Click += (_, _) => { page--; Draw(); }; Next.Click += (_, _) => { page++; Draw(); };
        Plus.Click += (_, _) => { zoom = Math.Min(2, factor + .15); Scale(); }; Minus.Click += (_, _) => { zoom = Math.Max(.45, factor - .15); Scale(); };
        Fit.Click += (_, _) => { zoom = 0; Scale(); }; View.SizeChanged += (_, _) => ResizeMap();
        Choose.Click += (_, _) => { var pick = new OpenFolderDialog(); if (pick.ShowDialog(this) == true) { ToggleChats(false); Visit(pick.FolderName); } };
        Refresh.Click += (_, _) => RefreshAll();
        Trash.Click += (_, _) => Explore("shell:RecycleBinFolder");
        ShowFolder.Click += (_, _) => Explore(current.PC ? "shell:MyComputerFolder" : current.Full);
        Up.Click += (_, _) => { if (current?.Parent is Entry p) Go(p); else if (current != null && !current.PC) Visit(Directory.GetParent(current.Full)?.FullName ?? ""); };
        Back.Click += (_, _) => { if (history.TryPop(out var p)) Visit(p, false); };
        AllFiles.Click += (_, _) => SetMode(0); Here.Click += (_, _) => SetMode(1); Folders.Click += (_, _) => SetMode(2);
        Sort.Click += (_, _) => Options(Sort, new[] { "Largest first", "Smallest first", "Name A–Z", "Newest first", "Oldest first" }, order, i => { order = i; ShowList(true); });
        Clear.Click += (_, _) => Search.Clear();
        Search.TextChanged += (_, _) => { Placeholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; delay.Stop(); delay.Start(); };
        delay.Tick += (_, _) => { delay.Stop(); ShowList(true); };
        Rows.SelectionChanged += (_, _) => Actions();
        Rows.MouseDoubleClick += (_, e) => { if (ItemsControl.ContainerFromElement(Rows, e.OriginalSource as DependencyObject) != null) OpenSelected(); };
        Rows.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(Rows, e.OriginalSource as DependencyObject) is ListBoxItem r && r.DataContext is Row row)
            {
                r.IsSelected = true; Rows.ContextMenu = MenuFor(row.Item);
            }
            else Rows.ContextMenu = null;
        };
        ProjectsTool.Click += (_, _) => OpenInsights(InsightsWindow.Projects);
        FreeTool.Click += (_, _) => OpenInsights(InsightsWindow.Goal);
        FileDNA.Click += (_, _) => OpenInsights(InsightsWindow.DNA, Selected);
        FileDNA.IsEnabled = false;
        Reveal.Click += (_, _) => { if (Selected != null) Explore(Selected.Full, true); };
        Remove.Click += (_, _) => Recycle(Selected); RecycleFolder.Click += (_, _) => Recycle(current);
        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.I && Keyboard.Modifiers == ModifierKeys.Control) { AskItem(); e.Handled = true; return; }
            if (assistant != null && key == Key.Escape) { HideAsk(); e.Handled = true; return; }
            if (assistant?.IsKeyboardFocusWithin == true) return;
            if (key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) { ShowDesk(!Desk.IsVisible); e.Handled = true; return; }
            if (Desk.IsVisible)
            {
                if (key == Key.Escape) { ShowDesk(false); e.Handled = true; return; }
                if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Desk.Term.Focus(); Desk.Term.SelectAll(); e.Handled = true; return; }
                if (key != Key.J || Keyboard.Modifiers != ModifierKeys.Control) return;
            }
            if (ChatKey(key)) { e.Handled = true; return; }
            if (Library.IsVisible) return;
            if (key == Key.F5) RefreshAll();
            else if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); Search.SelectAll(); }
            else if (key == Key.Left && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else if (key == Key.Up && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) Up.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else if (key == Key.Delete && Rows.IsKeyboardFocusWithin) Recycle(Selected);
            else if (key == Key.Enter && Rows.IsKeyboardFocusWithin) OpenSelected(); else return; e.Handled = true;
        };
        Header(); Polish(); SetupAsk(); SetupDesk(); SetupUpdates();
        timer.Tick += (_, _) => Tick();
        Loaded += (_, _) =>
        {
            timer.Start();
            Boot();

        };
        Closed += (_, _) => { scan.Cancel(); query.Cancel(); Unwatch(); };
    }
    void SetMode(int i) { mode = i; ShowList(true); }
    internal void OpenInsights(int page, Entry item = null, string target = null)
    {
        if (Desk.changing || dialog) return;
        Asset source = item?.Folder == false ? new Asset(item.Full,item.Bytes,item.Stamp) : null;
        var tool = new InsightsWindow(this,page,source,p=>Explore(p,true),p=>RecordChange(p,null),target);
        try { dialog=true; tool.ShowDialog(); }
        finally { dialog=false; }
    }
    void OpenSelected() { if (Selected is Entry e) { if (e.Folder) Go(e); else Explore(e.Full, true); } }
    void Explore(string path, bool select = false)
    {
        try { Process.Start("explorer.exe", (select ? "/select," : "") + "\"" + path + "\""); } catch (Exception ex) { Warn(ex.Message); }
    }
    void Warn(string msg) => MessageBox.Show(this, msg, "Branch", MessageBoxButton.OK, MessageBoxImage.Information);
    ContextMenu MenuFor(Entry item)
    {
        var menu = new ContextMenu();
        void Add(string name, Action act) { var m = new MenuItem { Header = name }; m.Click += (_, _) => act(); menu.Items.Add(m); }
        Add("Ask Branch…", () => AskItem(item));
        if (!item.Folder) Add("File DNA…", () => OpenInsights(InsightsWindow.DNA, item));
        if (item.Folder) Add("Focus folder", () => Go(item));
        if (!item.PC)
        {
            Add("Show in Explorer", () => Explore(item.Full, !item.Root));
            Add("Copy path", () => { try { Clipboard.SetText(item.Full); } catch (Exception ex) { Warn(ex.Message); } });
            if (CanRecycle(item)) Add("Move to Recycle Bin…", () => Recycle(item));
        }
        return menu;
    }
    void Recycle(Entry item)
    {
        if (item == null || dialog) return;
        dialog = true;
        try
        {
            if (item.Pending || !Bin.Allowed(item)) { Warn("This location is read-only in Branch. Protected folders, partial scans and cloud drives cannot be recycled here."); return; }
            string extra = item.Folder ? "\nIncludes every item inside the folder." : "";
            if (MessageBox.Show(this, $"Move this {(item.Folder ? "folder" : "file")} to the Recycle Bin?\n\n{item.Full}\n\n{item.Size}   ·   {item.Caption}{extra}\n\nIf Windows offers permanent deletion, choose Cancel to keep the item.", "Confirm recycling", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Bin.Recycle(item, new WindowInteropHelper(this).Handle); changes.TryAdd(item.Full, 0);
        }
        catch (Exception ex) { Warn(ex.Message); }
        finally { dialog = false; }
    }
    void Visit(string path, bool push = true)
    {
        if (path == "" && start != "" && loading) { Boot(); return; }
        if (tree?.Find(path) is Entry found) { Go(found, push); return; }
        if (path != "" && !Directory.Exists(path)) { Warn("Folder unavailable. Refresh to check again."); return; }
        if (push && current != null) history.Push(current.Full);
        if (path == "") Boot(); else Start(path);
    }
    void Go(Entry e, bool push = true)
    {

        if (e == null) return;
        if (e.Region.Owner != null && e.Count == 0 && e.Skipped > 0 && e.Dirs.Count == 0 && e.Full.Contains(@"\Other computers\", StringComparison.OrdinalIgnoreCase))
        {
            if (current != null) history.Push(current.Full);
            Start(e.Full); return;
        }
        if (push && current != null && current != e) history.Push(current.Full);
        Depart(e); animateNext = true; current = e;
        if (openAskWhenReady || (assistant != null && !Library.IsVisible)) { openAskWhenReady = false; AskItem(e); }
        page = 0; zoom = 0; mode = 0; order = 0; Search.Clear(); delay.Stop();
        BuildTrail(e);
        View.ScrollToTop(); View.ScrollToLeftEnd();
        Render(); ShowList(true);
    }
    void BuildTrail(Entry e)
    {
        Trail.Children.Clear();
        foreach (var t in e.Line().Reverse())
        {
            if (Trail.Children.Count > 0) Trail.Children.Add(Icon("\uE76C", 10));
            var b = new Button { Content = Txt(t.Name, 13, t == e ? "JadeInk" : "Secondary", true), ToolTip = t.Full, MaxWidth = 200 };
            b.Click += (_, _) => Go(t); Trail.Children.Add(b);
        }
        TrailScroll.ScrollToRightEnd(); Back.IsEnabled = history.Count > 0; Up.IsEnabled = !e.PC;
    }
    void Render()
    {
        var e = current;
        SelectPlace(); Heading.Text = e.Name; Heading.ToolTip = e.Full;
        Stats.Text = ((e.Pending || e.PC && loading) ? "Partial   /   " : "") + $"{e.Size}    /    {e.Caption}    /    {e.Dirs.Count:N0} {(e.PC ? "drives" : "folders")}";
        RecycleFolder.Visibility = e.Parent == null || e.Root ? Visibility.Collapsed : Visibility.Visible;
        Status.Text = (e.Skipped > 0 ? $"{e.Skipped:N0} skipped or deferred   ·   " : "") + (e.PC || e.Line().Any(a => a.Root && a.Name.Contains("Google Drive")) ? "Cloud backups load on demand." : "Logical sizes include cloud files.");
        Drive.Text = string.Join("     ", disks.Select(k => $"{k.Key.TrimEnd('\\')}  {k.Value.Free} free"));
        if (!animateNext && listening && watch.Elapsed.TotalSeconds < settleAt) refreshPending = true;
        else Draw();
        Actions();
    }
    static bool CanRecycle(Entry entry) { try { return entry != null && !entry.PC && Bin.Allowed(entry); } catch { return false; } }
    void Actions()
    {
        FileDNA.IsEnabled = Selected?.Folder == false;
        Reveal.IsEnabled = Selected != null;
        Remove.IsEnabled = CanRecycle(Selected);
        RecycleFolder.IsEnabled = CanRecycle(current);
    }
    int run;
    List<Entry> deltaRemove = new(), deltaAdd = new();
    List<Entry> baseline;
    bool busy;
    async void ShowList(bool reset)
    {
        if (current == null) return;
        if (!reset && busy) { dirty = true; return; }
        busy = true;
        var prior = reset ? null : baseline; baseline = null;
        var removed = deltaRemove; var added = deltaAdd; deltaRemove = new(); deltaAdd = new();
        dirty = false;
        query.Cancel(); query = new(); var token = query.Token; int id = ++run;
        var focus = current; var q = Search.Text.Trim(); int m = mode, o = order;
        foreach (var b in new[] { AllFiles, Here, Folders }) b.Background = Brushes.Transparent;
        new[] { AllFiles, Here, Folders }[m].Background = B("Active");
        Sort.Content = new[] { "Largest ↓", "Smallest ↑", "Name A–Z", "Newest ↓", "Oldest ↑" }[o] + "  ▾";
        Sort.ToolTip = "Click to change sort order";
        var prev = reset ? null : Selected; int oldIndex = Rows.SelectedIndex;
        var scroll = ScrollIn(Rows); double offset = reset ? 0 : scroll?.VerticalOffset ?? 0;
        if (reset) { Rows.ItemsSource = null; ResultCount.Text = ""; Empty.Text = "Reading…"; }
        try
        {
            var cached = indexed && (focus.PC || focus.Region.Owner != null);
            IReadOnlyList<Entry> list = await Task.Run<IReadOnlyList<Entry>>(() =>
            {
                if (cached && m == 0 && q.Length == 0 && o <= 1)
                {
                    var init = firstRank;
                    if (o == 0 && focus.PC && init != null) return init;
                    if (focus.PC || focus.Count > 12000) return new Ranked(focus, o == 1, token);
                }
                int Compare(Entry a, Entry b) => o == 3 ? b.Stamp.CompareTo(a.Stamp) : o == 4 ? a.Stamp.CompareTo(b.Stamp) : o == 2 ? StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name) : o == 0 ? b.Bytes.CompareTo(a.Bytes) : a.Bytes.CompareTo(b.Bytes);
                if (!cached && prior != null && m == 0 && q.Length == 0 && removed.All(x => !x.Folder) && added.All(x => !x.Folder))
                {
                    var drop = removed.ToHashSet(); added.RemoveAll(drop.Contains); added.Sort(Compare);
                    var merged = new List<Entry>(prior.Count + added.Count); int j = 0;
                    foreach (var e in prior)
                    {
                        if (drop.Contains(e)) continue;
                        while (j < added.Count && Compare(added[j], e) < 0) merged.Add(added[j++]);
                        merged.Add(e);
                    }
                    while (j < added.Count) merged.Add(added[j++]);
                    return merged;
                }
                List<Entry> data = new(m == 0 && q.Length == 0 ? focus.Count : 0);
                lock (cached ? new object() : gate)
                {
                    var seq = cached ? QueryCached(focus, m, q, token) : m == 2 ? (q == "" ? focus.Dirs.AsEnumerable() : focus.All(true)) : m == 1 ? focus.Files : focus.All();
                    if (!cached && q != "" && m == 0) seq = seq.Concat(focus.All(true));
                    foreach (var x in seq)
                    {
                        token.ThrowIfCancellationRequested();
                        if (q == "" || x.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) data.Add(x);
                    }
                }
                token.ThrowIfCancellationRequested();
                if (!cached && (m == 2 || q.Length > 0)) { lock (gate) data.Sort(Compare); } else data.Sort(Compare);
                return data;
            }, token);
            if (id != run) return;
            firstRank = null;
            if (!cached && (!loading || !focus.PC && !focus.Pending) && m == 0 && q.Length == 0 && focus.Count > 100000 && list.Count == focus.Count && deltaAdd.Count == 0 && deltaRemove.Count == 0) baseline = list as List<Entry>;
            Rows.ItemsSource = new RowList(list, focus);
            Empty.Text = list.Count == 0 ? (loading ? "Scanning…" : "No matching items") : "";
            ResultCount.Text = $"{list.Count:N0} items";
            if (prev != null)
            {
                if (list is List<Entry> materialized) Rows.SelectedIndex = materialized.IndexOf(prev);
                else if (oldIndex >= 0)
                {
                    for (int diff = 0; diff < 48; diff++)
                    {
                        int k = oldIndex + (diff % 2 == 0 ? diff / 2 : -(diff + 1) / 2);
                        if (k >= 0 && k < list.Count && list[k].Full == prev.Full) { Rows.SelectedIndex = k; break; }
                    }
                }
            }
            scroll?.ScrollToVerticalOffset(offset);
        }
        catch (OperationCanceledException) { }
        catch (Exception exc)
        {
            if (id == run) { Empty.ToolTip = exc.Message; Empty.Text = "Index changed. Refresh to retry."; missed = true; }
        }
        finally { if (id == run) busy = false; }
    }
    static ScrollViewer ScrollIn(DependencyObject d)
    {
        if (d is ScrollViewer s) return s;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (ScrollIn(VisualTreeHelper.GetChild(d, i)) is ScrollViewer child) return child;
        return null;
    }
}
class RowList(IReadOnlyList<Entry> source, Entry focus) : System.Collections.IList
{
    readonly Dictionary<int, Row> cache = new();
    public int Count => source.Count;
    public object this[int i] { get { if (!cache.TryGetValue(i, out var r)) cache[i] = r = new Row(source[i], focus); return r; } set => throw new NotSupportedException(); }
    public bool IsReadOnly => true;
    public bool IsFixedSize => true;
    public bool IsSynchronized => false;
    public object SyncRoot => this;
    public int IndexOf(object value) { foreach (var p in cache) if (ReferenceEquals(p.Value, value)) return p.Key; return -1; }
    public bool Contains(object value) => IndexOf(value) >= 0;
    public System.Collections.IEnumerator GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
    public void CopyTo(Array a, int i) { foreach (var x in this) a.SetValue(x, i++); }
    public int Add(object value) => throw new NotSupportedException();
    public void Clear() => throw new NotSupportedException();
    public void Remove(object value) => throw new NotSupportedException();
    public void RemoveAt(int i) => throw new NotSupportedException();
    public void Insert(int i, object value) => throw new NotSupportedException();
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

public partial class SpaceDesk : UserControl
{
    internal Main Host => (Main)Window.GetWindow(this);
    internal SpaceReport review, search;
    internal Shelf tab;
    internal CancellationTokenSource job;
    internal bool changing;
    int days = 180;
    long min = 1048576;
    string query = "", stamp = "", notice = "";
    int reviewedDays;
    long reviewedMin;
    bool searching;
    internal Finding Selected => ItemsList.SelectedItem as Finding;
    public SpaceDesk()
    {
        InitializeComponent(); SetupBatch();
        CloseDesk.Click += (_, _) => Host.ShowDesk(false);
        Age.Click += (_, _) =>
        {
            int[] values = { 30, 90, 180, 365, 730 };
            Main.Options(Age, values.Select(v => v + " days").ToArray(), Array.IndexOf(values, days), i => { days = values[i]; Settings(); });
        };
        Minimum.Click += (_, _) =>
        {
            long[] values = { 1, 1048576, 10485760, 104857600 };
            Main.Options(Minimum, values.Select(MinimumLabel).ToArray(), Array.IndexOf(values, min), i => { min = values[i]; Settings(); });
        };
        var buttons = new[] { Copies, Old, Unlikely, Matches };
        for (int i = 0; i < buttons.Length; i++)
        {
            Shelf view = (Shelf)i;
            buttons[i].Click += (_, _) => { tab = view; notice = ""; Display(); };
        }
        ItemsList.SelectionChanged += (_, _) => Selection();
        ItemsList.MouseDoubleClick += (_, e) =>
        {
            for (var p = e.OriginalSource as DependencyObject; p is Visual && p != ItemsList; p = VisualTreeHelper.GetParent(p)) if (p is CheckBox) return;
            if (Selected != null) Host.LocateFinding(Selected);
        };
        DeskDNA.Click += (_, _) => { if (Selected is Finding f && !f.Folder) Host.OpenInsights(InsightsWindow.DNA,Cleanup.AsEntry(f)); };
        Locate.Click += (_, _) => Host.LocateFinding(Selected);
        Keeper.Click += (_, _) => Host.LocateFinding(Selected?.Keeper);
        Move.Click += (_, _) => Change(true);
        Recycle.Click += async (_, _) =>
        {
            if (tab == Shelf.Copies)
            {
                var marked = Marked();
                await ReviewBatch(marked.Length > 0 ? marked : Selected != null ? new[] { Selected } : Array.Empty<Finding>());
            }
            else Change(false);
        };
        Run.Click += (_, _) => { if (job != null) Stop(); else Start(new(tab == Shelf.Find ? Shelf.Copies : tab, "", days)); };
        Term.TextChanged += (_, _) => Prompt.Visibility = Term.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        Term.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; FindNow(); } };
        Find.Click += (_, _) => FindNow();
        Loaded += (_, _) => { Settings(); Display(); };
    }
    static string MinimumLabel(long bytes) => bytes <= 1 ? "All sizes" : Entry.Format(bytes) + " +";
    void Settings()
    {
        Age.Content = days + " days  ▾"; Minimum.Content = MinimumLabel(min) + "  ▾";
        Run.Content = job != null ? "Stop" : review == null ? "Scan this PC" : "Rescan";
    }
    void FindNow() { if (job == null && !changing) Start(new(Shelf.Find, Term.Text.Trim().Trim('*'))); }
    public void Stop() { job?.Cancel(); }
    internal async void Start(LocalQuery request, Action<string> reply = null)
    {
        if (job != null || changing) { reply?.Invoke("A review is already running. Let it finish or press Stop first."); return; }
        if (reply != null && request.Tab != Shelf.Find && review != null && request.Days == reviewedDays && min == reviewedMin)
        {
            tab = request.Tab; days = request.Days; Settings(); Display();
            reply($"Review from {stamp}\n" + review.Summary + "\nUse Rescan to check for changes. Old downloads are included in Inactive.");
            return;
        }
        using var work = new CancellationTokenSource(); job = work;
        tab = request.Tab; searching = tab == Shelf.Find;
        if (searching) Term.Text = request.Text; else days = request.Days;
        Settings(); notice = ""; Display();
        Summary.Text = searching ? "Searching all indexed drives…" : "Checking local files…";
        Scope.Text = searching ? "Filename and extension search stays on this computer." : "Comparing sizes, access dates and file contents locally. No files will be changed.";
        try
        {
            var progress = new Progress<string>(s => { if (job == work) Summary.Text = s; });
            var lookup = searching ? Host.MakeSearch(request.Text) : null;
            var result = await Task.Run(() => searching ? lookup(work.Token) : Cleanup.Analyze(Cleanup.Roots(), min, days, ((IProgress<string>)progress).Report, work.Token), work.Token);
            work.Token.ThrowIfCancellationRequested();
            if (searching)
            {
                search = result; query = request.Text;
                reply?.Invoke($"{result.Visited:N0} indexed matches across {result.Scope}. Showing the largest {result.Matches.Count:N0} in Storage review. Select one to see its path.");
            }
            else
            {
                review = result; reviewedDays = days; reviewedMin = min; stamp = DateTime.Now.ToString("dd MMM HH:mm");
                reply?.Invoke(result.Summary + "\nOne per group is kept. Old downloads are a subset of inactive files. Access dates are estimates. Review each file before taking action.");
            }
        }
        catch (Exception ex)
        {
            notice = work.IsCancellationRequested ? "Stopped. No new results." : "Could not complete the scan. " + ex.Message;
            reply?.Invoke(notice);
        }
        finally { job = null; Settings(); Display(); }
    }
    internal void Display()
    {
        bool busy = job != null;
        foreach (var b in new[] { Copies, Old, Unlikely, Matches, Age, Minimum, Find }) b.IsEnabled = !busy && !changing;
        Run.IsEnabled = !changing; Term.IsEnabled = !busy && !changing;
        var tabs = new[] { Copies, Old, Unlikely, Matches };
        for (int i = 0; i < 4; i++) tabs[i].Background = i == (int)tab ? Palette.Get("Active") : Brushes.Transparent;
        Copies.Content = "Extra copies" + (review == null ? "" : $"  {review.Copies.Count:N0}");
        Old.Content = "Inactive" + (review == null ? "" : $"  {review.Old.Count:N0}");
        Unlikely.Content = "Old downloads" + (review == null ? "" : $"  {review.Old.Count(f => f.LowReuse):N0}");
        bool find = tab == Shelf.Find;
        var r = find ? search : review;
        var rows = tab switch
        {
            Shelf.Copies => review?.Copies,
            Shelf.Inactive => review?.Old,
            Shelf.Downloads => review?.Old.Where(x => x.LowReuse).ToList(),
            _ => search?.Matches
        };
        ItemsList.ItemsSource = busy ? null : rows;
        if (busy) { Blank.Text = "You can return to the map while this runs."; Blank.Visibility = Visibility.Visible; Explain.Text = "Results will appear here. Stop cancels the current check."; Selection(); return; }
        if (find)
        {
            Summary.Text = r == null ? "Search across this PC" : $"{r.Visited:N0} {(query.Length > 0 ? "matches for “" + query + "”" : "indexed files")}  ·  {r.Scope}";
            Scope.Text = "Search all indexed drives, including cloud filenames. Search is limited to names and extensions. Leave the field empty for the largest files.";
            Explain.Text = "Largest first  ·  Up to 3,000 matches. Protected files, folders and cloud results are for locating only.";
        }
        else if (r == null)
        {
            Summary.Text = "Find duplicate and inactive files";
            Scope.Text = "Scan local drives by file size and age. System, app data, hidden, linked and cloud locations are excluded. Only matching sizes need a content check.";
            Explain.Text = "Extra copies are verified by SHA-256. Inactivity uses file timestamps, which can be incomplete.";
        }
        else
        {
            Summary.Text = $"{Entry.Format(r.Savings)} in extra copies   ·   {Entry.Format(r.Possible)} in other inactive files";
            Scope.Text = $"{stamp}  ·  {r.Scope}  ·  {r.Visited:N0} files checked  ·  {MinimumLabel(reviewedMin)}  ·  {reviewedDays} days  ·  {r.Skipped:N0} excluded or unavailable entries\nLocal drives only. Skips protected, hidden, linked and cloud items. Estimates use allocated space. Recycling frees space after the bin is emptied.";
            Explain.Text = tab switch
            {
                Shelf.Copies => $"{r.Groups:N0} groups matched by SHA-256. One copy per group is protected. Only fixed-drive extras can be checked.",
                Shelf.Inactive => $"No recorded access, creation or edit in {reviewedDays} days. Access dates can be inaccurate. All duplicate groups are excluded.",
                _ => "Older installers and archives in Downloads may be less likely to be reused. These are included in Inactive. Check for unique contents."
            };
        }
        if (notice.Length > 0) Scope.Text = notice + "  " + Scope.Text;
        Blank.Visibility = rows?.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        Blank.Text = r == null ? (find ? "Enter a filename or extension above." : "Choose Scan this PC to begin a read-only review.") : "No matching items. Try another search or change the scan settings and rescan.";
        Selection();
    }
    void Selection()
    {
        var f = Selected;
        bool kept = f != null && tab == Shelf.Find && review?.Copies.Any(x => x.Keeper.Full.Equals(f.Full, StringComparison.OrdinalIgnoreCase)) == true;
        bool can = !kept && f != null && !changing && job == null && !f.Folder && Cleanup.Safe(f.Full);
        Move.IsEnabled = can;
        Recycle.IsEnabled = can && Cleanup.Fixed(f.Full);
        DeskDNA.IsEnabled = f != null && !f.Folder && !changing;
        Locate.IsEnabled = f != null && !changing;
        Keeper.Visibility = f?.Keeper == null ? Visibility.Collapsed : Visibility.Visible;
        PathLabel.Text = f?.Full ?? "Select a file to review its details";
        Evidence.Text = kept ? "Kept copy in the current review. Review the other copies first." : f?.Reason ?? "Moving and recycling always require your confirmation.";
        BatchControls();
        if (tab == Shelf.Copies && review != null && review.Copies.Any(x => x.Marked) && !changing) return;
        Foot.Text = job != null ? "Read-only scan" : changing ? "Checking file…" : f == null ? $"{ItemsList.Items.Count:N0} items" : tab == Shelf.Find ? f.Size : $"{Entry.Format(f.Allocated)} on disk";
    }
    internal async void Change(bool moving)
    {
        var f = Selected; if (f == null || changing || job != null || f.Folder) return;
        string dest = null;
        if (moving)
        {
            var choose = new OpenFolderDialog { Title = "Choose a destination to review" };
            if (choose.ShowDialog(Host) != true) return;
            dest = Path.Combine(choose.FolderName, f.Name);
        }
        if (tab == Shelf.Find && review != null)
        {
            if (review.Copies.Any(x => x.Keeper.Full.Equals(f.Full, StringComparison.OrdinalIgnoreCase))) return;
            f = review.Copies.Find(x => x.Full.Equals(f.Full, StringComparison.OrdinalIgnoreCase)) ?? f;
        }
        await ConfirmChange(f, dest);
    }
    internal async Task ConfirmChange(Finding f, string dest)
    {
        if (f == null || changing || job != null || f.Folder) return;
        bool moving = dest != null;
        string message = (moving ? "Move this file?" : "Send this file to the Recycle Bin?") + "\n\n" + f.Full + "\n" + f.Size +
            (dest != null ? "\n\nDestination\n" + dest : "\n\nCancel if Windows offers permanent deletion.") +
            (f.Keeper != null ? "\n\nCopy to keep\n" + f.Keeper.Full : "");
        if (!Confirm(message)) return;
        changing = true; Display();
        try
        {
            await Cleanup.Apply(f, dest, new WindowInteropHelper(Host).Handle);
            notice = moving ? "Moved. Rescan for updated results." : "Recycled. Rescan for updated results.";
            bool Discard(Finding x) => string.Equals(f.Full, x.Full, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Keeper?.Full, f.Full, StringComparison.OrdinalIgnoreCase);
            if (review != null)
            {
                review.Copies.RemoveAll(Discard); review.Old.RemoveAll(Discard);
                review.Groups = review.Copies.Select(x => x.Keeper).Distinct().Count();
            }
            if (search != null) search.Visited -= search.Matches.RemoveAll(Discard);
            Host.RecordChange(f.Full, dest);
        }
        catch (Exception ex) { notice = ex.Message; MessageBox.Show(Host, notice, "Branch", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { changing = false; Settings(); Display(); }
    }
    internal Func<string, bool> Confirm;
    internal void Connect(Main window)
    {
        Confirm = message => MessageBox.Show(window, message, "Confirm file change", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}

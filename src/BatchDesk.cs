using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

public partial class SpaceDesk
{
    CancellationTokenSource preflight;
    internal Finding[] Marked() => review?.Copies.Where(f => f.Marked).ToArray() ?? Array.Empty<Finding>();
    void SetupBatch()
    {
        MarkAll.Click += (_, _) => Mark(true);
        MarkNone.Click += (_, _) => Mark(false);
        CancelCheck.Click += (_, _) => preflight?.Cancel();
        ItemsList.PreviewKeyDown += (_, e) =>
        {
            if (tab != Shelf.Copies || changing || job != null) return;
            if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { Mark(true); e.Handled = true; }
            if (e.Key == Key.Space && Selected?.Eligible == true)
            {
                if (e.OriginalSource is CheckBox) return;
                Selected.Marked = !Selected.Marked; ItemsList.Items.Refresh(); Selection(); e.Handled = true;
            }
        };
    }
    internal void Mark(bool on)
    {
        if (review == null || tab != Shelf.Copies || job != null || changing) return;
        foreach (var f in review.Copies) f.Marked = on && f.Eligible;
        ItemsList.Items.Refresh(); Selection();
    }
    void MarkClick(object sender, RoutedEventArgs args)
    {
        if (sender is CheckBox box && box.DataContext is Finding f && f.Eligible)
        {
            f.Marked = box.IsChecked == true;
            ItemsList.SelectedItem = f;
            Selection();
        }
    }
    void BatchControls()
    {
        bool extras = tab == Shelf.Copies && review != null && job == null;
        var chosen = extras ? Marked() : Array.Empty<Finding>();
        BatchBar.Visibility = extras ? Visibility.Visible : Visibility.Collapsed;
        MarkAll.IsEnabled = extras && !changing && review.Copies.Any(f => f.Eligible && !f.Marked);
        MarkNone.IsEnabled = chosen.Length > 0 && !changing;
        ItemsList.IsEnabled = !changing;
        CloseDesk.IsEnabled = !changing;
        Recycle.Content = "Recycle…";
        BatchCount.Text = "Check extra copies to recycle together";
        if (chosen.Length == 0) return;
        var total = Entry.Format(chosen.Sum(f => f.Allocated));
        BatchCount.Text = $"{chosen.Length:N0} selected   ·   {total}   ·   {chosen.Select(f => f.Keeper).Distinct().Count():N0} to keep";
        Move.IsEnabled = false;
        Recycle.IsEnabled = !changing;
        Recycle.Content = $"Review {chosen.Length:N0}…";
        if (!changing) Foot.Text = "Review paths before recycling";
    }
    internal async Task ReviewBatch(Finding[] chosen)
    {
        if (changing || job != null || review == null || tab != Shelf.Copies || chosen.Length == 0) return;
        bool started = false, submitted = false;
        try
        {
            var plan = new BatchPlan(review.Copies, chosen);
            using var stop = new CancellationTokenSource();
            var progress = new Progress<int>(n =>
            {
                if (preflight == stop && !submitted) Foot.Text = $"Verifying {n:N0} of {plan.Lines.Length:N0} files…";
            });
            await plan.Execute(p =>
            {
                if (new ConfirmCopies(Host, p).ShowDialog() != true) return false;
                started = changing = true; preflight = stop;
                Display(); Foot.Text = "Rechecking file contents…";
                CancelCheck.Visibility = Visibility.Visible;
                return true;
            }, entries =>
            {
                submitted = true;
                CancelCheck.Visibility = Visibility.Collapsed;
                Foot.Text = "Waiting for Windows…";
                Bin.RecycleMany(entries, new WindowInteropHelper(Host).Handle);
            }, progress, stop.Token);
            if (submitted) notice = "Windows finished the recycle request.";
        }
        catch (OperationCanceledException)
        {
            notice = submitted ? "Windows stopped the batch." : "Canceled before recycling. No files were changed.";
        }
        catch (Exception error)
        {
            notice = (submitted ? "Windows interrupted the batch. " : "Nothing recycled. ") + error.Message;
        }
        finally
        {
            if (started)
            {
                preflight = null; CancelCheck.Visibility = Visibility.Collapsed;
                if (submitted)
                {
                    var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var f in chosen)
                    {
                        try { File.GetAttributes(f.Full); }
                        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                        {
                            gone.Add(f.Full); Host.RecordChange(f.Full, null);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                        f.Marked = false;
                    }
                    review.Copies.RemoveAll(f => gone.Contains(f.Full));
                    review.Groups = review.Copies.Select(f => f.Keeper).Distinct().Count();
                    if (search != null) search.Visited -= search.Matches.RemoveAll(f => gone.Contains(f.Full));
                    notice += $" {gone.Count:N0} of {chosen.Length:N0} selected paths removed. Rescan to refresh totals.";
                }
                changing = false; Settings(); Display(); ItemsList.Items.Refresh(); Selection();
            }
        }
    }
}

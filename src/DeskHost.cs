using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;

public partial class Main
{
    internal void SetupDesk()
    {
        Desk.Connect(this);
        Loaded += (_, _) =>
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--review") >= 0) RequestLocal(new(Shelf.Copies), null);
        };
        StorageTools.Click += (_, _) => ShowDesk(!Desk.IsVisible);
        Closed += (_, _) => Desk.Stop();
        Closing += (_, e) => { if (Desk.changing) e.Cancel = true; };
    }
    internal void ShowDesk(bool show)
    {
        if (Desk.changing) return;
        if (show && Library.IsVisible) ToggleChats(false);
        Desk.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        StoragePanel.Visibility = TrailPanel.Visibility = InfoPanel.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        StorageTools.Background = show ? Palette.Get("Active") : Brushes.Transparent;
        SelectPlace(); RailSize();
        if (show)
        {
            if (assistant != null && ActualWidth < 1290) HideAsk();
            if (assistant == null) Desk.Term.Focus();
        }
        else { ResizeMap(); StorageTools.Focus(); }
    }
    internal void RequestLocal(LocalQuery q, Action<string> respond)
    {
        ShowDesk(true); Desk.Start(q, respond);
    }
    internal void LocateFinding(Finding f) { if (f != null) Explore(f.Full, true); }
    internal void RecordChange(string source, string destination)
    {
        changes.TryAdd(source, 0); if (destination != null) changes.TryAdd(destination, 0);
    }
}

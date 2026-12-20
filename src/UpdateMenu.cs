using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

public partial class Main
{
    string updateLabel = "Updates";
    CancellationTokenSource checking;
    readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(24) };
    void SetupUpdates()
    {
        Updates.Click += (_, _) =>
        {
            bool enabled = UpdateEngine.Automatic;
            Options(Updates, new[] { $"Branch {UpdateEngine.Current}  ·  Check now", "Automatic updates", "How updates work" }, enabled ? 1 : -1, i =>
            {
                if (i == 0) { CheckUpdates(true); return; }
                if (i == 2)
                {
                    Warn("Check now downloads the latest signed release from GitHub if available. Automatic updates are on by default. Branch checks GitHub at startup and every 24 hours while open. Uncheck Automatic updates to turn them off. No file list is sent. Reopen Branch to use a downloaded update. Turning off checks keeps installed versions.");
                    return;
                }
                try { UpdateEngine.Automatic = !enabled; }
                catch { Warn("Could not save the update preference."); return; }
                if (!enabled) CheckUpdates(true);
                else { checking?.Cancel(); Warn("Automatic update checks are off."); }
            });
        };
        updateTimer.Tick += (_, _) => { if (UpdateEngine.Automatic) CheckUpdates(false); };
        Loaded += (_, _) =>
        {
            updateTimer.Start();
            if (UpdateEngine.Automatic) CheckUpdates(false);
        };
        Closed += (_, _) => { updateTimer.Stop(); checking?.Cancel(); };
    }

    async void CheckUpdates(bool manual)
    {
        if (checking != null) { if (manual) Warn("Branch is already checking for updates."); return; }
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        checking = timeout;
        string previous = updateLabel;
        updateLabel = "Checking…"; RailSize();
        string message;
        try
        {
            var next = await Task.Run(() => UpdateEngine.Fetch(timeout.Token), timeout.Token);
            updateLabel = next == null ? "Updates" : "Update ready";
            message = next == null ? $"Branch {UpdateEngine.Current} is up to date." : $"Branch {next} is ready. Close and reopen Branch to use it.";
        }
        catch
        {
            updateLabel = previous;
            message = "Could not download or verify a release. Your current version is unchanged. Check your internet connection and try again later.";
        }
        finally { checking = null; RailSize(); }
        if (manual && IsVisible && !timeout.IsCancellationRequested) Warn(message);
    }
}

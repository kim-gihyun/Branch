using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

public partial class Main
{
    string updateLabel = "Updates";
    Version readyVersion, restartVersion;
    CancellationTokenSource checking;
    void ShowUpdate(Version version)
    {
        readyVersion = version;
        updateLabel = "Update ready";
        ReleaseName.Text = $"Branch {version} is ready";
        UpdateBanner.Visibility = Visibility.Visible;
        RailSize();
    }
    void InstallReadyUpdate()
    {
        if (readyVersion == null) return;
        if (Desk.changing || dialog)
        {
            Warn("Finish the active file operation before restarting.");
            return;
        }
        if ((assistant?.HasConversation == true || Desk.IsVisible || Desk.job != null) &&
            MessageBox.Show(this, "Restarting closes the current chat and storage review. Unsaved drafts and selections will be lost. Restart now?",
                "Install Branch " + readyVersion, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (Desk.changing || dialog) return;
        restartVersion = readyVersion;
        Close();
        if (IsVisible) restartVersion = null;
    }
    readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(24) };
    void SetupUpdates()
    {
        InstallUpdate.Click += (_, _) => InstallReadyUpdate();
        LaterUpdate.Click += (_, _) => UpdateBanner.Visibility = Visibility.Collapsed;
        Updates.Click += (_, _) =>
        {
            bool enabled = UpdateEngine.Automatic;
            var labels = new System.Collections.Generic.List<string> {
                $"Branch {UpdateEngine.Current}  ·  Check now", "Automatic updates", "How updates work"
            };
            if (readyVersion != null) labels.Add($"Install {readyVersion} & restart");
            Options(Updates, labels.ToArray(), enabled ? 1 : -1, i =>
            {
                if (i == 3) { InstallReadyUpdate(); return; }
                if (i == 0) { CheckUpdates(true); return; }
                if (i == 2)
                {
                    Warn("Branch checks GitHub at startup and every 24 hours unless you turn off automatic updates. Check now downloads a verified release once. Choose Install & restart to use it immediately, or Later to use it next time you open Branch. No file list is sent.");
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
            timeout.Token.ThrowIfCancellationRequested();
            if (next != null || readyVersion != null) { ShowUpdate(next ?? readyVersion); return; }
            updateLabel = "Updates";
            message = $"Branch {UpdateEngine.Current} is up to date.";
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

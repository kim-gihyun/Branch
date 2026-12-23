using System;
using System.Threading;
using System.Windows;
public partial class Main
{
    static void Launch()
    {
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Branch.Storage.Ask.v3", out bool first);
        if (!first) { open.Set(); return; }
        Prefetch();
        var app = new Application();
        var window = new Main();
        WindowState previous = WindowState.Normal;
        window.StateChanged += (_, _) => { if (window.WindowState != WindowState.Minimized) previous = window.WindowState; };
        var registration = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => window.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = previous;
            window.Show(); window.Activate(); window.Focus();
        })), null, Timeout.Infinite, false);
        app.Run(window);
        // Release the single-instance event before starting the verified replacement.
        using var released = new ManualResetEvent(false);
        if (registration.Unregister(released)) released.WaitOne(TimeSpan.FromSeconds(2));
        open.Dispose();
        if (window.restartVersion != null && !UpdateEngine.LaunchCached(window.restartVersion))
            MessageBox.Show("The update could not start. Reopen your original Branch shortcut and check for updates again.", "Branch");
    }
}

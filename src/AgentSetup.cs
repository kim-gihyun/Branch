using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class AgentSetup : Window
{
    const string Help = "Cloud questions use your account allowance. Signing in can also change the account used by the agent outside Branch.";
    readonly CancellationTokenSource lifetime = new();
    readonly string selected;
    internal string Choice { get; private set; }
    internal bool StartedSignIn { get; private set; }
    int generation;

    internal AgentSetup(Main owner, string current, bool welcome)
    {
        InitializeComponent();
        Owner = owner;
        FontFamily = owner.FontFamily;
        foreach (var type in new[] { typeof(Button), typeof(MenuItem), typeof(ContextMenu) })
            Resources[type] = owner.FindResource(type);
        selected = current;
        VersionText.Text = "Ask Branch    /    v" + UpdateEngine.Current;
        Later.Content = welcome ? "Later" : "Cancel";
        TitleRow.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); };
        Refresh.Click += (_, _) => Populate();
        Loaded += (_, _) => Populate();
        Closed += (_, _) => { generation++; lifetime.Cancel(); lifetime.Dispose(); };
    }

    static Button ActionButton(string label) => new() {
        Content = label, MinWidth = 82, Padding = new Thickness(10, 7, 10, 7),
        FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center
    };

    (TextBlock status, Button action, Button alternate) Row(string title, string code, string tone, string detail)
    {
        if (Choices.Children.Count > 0) Choices.Children.Add(new Border { Height = 1, Margin = new Thickness(56,0,14,0), Background = Palette.Get("Line") });
        var panel = new DockPanel { Height = 68, Margin = new Thickness(13,0,13,0) };
        var badge = new Border { CornerRadius = new CornerRadius(10), Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0,0,11,0),
            Child = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = code, FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center } };
        badge.SetResourceReference(Border.BackgroundProperty, tone + "Tint");
        ((TextBlock)badge.Child).SetResourceReference(TextBlock.ForegroundProperty, tone + "Ink");
        panel.Children.Add(badge);
        var action = ActionButton("Checking…");
        action.IsEnabled = false;
        DockPanel.SetDock(action, Dock.Right);
        panel.Children.Add(action);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var current = selected == title || (title == Agents.Ollama && Agents.IsModel(selected));
        labels.Children.Add(new TextBlock { Text = title + (current ? "   ·   Current" : ""), FontWeight = FontWeights.SemiBold, FontSize = 13 });
        var info = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,3,0,0) };
        var status = new TextBlock { Text = detail, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var alternate = new Button { Content = "Switch account", Visibility = Visibility.Collapsed, Padding = new Thickness(4,0,4,0), Margin = new Thickness(4,0,0,0), FontSize = 12 };
        action.SetResourceReference(Button.BackgroundProperty, "Field");
        action.SetResourceReference(Button.ForegroundProperty, "BlueInk");
        status.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        alternate.SetResourceReference(Button.ForegroundProperty, "BlueInk");
        info.Children.Add(status); info.Children.Add(alternate);
        labels.Children.Add(info);
        panel.Children.Add(labels);
        Choices.Children.Add(panel);
        return (status, action, alternate);
    }

    void Populate()
    {
        int pass = ++generation;
        Notice.Text = Help;
        Choices.Children.Clear();
        Cloud(Agents.Codex, "\uE8F2", "Jade", "https://developers.openai.com/codex/cli/", pass);
        Cloud(Agents.Claude, "\uE706", "Clay", "https://code.claude.com/docs/en/setup", pass);
        var local = Row(Agents.Ollama, "\uE7F4", "Blue", "Local model on this PC");
        local.action.Content = "Models";
        local.action.IsEnabled = true;
        local.action.Click += (_, _) => PickModel(local.action, local.status, pass);
        var search = Row(Agents.Search, "\uE721", "Jade", "No sign-in or AI requests");
        search.action.Content = "Use";
        search.action.IsEnabled = true;
        search.action.Click += (_, _) => Finish(Agents.Search);
    }

    void Visit(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            Notice.Text = "After installing, click Refresh. If the app is still missing, restart Branch to pick up your new PATH.";
        }
        catch { Notice.Text = "Could not open the browser. Visit " + url; }
    }

    async void Cloud(string agent, string icon, string tone, string instructions, int pass)
    {
        var row = Row(agent, icon, tone, "Checking this PC…");
        var token = lifetime.Token;
        bool installed = false, connected = false;
        try
        {
            await Task.Run(() => AgentLogin.Executable(agent), token);
            installed = true;
            connected = await Task.Run(() => AgentLogin.Run(agent, false, token), token);
        }
        catch { /* The user can still sign in or open setup help. */ }
        if (pass != generation) return;
        row.action.IsEnabled = true;
        if (!installed)
        {
            row.status.Text = "CLI not found";
            row.action.Content = "Get CLI";
            row.action.Click += (_, _) => Visit(instructions);
            return;
        }
        row.status.Text = connected ? "Signed in" : "Sign in through your browser";
        row.action.Content = connected ? "Use" : "Sign in";
        row.action.Click += (_, _) => { if (connected) Finish(agent); else SignIn(agent); };
        if (connected)
        {
            row.alternate.Visibility = Visibility.Visible;
            row.alternate.Click += (_, _) => SignIn(agent);
        }
    }

    async void SignIn(string agent)
    {
        if (!Choices.IsEnabled) return;
        StartedSignIn = true;
        Choices.IsEnabled = Refresh.IsEnabled = false;
        Later.Content = "Cancel";
        Notice.Text = "Complete sign-in in your browser. Branch will check the account and open Ask Branch when you’re connected.";
        var token = lifetime.Token;
        bool ok = false;
        try { ok = await Task.Run(() => AgentLogin.Run(agent, true, token), token); }
        catch { }
        if (token.IsCancellationRequested) return;
        if (ok) { Finish(agent); return; }
        Choices.IsEnabled = Refresh.IsEnabled = true;
        Populate();
        Notice.Text = "Sign-in wasn’t confirmed. Retry or run " + (agent == Agents.Codex ? "codex login" : "claude auth login --claudeai") +
            " in a terminal, then click Refresh.";
    }

    async void PickModel(Button button, TextBlock status, int pass)
    {
        button.IsEnabled = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            string[] models = await Agents.Models(timeout.Token);
            if (pass != generation || !Choices.IsEnabled) return;
            if (models.Length == 0) throw new InvalidOperationException();
            Main.Options(button, models, Array.FindIndex(models, m => Agents.Ollama + " · " + m == selected),
                i => { if (pass == generation && Choices.IsEnabled) Finish(Agents.Ollama + " · " + models[i]); });
        }
        catch
        {
            if (pass != generation) return;
            status.Text = "No local model available";
            Notice.Text = "Start Ollama and install a model, then click Models again. No question was sent.";
        }
        finally { button.IsEnabled = true; }
    }

    void Finish(string name)
    {
        if (!Agents.Save(name))
        {
            Choices.IsEnabled = Refresh.IsEnabled = true;
            Notice.Text = "Branch couldn’t save your selection. Check permissions for your local Branch data folder.";
            return;
        }
        Choice = name;
        DialogResult = true;
    }
}

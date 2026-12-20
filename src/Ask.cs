using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.IO;

public partial class Ask : UserControl
{
    public event Action CloseRequested;
    internal Action<LocalQuery, Action<string>> Local;
    Entry item;
    string metadata, extra;
    CancellationTokenSource pending;
    readonly List<string> turns = new();
    int revision;
    public Ask()
    {
        InitializeComponent();
        AgentName.Text = Agents.Load();
        Agent.Click += (_, _) => Main.Options(Agent, Agents.Menu, Agents.IsModel(AgentName.Text) ? 2 : Array.IndexOf(Agents.Menu, AgentName.Text), ChooseAgent);
        Dismiss.Click += (_, _) => CloseRequested?.Invoke();
        ClearChat.Click += (_, _) => Reset();
        Include.Click += (_, _) => Expand();
        ReviewContext.Click += (_, _) => Preview();
        Done.Click += (_, _) => Inspection.Visibility = Visibility.Collapsed;
        Question.TextChanged += (_, _) => { Describe(); Placeholder.Visibility = Question.Text.Length > 0 ? Visibility.Hidden : Visibility.Visible; Send.IsEnabled = pending != null || !string.IsNullOrWhiteSpace(Question.Text); };
        Question.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; if (pending == null) Submit(); } };
        Send.Click += (_, _) => { if (pending != null) pending.Cancel(); else Submit(); };
    }
    internal void Choose(Entry e)
    {
        if (e == null) return;
        if (item?.Full == e.Full && item.Folder == e.Folder && item.Stamp == e.Stamp && item.Bytes == e.Bytes) { item = e; return; }
        item = e; Reset();
    }
    public void Stop() { revision++; pending?.Cancel(); pending = null; }
    string History => string.Join("\n\n", turns.TakeLast(3));
    string Context => metadata + (extra == null ? "" : "\n" + extra);
    void Preview()
    {
        PreviewText.Text = Context + (turns.Count > 0 ? "\n\nRecent conversation\n" + History : "") + "\n\nQuestion\n" + Question.Text;
        Inspection.Visibility = Visibility.Visible;
    }
    void Reset()
    {
        Stop(); turns.Clear(); extra = null; Transcript.Children.Clear(); Inspection.Visibility = Visibility.Collapsed;
        ItemName.Text = item.Name; ItemName.ToolTip = item.Full;
        Meta.Text = (item.Folder ? "Folder   ·   " + item.Caption : "File") + "   ·   " + item.Size + (item.Stamp == default ? "" : "   ·   " + item.Stamp.ToLocalTime().ToString("dd MMM yyyy"));
        metadata = (item.Folder ? "Folder" : "File") + " name: " + item.Name + "\n" + Meta.Text;
        if (item.Folder) metadata += $"\n{item.Dirs.Count} direct subfolders. Counts are indexed estimates. {item.Skipped} entries skipped.";
        Include.IsEnabled = item.Folder || Assistant.CanRead(item.Full);
        Include.ToolTip = item.Folder ? "Preview sample names and sizes" : "Supported text, source and Office files only";
        Question.Clear(); Idle(); Describe();
        Message("Branch", item.Folder ? "I can search this PC, compare copies, or explain the selected folder. File scans stay on this computer." : "I can explain the file type, suggest how to open it or help you understand its contents.");
        foreach (var q in item.Folder ? new[] { "Find duplicates and inactive files", "Show my largest files", "Find files I probably won’t use again", "What does this folder do?" } : new[] { "What is this file?", "How do I open it?", "What might depend on it?" })
        {
            var b = new Button { Content = new TextBlock { Text = q, TextWrapping = TextWrapping.Wrap }, Padding = new Thickness(7, 6, 7, 6), HorizontalAlignment = HorizontalAlignment.Left, Foreground = MainBrush("BlueInk") };
            b.Click += (_, _) => { Question.Text = q; Question.Focus(); Question.CaretIndex = q.Length; };
            Transcript.Children.Add(b);
        }
        Conversation.ScrollToTop(); Question.Focus();
    }
    static SolidColorBrush MainBrush(string c) => Palette.Get(c);
    void Describe()
    {
        if (item == null) return;
        Include.Content = extra != null ? "Remove sample" : item.Folder ? "+ Sample names" : Include.IsEnabled ? "+ Text excerpt" : "Details only";
        Info.Text = LocalQuery.Parse(Question.Text) != null ? "Local search on this PC. Nothing is sent to an agent." :
            AgentName.Text == Agents.Search ? "Search runs on this PC. Choose an agent above for explanations." :
            (extra == null ? "Sends name and details" : "Sends details and the previewed sample") +
            (turns.Count > 0 ? ", up to 3 prior exchanges" : "") + " and your question to " + Agents.Destination(AgentName.Text) + ".";
    }
    async void ChooseAgent(int choice)
    {
        if (pending != null) return;
        void Change(string name)
        {
            if (pending != null || AgentName.Text == name) return;
            AgentName.Text = name;
            string draft = Question.Text;
            if (item != null) Reset();
            Question.Text = draft;
            if (!Agents.Save(name)) WarnPreference();
        }
        void WarnPreference() => MessageBox.Show("Unable to save this preference. It applies only to this session.", "Branch");
        if (choice != 2) { Change(Agents.Menu[choice]); return; }
        Agent.IsEnabled = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var models = await Agents.Models(timeout.Token);
            if (models.Length == 0) throw new IOException();
            if (IsVisible && pending == null) Main.Options(Agent, models, Array.FindIndex(models, m => Agents.Ollama + " · " + m == AgentName.Text), i => Change(Agents.Ollama + " · " + models[i]));
        }
        catch { if (IsVisible) MessageBox.Show("Start Ollama on this PC and install a local model, then choose Ollama again.", "Branch"); }
        finally { Agent.IsEnabled = pending == null; }
    }
    async void Expand()
    {
        if (extra != null) { extra = null; Describe(); Inspection.Visibility = Visibility.Collapsed; return; }
        var target = item; int id = revision;
        try
        {
            if (item.Folder)
            {
                var lines = item.Dirs.Take(6).Select(x => "Folder: " + x.Name + " (" + x.Size + ")").Concat(item.Files.Take(6).Select(x => "File: " + x.Name + " (" + x.Size + ")")).ToArray();
                if (lines.Length == 0) throw new IOException();
                extra = "Sample of direct children:\n" + string.Join("\n", lines);
            }
            else
            {
                Include.IsEnabled = false;
                var text = await Task.Run(() => Assistant.Excerpt(target.Full));
                if (id != revision) return;
                if (string.IsNullOrWhiteSpace(text)) throw new IOException();
                extra = "Extracted text sample (up to 4,000 characters):\n" + text;
            }
            Describe(); Preview();
        }
        catch { if (id == revision) Info.Text = "No readable sample available. You can still ask about the name and details."; }
        finally { if (id == revision) Include.IsEnabled = true; }
    }
    void Message(string source, string text)
    {
        Transcript.Children.Add(new TextBlock { Text = source, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = MainBrush(source == "You" ? "Secondary" : "BlueInk"), Margin = new Thickness(0, 6, 0, 4) });
        Transcript.Children.Add(new TextBox { Text = text, IsReadOnly = true, IsReadOnlyCaretVisible = false, BorderThickness = new Thickness(0), Padding = new Thickness(0), Background = Brushes.Transparent, Foreground = MainBrush("Ink"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        Conversation.ScrollToEnd();
    }
    void Idle()
    {
        Agent.IsEnabled = true; Send.Content = "Send"; Progress.Text = "Enter to send"; Send.IsEnabled = !string.IsNullOrWhiteSpace(Question.Text);
    }
    internal async void Submit()
    {
        string q = Question.Text.Trim(); if (q.Length == 0 || pending != null || item == null) return;
        Inspection.Visibility = Visibility.Collapsed;
        if (turns.Count == 0) Transcript.Children.Clear();
        if (LocalQuery.Parse(q) is LocalQuery local && Local != null)
        {
            int id = revision;
            Question.Clear(); Message("You", q);
            Message("Branch", local.Tab == Shelf.Find ? "Searching indexed drives locally…" : "Checking local files in Storage review. You can stop the scan there. Nothing will be moved or recycled without confirmation.");
            Local(local, text => { if (revision == id) Message("Branch", text); }); return;
        }
        string agent = AgentName.Text;
        if (agent == Agents.Search) { Message("Branch", "Choose an explanation agent above, or try “Show my largest files”."); return; }
        Agent.IsEnabled = false;
        using var request = new CancellationTokenSource(); pending = request;
        Question.Clear(); Message("You", q); Send.Content = "Stop"; Send.IsEnabled = true; Progress.Text = "Asking " + (Agents.IsModel(agent) ? Agents.Ollama : agent) + "…";
        try
        {
            string details = Context, history = History;
            var answer = await Task.Run(() => Assistant.Answer(agent, q, details, history, request.Token), request.Token);
            if (pending != request) return;
            Message(agent, answer); turns.Add("Question: " + q + "\nAnswer: " + answer);
            if (turns.Count > 3) turns.RemoveAt(0); Describe();
        }
        catch (Exception ex)
        {
            if (pending != request) return;
            Message("Branch", request.IsCancellationRequested ? "Stopped." : ex is OperationCanceledException ? "Timed out. Try again." : ex is IOException ? ex.Message : "Could not reach " + agent + ". Check the installation and sign-in, then retry.");
            if (Question.Text.Length == 0) Question.Text = q;
        }
        finally { if (pending == request) { pending = null; Idle(); Question.Focus(); } }
    }
}

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.IO;
using System.Threading;
using System.Windows.Threading;

public partial class Main
{
    Ask assistant;
    void AskItem(Entry target = null)
    {
        target ??= Desk.IsVisible ? current : Library.IsVisible ? Library.FocusItem : Selected ?? current;
        if (target == null) { Warn("Select a file or open a folder first."); return; }
        if (assistant == null)
        {
            assistant = new Ask(); assistant.Local = RequestLocal;
            assistant.CloseRequested += HideAsk;
            AskHost.Child = assistant;
        }
        AskHost.Visibility = Visibility.Visible;
        ArrangeAsk();
        assistant.Choose(target); assistant.Question.Focus();
    }
    void ArrangeAsk()
    {
        if (AskHost.Visibility != Visibility.Visible) return;
        bool dock = ActualWidth >= (Library.IsVisible ? 1380 : 1290);
        RailSize(); Grid.SetColumn(AskHost, dock ? 2 : 1);
        AskHost.Background = Palette.Get(dock ? "Rail" : "Glow");
        AskHost.Width = dock ? Math.Clamp(ActualWidth * .276, 357, 480) : Math.Clamp(ActualWidth * .37, 357, 430);
    }
    void HideAsk()
    {
        AskHost.Visibility = Visibility.Collapsed; RailSize();
        AskHost.Child = null;
        assistant?.Stop(); assistant = null;
    }
    bool openAskWhenReady;
    internal void ConfigureAgent(bool welcome)
    {
        if (Desk.changing || dialog) return;
        var setup = new AgentSetup(this, Agents.Load(), welcome);
        try
        {
            dialog = true;
            setup.ShowDialog();
        }
        finally { dialog = false; }
        if (!IsVisible) return;
        Agents.DismissSetup();
        if (setup.Choice == null)
        {
            if (setup.StartedSignIn) assistant?.ApplyAgent(Agents.Load());
            return;
        }
        if (assistant != null) assistant.ApplyAgent(setup.Choice);
        else if (current == null) openAskWhenReady = true;
        else AskItem();
        assistant?.Question.Focus();
    }
    void SetupAsk()
    {
        ContentRendered += Welcome;
        void Welcome(object sender, EventArgs e)
        {
            ContentRendered -= Welcome;
            if (Agents.SetupDue() && Array.IndexOf(Environment.GetCommandLineArgs(), "--review") < 0) ConfigureAgent(true);
        }
        AskButton.Click += (_, _) => { if (assistant == null) AskItem(); else HideAsk(); };
        SizeChanged += (_, _) => ArrangeAsk();
        Closed += (_, _) => HideAsk();
        Rows.SelectionChanged += (_, _) => { if (assistant != null && Selected != null && !Desk.IsVisible && !Library.IsVisible) AskItem(Selected); };
        Library.Results.SelectionChanged += (_, _) => { if (assistant != null && Library.IsVisible && Library.FocusItem is Entry e) AskItem(e); };
    }
}
public partial class ChatFiles
{
    internal Entry FocusItem => FileRow is { } f ? new Entry { Full = f.Full, Bytes = f.Bytes, Stamp = f.Stamp.ToUniversalTime(), Count = 1 } : null;
}

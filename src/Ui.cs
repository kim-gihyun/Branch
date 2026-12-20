using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Linq;

public partial class Main
{
    internal static void Options(Button owner, string[] labels, int selected, Action<int> choose)
    {
        var menu = new ContextMenu { PlacementTarget = owner, Placement = PlacementMode.Bottom, MinWidth = 145 };
        foreach (var title in labels)
        {
            int i = menu.Items.Count;
            var item = new MenuItem { Header = title, IsChecked = i == selected, Padding = new Thickness(8, 6, 8, 6) };
            item.Click += (_, _) => choose(i);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    void ToggleChats(bool visible)
    {
        if (Desk.changing) return;
        if (Desk.IsVisible) ShowDesk(false);
        if (visible != Library.IsVisible) HideAsk();
        StoragePanel.Visibility = TrailPanel.Visibility = InfoPanel.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (visible) Library.Enter(); else Library.Leave();
        Chats.Background = visible ? B("Active") : Brushes.Transparent;
        RailSize();
        SelectPlace(); if (!visible) { ResizeMap(); Chats.Focus(); } else RevealLibrary();
    }
    void Header()
    {
        SetVisuals();
        Label(Chats, "\uE8BD", "Chatbots");
        Chats.Click += (_, _) => ToggleChats(!Library.IsVisible);
        Library.Back += () => ToggleChats(false);
        Library.Navigate += p => { ToggleChats(false); Visit(p); };
        Closed += (_, _) => Library.Leave();
        Theme.Click += (_, _) => { Palette.Set(!Palette.Dark); Appearance(); Draw(); };
        SizeChanged += (_, _) => RailSize(); RailSize();
    }
    bool ChatKey(Key key)
    {
        if (key == Key.J && Keyboard.Modifiers == ModifierKeys.Control) { ToggleChats(!Library.IsVisible); return true; }
        if (!Library.IsVisible) return false;
        if (key == Key.Escape || key == Key.Left && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) ToggleChats(false);
        else if (key == Key.F5) Library.Refresh();
        else if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) Library.Find();
        else return false;
        return true;
    }
}

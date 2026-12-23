using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Collections.Generic;

static class Palette
{
    static readonly Dictionary<string, (string light, string dark)> tones = new()
    {
        ["Paper"] = ("#FAFAF8", "#0C0D10"),
        ["Glow"] = ("#FFFFFF", "#14171D"),
        ["Edge"] = ("#F3F3EF", "#08090C"),
        ["Ink"] = ("#161618", "#F2F2F0"),
        ["Secondary"] = ("#58585F", "#A5A7B0"),
        ["Primary"] = ("#F6161618", "#F6F2F2F0"),
        ["Inverse"] = ("#FFFFFF", "#0C0D10"),
        ["Rail"] = ("#AEFFFFFF", "#A5101216"),
        ["Surface"] = ("#D9FFFFFF", "#DC16191F"),
        ["Glass"] = ("#88FFFFFF", "#8816191F"),
        ["Field"] = ("#CFF0F0ED", "#CD20232B"),
        ["Hover"] = ("#14141418", "#14FFFFFF"),
        ["Pressed"] = ("#24141418", "#24FFFFFF"),
        ["Line"] = ("#16141418", "#16FFFFFF"),
        ["Rim"] = ("#29141418", "#29FFFFFF"),
        ["Active"] = ("#DAE8E8E3", "#DE282C35"),
        ["Selection"] = ("#222F68D8", "#3865A8FF"),
        ["Jade"] = ("#0E8A6B", "#28C29A"),
        ["Clay"] = ("#C86442", "#E08262"),
        ["Blue"] = ("#2F68D8", "#65A8FF"),
        ["JadeInk"] = ("#06664E", "#53D7B7"),
        ["ClayInk"] = ("#9A4024", "#F69C7C"),
        ["BlueInk"] = ("#2456B7", "#8EBEFF"),
        ["Danger"] = ("#AC2F39", "#F28A92"),
        ["DangerTint"] = ("#11C63E48", "#16E87A82"),
        ["JadeTint"] = ("#190E8A6B", "#2428C29A"),
        ["ClayTint"] = ("#19C86442", "#24E08262"),
        ["BlueTint"] = ("#192F68D8", "#2465A8FF")
    };
    static readonly Dictionary<string, SolidColorBrush> paint = new();
    public static bool Dark { get; private set; }
    static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Branch", "appearance.txt");
    public static void Start()
    {
        bool dark = false;
        try { dark = File.ReadAllText(FileName) == "dark"; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        Set(dark);
    }
    public static void Set(bool dark)
    {
        Dark = dark;
        foreach (var (key, pair) in tones)
        {
            var c = (Color)ColorConverter.ConvertFromString(dark ? pair.dark : pair.light);
            if (paint.TryGetValue(key, out var b) && !b.IsFrozen) b.Color = c;
            else paint[key] = new SolidColorBrush(c);
            // Resource lookup can freeze brushes. Keep live row and control brushes independent.
            var resource = new SolidColorBrush(c); resource.Freeze();
            Application.Current.Resources[key] = resource;
        }
        try { Directory.CreateDirectory(Path.GetDirectoryName(FileName)); File.WriteAllText(FileName, dark ? "dark" : "light"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    public static SolidColorBrush Get(string key) => paint[key];
}
public partial class Main
{
    void Appearance()
    {
        if (PresentationSource.FromVisual(this) != null)
        {
            int dark = Palette.Dark ? 1 : 0;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4);
        }
        SkyField.InvalidateVisual(); RailSize(); if (IsLoaded) PaintSky(0);
    }
    bool Compact => ActualWidth < 1200 || AskHost.Visibility == Visibility.Visible || Library.Visibility == Visibility.Visible;
    void RailSize()
    {
        bool small = Compact;
        Rail.Width = small ? 62 : 188;
        foreach (var t in new[] { Wordmark, PlacesLabel, ToolsLabel }) t.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        Brand.HorizontalAlignment = small ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        void Item(Button b, string code, string title)
        {
            Label(b, code, small ? "" : title);
            b.HorizontalContentAlignment = small ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            b.Padding = new Thickness(small ? 4 : 11, 0, 4, 0);
            b.ToolTip = title;
        }
        foreach (Button b in Places.Children)
        {
            var (title, code) = ((string, string))b.DataContext;
            Item(b, code, title);
        }
        Item(Trash, "\uE74D", "Recycle Bin"); Item(Choose, "\uE8DA", "Open folder");
        Item(ProjectsTool, "\uE8A9", "Projects"); ProjectsTool.ToolTip = "Project Constellations";
        Item(FreeTool, "\uE9CE", "Free up 10 GB"); FreeTool.ToolTip = "Plan a custom cleanup goal";
        Item(StorageTools, "\uE9D9", "Storage review"); StorageTools.ToolTip = "Storage review (Ctrl + K)";
        Item(Chats, "\uE8BD", "Chatbots"); Chats.ToolTip = "Chatbot outputs (Ctrl + J)";
        Item(Updates, "\uE895", updateLabel);
        Item(Theme, Palette.Dark ? "\uE706" : "\uE708", Palette.Dark ? "Light mode" : "Dark mode");
        Item(AskButton, "\uEA80", "Ask Branch"); AskButton.ToolTip = "Ask Branch (Ctrl + I)";
    }
}

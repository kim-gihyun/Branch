using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shapes;

public partial class Main
{
    static SolidColorBrush B(string hex)
    {
        if (!hex.StartsWith("#")) return Palette.Get(hex);
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b;
    }
    static TextBlock Txt(string t, double size, string color, bool bold = false) => new() { Text = t, FontSize = size, Foreground = B(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    new static TextBlock Icon(string code, double size = 15) => new() { Text = code, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, VerticalAlignment = VerticalAlignment.Center };
    static void Label(Button b, string code, string title = "")
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(Icon(code));
        if (title.Length > 0) p.Children.Add(new TextBlock { Text = title, Margin = new Thickness(9, 0, 0, 0) });
        b.Content = p;
    }
    string[] palette = { "JadeInk", "BlueInk", "ClayInk", "BlueInk", "JadeInk" };
    int page = 0;
    double zoom = 0;
    void Put(UIElement u, double x, double y)
    {
        Canvas.SetLeft(u, x); Canvas.SetTop(u, y); Map.Children.Add(u);
    }
    void Wire(double x, double y, double end, double top, string c)
    {
        var g = new StreamGeometry();
        using (var w = g.Open())
        {
            w.BeginFigure(new Point(x, y), false, false);
            var a = (end - x) * .56;
            w.BezierTo(new Point(x + a, y), new Point(end - a, top), new Point(end, top), true, false);
        }
        Map.Children.Add(new Path { Stroke = B(c), StrokeThickness = 1.3, Data = g, Opacity = .68, IsHitTestVisible = false });
    }
    void Node(Entry e, double x, double mid, double width, int level, string color)
    {
        bool root = level == 0, small = level == 2;
        double height = root ? 122 : small ? 48 : 94;
        var box = new Border { Width = width, Height = height, Background = B(root ? "BlueTint" : "Surface"), BorderBrush = B(root ? "Rim" : "Rim"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(small ? 8 : 10), Cursor = Cursors.Hand, ToolTip = e.Full + "\n" + e.Size + "   ·   " + e.Caption + (e.Skipped > 0 ? $"\n{e.Skipped:N0} items skipped" : "") };
        var p = new StackPanel { Margin = new Thickness(small ? 10 : 15, 0, small ? 9 : 15, 0), VerticalAlignment = VerticalAlignment.Center };
        var head = new DockPanel();
        double side = small ? 15 : 20;
        var ico = Layers(side, root ? "Ink" : color.Replace("Ink", ""), root, e.Root);
        ico.VerticalAlignment = VerticalAlignment.Center;
        ico.Margin = new Thickness(0, 0, small ? 7 : 9, 0);
        head.Children.Add(ico);
        if (!root)
        {
            var more = Icon("\uE76C", 10); more.Foreground = B("Secondary"); DockPanel.SetDock(more, Dock.Right); head.Children.Add(more);
        }
        head.Children.Add(Txt(e.Name, root ? 17 : small ? 13.8 : 15.5, root ? "Ink" : "Ink", true));
        p.Children.Add(head);
        if (root)
        {
            var total = Txt(loading && e.PC && e.Count == 0 ? "Scanning…" : e.Size, 27, "Ink", true); total.Margin = new Thickness(0, 5, 0, 1); p.Children.Add(total);
            p.Children.Add(Txt(e.Caption, 13, "Secondary"));
        }
        else if (small)
        {
            var detail = Txt((e.Pending ? "Scanning  ·  " : "") + e.Size + "  ·  " + e.Caption, 12.5, "Secondary"); detail.Margin = new Thickness(21, 1, 0, 0); p.Children.Add(detail);
        }
        else
        {
            var line = new DockPanel { Margin = new Thickness(0, 6, 0, 9) };
            var count = Txt(e.Caption, 13, "Secondary"); DockPanel.SetDock(count, Dock.Right); line.Children.Add(count);
            line.Children.Add(Txt(e.Size, 15, color, true)); p.Children.Add(line);
            double pct = e.Parent.Bytes > 0 ? (double)e.Bytes / e.Parent.Bytes : 0;
            if (e.Root && disks.TryGetValue(e.Full, out var disk))
            {
                pct = disk.Share;
                count.Text = disk.Free + " free"; line.Children.Clear();
                var info = Txt(e.Pending ? "Scanning…   ·   " + disk.Free + " free" : e.Size + "  ·  " + e.Caption, 12.5, color, true); line.Children.Add(info);
            }
            var bar = new Grid { Height = 5 };
            bar.Children.Add(new Border { Background = B("Rim"), CornerRadius = new CornerRadius(3) });
            bar.Children.Add(new Border { Background = B(color), Width = Math.Max(pct > 0 ? 3 : 0, (width - 32) * Math.Min(1, pct)), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3) });
            p.Children.Add(bar);
        }
        box.Child = p;
        box.MouseEnter += (_, _) => { if (!root) box.BorderBrush = B(color); };
        box.MouseLeave += (_, _) => { if (!root) box.BorderBrush = B("Rim"); };
        box.MouseLeftButtonUp += (_, a) => { if (!root) Go(e); else { mode = 2; ShowList(true); } a.Handled = true; };
        box.ContextMenu = MenuFor(e);
        Put(box, x, mid - height / 2);
    }
    int perPage = 5, preview = 2;
    bool Narrow => View.ActualHeight < 390 || View.ActualWidth < 667;
    int Capacity => radial ? (Narrow ? 3 : 5) : Math.Clamp((int)((View.ActualHeight - 16) / 98), 3, 5);
    int Preview => View.ActualWidth < 685 ? 0 : current?.PC == true && current.Dirs.Count <= 2 ? Capacity : 2;
    void ResizeMap()
    {
        if (radial && current != null) { page = page * perPage / Capacity; Draw(); return; }
        if (current != null && (perPage != Capacity || preview != Preview)) { page = page * perPage / Capacity; Draw(); }
        else Scale();
    }
    void Draw()
    {
        Map.Children.Clear(); if (current == null) return;
        perPage = Capacity; preview = Preview;
        int n = current.Dirs.Count, pages = Math.Max(1, (n + perPage - 1) / perPage); page = Math.Clamp(page, 0, pages - 1);
        var branches = current.Dirs.Skip(page * perPage).Take(perPage).ToArray();
        Previous.IsEnabled = page > 0; Next.IsEnabled = page + 1 < pages;
        PageLabel.Text = n == 0 ? "" : $"{page * perPage + 1}–{page * perPage + branches.Length}  of  {n:N0}";
        MapTitle.Text = current.PC ? "Storage map" : $"Folder map   ·   {n:N0} subfolder{(n == 1 ? "" : "s")}";
        Hint.Text = current.PC ? "Bars show drive usage. Select a drive or folder to explore." : "Select a branch to explore   ·   Bars show share of parent";
        if (radial) { Orbit(branches); return; }
        LayoutMode.Content = "Radial view"; LayoutMode.ToolTip = "Arrange folders around the center";
        int max = preview;
        var heights = branches.Select(d => Math.Max(112, Math.Min(max, d.Dirs.Count) * 55 + 9)).ToArray();
        double h = Math.Max(155, heights.Sum() + 10);
        Map.Height = h;
        Map.Width = n == 0 ? 230 : max > 0 && branches.Any(d => d.Dirs.Count > 0) ? 804 : 522;
        double pos = 5;
        for (int i = 0; i < branches.Length; i++)
        {
            double middle = pos + heights[i] / 2.0; pos += heights[i]; var d = branches[i]; string c = palette[i];
            Wire(213, h / 2, 271, middle, c);
            var kids = d.Dirs.Take(max).ToArray();
            for (int j = 0; j < kids.Length; j++)
            {
                double at = middle + (j - (kids.Length - 1) / 2.0) * 55;
                Wire(511, middle, 560, at, c); Node(kids[j], 560, at, 231, 2, c);
            }
            Node(d, 271, middle, 240, 1, c);
        }
        Node(current, 12, h / 2, 201, 0, "Rim");
        if (animateNext && Motion)
        {
            var shift = new TranslateTransform();
            Map.RenderTransform = shift;
            shift.BeginAnimation(TranslateTransform.XProperty, Ease(20, 0, 300));
            Map.BeginAnimation(OpacityProperty, Ease(.45, 1, 245));
        }
        animateNext = false;
        Scale();
    }
    double factor = 1;
    void Scale()
    {
        if (double.IsNaN(Map.Width)) return;
        factor = zoom > 0 ? zoom : Math.Clamp(Math.Min((View.ActualWidth - 12) / Map.Width, (View.ActualHeight - 10) / Map.Height), radial ? .54 : .72, 1.25);
        bool fits = zoom == 0 && Map.Width * factor <= View.ActualWidth && Map.Height * factor <= View.ActualHeight;
        View.HorizontalScrollBarVisibility = View.VerticalScrollBarVisibility = fits ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        Map.LayoutTransform = new ScaleTransform(factor, factor);
        Fit.Content = zoom == 0 ? "Fit" : factor.ToString("P0");
    }
}

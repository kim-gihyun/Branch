using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Runtime.InteropServices;
using System.Windows.Interop;

public partial class Main
{
    bool radial = true, animateNext = true;
    FontFamily Face => (FontFamily)FindResource("Face");
    static bool Motion => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle, int key, ref int value, int len);
    void SetVisuals()
    {
        SourceInitialized += (_, _) => Appearance();
        LayoutMode.Click += (_, _) =>
        {
            radial = !radial; animateNext = true; zoom = 0; page = 0; Draw();
        };
        Previous.PreviewMouseLeftButtonDown += (_, _) => animateNext = true;
        Next.PreviewMouseLeftButtonDown += (_, _) => animateNext = true;
        View.PreviewMouseLeftButtonDown += (_, a) => Burst(a.GetPosition(Sparks));
        StartSky();
    }
    static DoubleAnimation Ease(double start, double stop, int ms, int delay = 0) => new(start, stop, TimeSpan.FromMilliseconds(ms))
    {
        BeginTime = TimeSpan.FromMilliseconds(delay),
        EasingFunction = new ExponentialEase { Exponent = 4, EasingMode = EasingMode.EaseOut },
        FillBehavior = FillBehavior.Stop
    };
    void Burst(Point origin)
    {
        if (!Motion || Sparks.Children.Count > 125) return;
        var layer = new Canvas { Width = 1, Height = 1 };
        Canvas.SetLeft(layer, origin.X); Canvas.SetTop(layer, origin.Y); Sparks.Children.Add(layer);
        var rnd = new Random();
        for (int j = 0; j < 21; j++)
        {
            double a = rnd.NextDouble() * Math.PI * 2, r = 12 + 66 * rnd.NextDouble(), sz = .9 + 2.5 * rnd.NextDouble();
            var tr = new TranslateTransform();
            var dot = new Ellipse { Fill = B(Tones[j % 3]), Width = sz, Height = sz, RenderTransform = tr };
            tr.BeginAnimation(TranslateTransform.XProperty, Ease(0, r * Math.Cos(a), 535));
            tr.BeginAnimation(TranslateTransform.YProperty, Ease(0, r * Math.Sin(a), 535));
            layer.Children.Add(dot);
        }
        var ring = new Ellipse { Width = 165, Height = 165, Stroke = B("Rim"), StrokeThickness = 1, RenderTransformOrigin = new(.5, .5) };
        Canvas.SetTop(ring, -82); Canvas.SetLeft(ring, -82); layer.Children.Add(ring);
        var sc = new ScaleTransform(); ring.RenderTransform = sc;
        sc.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(.04, 1, 540)); sc.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(.04, 1, 540));
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(490)); fade.Completed += (_, _) => Sparks.Children.Remove(layer);
        layer.BeginAnimation(OpacityProperty, fade);
    }
    void RevealLibrary()
    {
        if (!Motion) return;
        Library.BeginAnimation(OpacityProperty, Ease(.55, 1, 275));
    }
    void Orbit(Entry[] entries)
    {
        Map.Width = 800; Map.Height = Narrow ? Math.Clamp((View.ActualHeight - 14) * 800 / Math.Max(1, View.ActualWidth - 14), 450, 690) : 500;
        LayoutMode.Content = "Tree view"; LayoutMode.ToolTip = "Show the next two folder levels";
        Hint.Text = entries.Length > 0 ? current.PC ? "Bars show drive usage" : "Bars show share of this folder" : "Select a file in the list";
        MapTitle.Text = current.PC ? "Storage map" : "Folder map";
        var center = new Point(400, Map.Height / 2);
        Ring(center);
        var pts = entries.Length switch
        {
            1 => new Point[] { new(659, center.Y) },
            2 => new Point[] { new(144, center.Y - Map.Height * .2), new(655, center.Y + Map.Height * .2) },
            3 => new Point[] { new(400, Map.Height * .14), new(654, Map.Height * .80), new(146, Map.Height * .80) },
            4 => new Point[] { new(168, 99), new(632, 99), new(632, 401), new(168, 401) },
            _ => new Point[] { new(400, 62), new(668, 201), new(595, 427), new(205, 427), new(132, 201) }
        };
        for (int i = 0; i < entries.Length; i++)
        {
            var direction = pts[i] - center;
            double length = direction.Length; direction.Normalize();
            var ink = B(Tones[i % 3]); double gap = Math.Abs(direction.X) > .82 ? 116 : entries[i].Root ? 113 : 69;
            var end = length - gap;
            if (end > 127)
            {
                var path = new Line
                {
                    X1 = center.X + direction.X * 117,
                    Y1 = center.Y + direction.Y * 117,
                    X2 = center.X + direction.X * end,
                    Y2 = center.Y + direction.Y * end,
                    Stroke = ink,
                    StrokeThickness = 1.6,
                    StrokeDashArray = new DoubleCollection { .3, 2.7 },
                    StrokeDashCap = PenLineCap.Round,
                    Opacity = .64,
                    IsHitTestVisible = false
                };
                Put(path, 0, 0); if (animateNext && Motion) path.BeginAnimation(OpacityProperty, Glide(0, .64, 360));
            }
            var point = center + direction * Math.Max(114, end);
            var dot = new Ellipse { Width = 6, Height = 6, Fill = ink, IsHitTestVisible = false }; Put(dot, point.X - 3, point.Y - 3);
            if (animateNext && Motion) dot.BeginAnimation(OpacityProperty, Glide(0, 1, 360));
        }
        for (int i = 0; i < entries.Length; i++) Satellite(entries[i], pts[i], false, i);
        Satellite(current, center, true, -1);
        anchor = null; returning = null;
        animateNext = false; Scale();
    }
    void StreamTo(Point p)
    {
        Point center = new(400, Map.Height / 2);
        var v = p - center;
        var normal = new Vector(-v.Y, v.X); normal.Normalize();
        var stream = new Canvas { IsHitTestVisible = false };
        Put(stream, 0, 0);
        var random = new Random();
        for (int i = 0; i < 24; i++)
        {
            var start = center + v * .26 + normal * (random.NextDouble() - .5) * 23;
            var end = center + v * .65 + normal * (random.NextDouble() - .5) * 6;
            var dot = new Ellipse { Width = 2, Height = 2, Fill = B(Tones[i % 3]), Opacity = 0 };
            var shift = new TranslateTransform();
            dot.RenderTransform = shift;
            stream.Children.Add(dot);
            int delay = i * 11;
            var alpha = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { BeginTime = TimeSpan.FromMilliseconds(delay), AutoReverse = true, FillBehavior = FillBehavior.Stop };
            dot.BeginAnimation(OpacityProperty, alpha);
            shift.BeginAnimation(TranslateTransform.XProperty, Ease(start.X, end.X, 380, delay));
            shift.BeginAnimation(TranslateTransform.YProperty, Ease(start.Y, end.Y, 380, delay));
        }
        var clock = Ease(1, 0, 670);
        clock.EasingFunction = null;
        clock.Completed += (_, _) => Map.Children.Remove(stream);
        stream.BeginAnimation(OpacityProperty, clock);
    }
    void Satellite(Entry entry, Point p, bool core, int index)
    {
        double width = core ? 198 : 224;
        var panel = new StackPanel { Width = width };
        void Add(TextBlock t)
        {
            t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Stretch; panel.Children.Add(t);
        }
        var tone = core ? "Ink" : Tones[index % 3];
        var symbol = Layers(core ? 63 : entry.Root ? 53 : 46, tone, core, entry.Root);
        symbol.Margin = new Thickness(0, 0, 0, core ? 7 : 5); panel.Children.Add(symbol);
        var title = Txt(entry.Name, core ? 29 : Narrow ? 22 : 18, "Ink", true);
        title.FontFamily = Face;
        if (core) title.FontWeight = FontWeights.Bold;
        if (entry.Name.Length > 13) title.FontSize = core ? 19 : 16;
        if (entry.Name.Length > (core ? 10 : 15)) { title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = title.FontSize * 2.62; title.Text = entry.Name.Replace("_", "_\u200B").Replace("-", "-\u200B"); }
        if (Narrow && !core) title.FontSize = Math.Max(19, title.FontSize);
        if (!double.IsInfinity(title.MaxHeight)) title.MaxHeight = title.FontSize * 2.62;
        Add(title);
        bool pending = entry.Pending || (entry.PC && loading);
        var info = Txt((pending && entry.Count == 0 ? "Scanning…" : (pending ? "~ " : "") + entry.Size + "   ·   " + entry.Caption), Narrow ? 18 : core ? 14 : 12.5, "Secondary");
        info.Margin = new Thickness(0, 5, 0, 0); if (core && Narrow) info.FontSize = 16; Add(info);
        if (!core)
        {
            bool volume = disks.TryGetValue(entry.Full, out var disk);
            double share = volume ? disk.Share : current.Bytes == 0 ? 0 : (double)entry.Bytes / current.Bytes;
            var line = new Grid { Width = 126, Height = 4, Margin = new Thickness(0, 8, 0, 0) };
            line.Children.Add(new Border { Background = B("Line"), CornerRadius = new CornerRadius(2) });
            line.Children.Add(new Border { Background = B(tone), CornerRadius = new CornerRadius(2), Width = Math.Clamp(126 * share, share > 0 ? 3 : 0, 126), HorizontalAlignment = HorizontalAlignment.Left });
            panel.Children.Add(line);
            if (volume)
            {
                var free = Txt($"{disk.Free} free   ·   {share:P0} used", Narrow ? 16 : 13, "Secondary"); free.Margin = new Thickness(0, 6, 0, 0); Add(free);
            }
        }
        var shell = new Border { Tag = entry, Child = panel, Width = width, Height = core ? 158 : entry.Root ? 135 : 122, Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true, ContextMenu = MenuFor(entry), ToolTip = entry.Full + "\n" + entry.Size + "   ·   " + entry.Caption, RenderTransformOrigin = new(.5, .5) };
        panel.VerticalAlignment = VerticalAlignment.Center;
        var tr = new TranslateTransform(); panel.RenderTransform = tr;
        void Hover(bool on)
        {
            title.Foreground = B(on ? (core ? "BlueInk" : tone + "Ink") : "Ink");
            if (on && !core && Motion) StreamTo(p); if (Motion) tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(on ? -4 : 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }
        void Select() { if (core) SetMode(2); else Go(entry); }
        shell.MouseEnter += (_, _) => Hover(true); shell.MouseLeave += (_, _) => Hover(false);
        shell.GotKeyboardFocus += (_, _) => Hover(true); shell.LostKeyboardFocus += (_, _) => Hover(false);
        shell.KeyDown += (_, a) => { if (a.Key is Key.Enter or Key.Space) { Select(); a.Handled = true; } };
        shell.MouseLeftButtonUp += (_, a) => { Select(); a.Handled = true; };
        System.Windows.Automation.AutomationProperties.SetName(shell, entry.Name + " " + entry.Size);
        Put(shell, p.X - width / 2, p.Y - shell.Height / 2);
        Arrive(shell, p, core, index);
    }
}

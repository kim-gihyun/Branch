using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Linq;

public partial class Main
{
    readonly Sky field = new() { Width = 320, Height = 320, Annular = true, IsHitTestVisible = false };
    readonly Stopwatch watch = Stopwatch.StartNew();
    double orbitTime, lastFrame = -1, attraction, beat = -10, lastPointer = -10;
    double settleAt;
    bool refreshPending;
    Point latest, lens;
    Vector wake;
    bool tracking, listening;
    void Aim(Point p)
    {
        if (!tracking) { lens = p; wake = default; }
        latest = p; tracking = true; lastPointer = watch.Elapsed.TotalSeconds;
    }
    void StartSky()
    {
        PreviewMouseMove += (_, e) => Aim(e.GetPosition(SkyField));
        MouseLeave += (_, _) => tracking = false;
        Deactivated += (_, _) => tracking = false;
        StateChanged += (_, _) => WatchSky();
        IsVisibleChanged += (_, _) => WatchSky();
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += ParametersChanged;
            WatchSky(); PaintSky(0);
        };
        SkyField.SizeChanged += (_, _) => { if (!Motion) PaintSky(0); };
        Closed += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= ParametersChanged;
            CompositionTarget.Rendering -= Frame;
        };
    }
    void ParametersChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is "ClientAreaAnimation" or "HighContrast")
        {
            WatchSky(); PaintSky(0);
        }
    }
    void WatchSky()
    {
        bool active = IsVisible && WindowState != WindowState.Minimized && Motion;
        if (!Motion && refreshPending) { refreshPending = false; Draw(); }
        if (active == listening) return;
        listening = active; lastFrame = -1;
        if (active) CompositionTarget.Rendering += Frame;
        else CompositionTarget.Rendering -= Frame;
    }
    void Frame(object sender, EventArgs args)
    {
        double now = watch.Elapsed.TotalSeconds;
        double dt = lastFrame < 0 ? .016 : now - lastFrame;
        if (refreshPending && now >= settleAt) { refreshPending = false; Draw(); }
        bool interactive = now - lastPointer < .40 || orbitTime - beat < .65;
        if (lastFrame >= 0 && dt < (interactive ? .014 : IsActive ? .029 : .095)) return;
        lastFrame = now;
        PaintSky(Math.Min(.08, dt));
    }
    void PaintSky(double dt)
    {
        if (!Motion) { attraction = 0; wake = default; beat = -10; }
        else
        {
            orbitTime += dt;
            attraction += ((tracking ? 1 : 0) - attraction) * (1 - Math.Exp(-dt * (tracking ? 18 : 5.5)));
            var step = (latest - lens) * (1 - Math.Exp(-dt * 24));
            lens += step;
            var speed = step * (.013 / Math.Max(dt, .001));
            if (speed.Length > 15) speed *= 15 / speed.Length;
            wake += (speed - wake) * (1 - Math.Exp(-dt * 15));
        }
        SkyField.Paint(orbitTime, lens, wake, attraction, 0);
        var at = field.IsVisible ? SkyField.TranslatePoint(lens, field) : new Point(160, 160);
        double t = (orbitTime - beat) / .55;
        double pulse = t < 1 ? Math.Sin(Math.PI * t) * Math.Exp(-1.6 * t) : 0;
        if (field.IsVisible || !Motion) field.Paint(orbitTime, at, wake, attraction, pulse);
    }
    void Ring(Point center)
    {
        Put(field, center.X - 160, center.Y - 160);
        if (animateNext && Motion) beat = orbitTime;
        if (!Motion || lastFrame < 0) field.Paint(orbitTime, new Point(160, 160), default, 0, 0);
    }

    // Use the positions actually visible under the pointer, even during a second click.
    Point? anchor;
    Entry returning;
    Canvas outgoing;
    void Depart(Entry destination)
    {
        anchor = null; returning = null; refreshPending = false; settleAt = 0;
        if (outgoing != null) { Sparks.Children.Remove(outgoing); outgoing = null; }
        if (!Motion || current == null || destination == current || !Map.IsVisible || Map.Children.Count == 0) return;
        settleAt = watch.Elapsed.TotalSeconds + .46;
        var nodes = Map.Children.OfType<Border>().ToArray();
        var target = nodes.FirstOrDefault(b => ReferenceEquals(b.Tag, destination));
        if (radial && target != null)
        {
            anchor = target.TranslatePoint(new Point(target.Width / 2, target.Height / 2), Map);
        }
        else if (radial && current.Parent == destination) returning = current;
        var origin = Map.TranslatePoint(new Point(), Sparks);
        var old = new Canvas { Width = Map.Width, Height = Map.Height, IsHitTestVisible = false, RenderTransformOrigin = new(.5, .5) };
        var move = new TranslateTransform();
        var scale = new ScaleTransform(factor, factor);
        var group = new TransformGroup();
        group.Children.Add(scale); group.Children.Add(move); old.RenderTransform = group;
        Canvas.SetLeft(old, origin.X + (factor - 1) * Map.Width * .5);
        Canvas.SetTop(old, origin.Y + (factor - 1) * Map.Height * .5);
        foreach (var item in Map.Children.Cast<UIElement>().ToArray())
        {
            if (item == field || item == target || item is Canvas) continue;
            if (returning != null && item is Border node && ReferenceEquals(node.Tag, current)) continue;
            Map.Children.Remove(item); old.Children.Add(item);
        }
        outgoing = old; Sparks.Children.Add(old);
        Vector delta = anchor.HasValue ? (new Point(400, Map.Height / 2) - anchor.Value) * .19 : new Vector(radial ? 0 : -30, 0);
        move.BeginAnimation(TranslateTransform.XProperty, Ease(0, delta.X, 220));
        move.BeginAnimation(TranslateTransform.YProperty, Ease(0, delta.Y, 220));
        var end = factor * (returning == null ? 1.08 : .88);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(factor, end, 220));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(factor, end, 220));
        var fade = Ease(1, 0, 190); fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        fade.Completed += (_, _) => { Sparks.Children.Remove(old); if (outgoing == old) outgoing = null; };
        old.BeginAnimation(OpacityProperty, fade);
    }
    static DoubleAnimation Glide(double from, double to, int ms, int delay = 0)
    {
        var a = Ease(from, to, ms, delay);
        a.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut };
        return a;
    }
    void Arrive(Border node, Point p, bool core, int index)
    {
        if (!animateNext || !Motion) return;
        bool back = !core && ReferenceEquals(node.Tag, returning);
        bool shared = core && anchor.HasValue || back;
        var center = new Point(400, Map.Height / 2);
        var delta = core ? (anchor ?? center) - center : (center - p) * (back ? 1 : returning != null ? -.12 : .22);
        var move = new TranslateTransform();
        var scale = new ScaleTransform();
        var group = new TransformGroup(); group.Children.Add(scale); group.Children.Add(move);
        node.RenderTransform = group;
        int delay = shared ? 0 : core ? 45 : 60 + index * 13;
        int ms = shared ? 365 : 335;
        double start = shared ? (back ? 1.24 : .77) : core ? .93 : .89;
        if (!shared) node.Opacity = 0;
        DoubleAnimation Travel(double x, double to) => shared ? Glide(x, to, ms) : Ease(x, to, ms, delay);
        move.BeginAnimation(TranslateTransform.XProperty, Travel(delta.X, 0));
        move.BeginAnimation(TranslateTransform.YProperty, Travel(delta.Y, 0));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Travel(start, 1));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Travel(start, 1));
        if (!shared)
        {
            var fade = Ease(0, 1, 240, delay); fade.FillBehavior = FillBehavior.HoldEnd;
            node.BeginAnimation(OpacityProperty, fade);
        }
    }
}

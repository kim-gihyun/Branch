using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Media.Animation;
using System.Linq;

public partial class Main
{
    static LinearGradientBrush Blend(string top, string bottom)
    {
        var brush = new LinearGradientBrush(B(top).Color, B(bottom).Color, 90); brush.Freeze(); return brush;
    }
    static FrameworkElement BrandIcon(double width)
    {
        var canvas = new Canvas { Width = 64, Height = 54 };
        void PathShape(string data, string a, string b = null, string stroke = null, double weight = 1)
        {
            canvas.Children.Add(new Path { Data = Geometry.Parse(data), Fill = b == null ? B(a) : Blend(a, b), Stroke = stroke == null ? null : B(stroke), StrokeThickness = weight, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
        void Rect(double x, double y, double w, double h, double r, string a, string b = null)
        {
            var box = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = b == null ? B(a) : Blend(a, b) };
            Canvas.SetLeft(box, x); Canvas.SetTop(box, y); canvas.Children.Add(box);
        }
        Rect(5, 0, 54, 54, 14, "#2A2C33", "#121317");
        PathShape("M17,27 H25 C34,27 27,14 38,14 H45 M25,27 C34,27 27,40 38,40 H45", "#00000000", null, "#F2FEFF", 3.6);
        Rect(11, 21, 12, 12, 6, "#61DCB9", "#19A982"); Rect(39, 8, 12, 12, 6, "#8AB9FF", "#4D88F2"); Rect(39, 34, 12, 12, 6, "#FFB793", "#D87450");
        return new Viewbox { Width = width, Height = width * 54 / 64, Child = canvas, Stretch = Stretch.Uniform, IsHitTestVisible = false };
    }
    void SelectPlace()
    {
        int i = 0;
        foreach (Button button in Places.Children)
        {
            bool on = !Desk.IsVisible && !Library.IsVisible && current != null && (i == 0 ? current.PC : current.Full.Equals((string)button.Tag, StringComparison.OrdinalIgnoreCase));
            button.Background = on ? B("Active") : Brushes.Transparent;
            button.Foreground = B(on ? "Ink" : "Secondary"); i++;
        }
    }
    void Polish()
    {
        Mark.Child = BrandIcon(30);

        AddHandler(Button.PreviewMouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((_, e) =>
        {
            if (!Motion || e.OriginalSource is not DependencyObject origin) return;
            var obj = origin;
            while (obj != null && obj is Visual && obj is not Button) obj = VisualTreeHelper.GetParent(obj);
            if (obj is not Button b) return;
            b.RenderTransformOrigin = new(.5, .5); var scale = new ScaleTransform();
            b.RenderTransform = scale;
            var anim = new DoubleAnimation(.952, 1, TimeSpan.FromMilliseconds(210)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim); scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }), true);
    }
}

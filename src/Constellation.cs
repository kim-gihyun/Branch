using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

public partial class Main
{
    static readonly string[] Tones = { "Jade", "Blue", "Clay" };
    static Image Layers(double size, string tone, bool core, bool drive)
    {
        var drawing = new DrawingGroup();
        var tile = Geometry.Parse("M 4,17 L 28,5 Q 32,3 36,5 L 60,17 Q 65,20 60,23 L 36,35 Q 32,37 28,35 L 4,23 Q -1,20 4,17 Z");
        using (var d = drawing.Open())
        {
            for (int j = 2; j >= 0; j--)
            {
                var c = B(core ? Tones[j] : tone).Color;
                d.PushTransform(new TranslateTransform(0, j * 10));
                var ink = new SolidColorBrush(c);
                var soft = new SolidColorBrush(c) { Opacity = .22 };
                var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.82, 1) };
                Color Mix(double t)
                {
                    var back = B("Glow").Color;
                    return Color.FromRgb((byte)(back.R * (1 - t) + c.R * t), (byte)(back.G * (1 - t) + c.G * t), (byte)(back.B * (1 - t) + c.B * t));
                }
                fill.GradientStops.Add(new(Mix(j == 0 ? .15 : .5), 0));
                fill.GradientStops.Add(new(Mix(j == 0 ? .65 : .94), 1));
                d.PushTransform(new TranslateTransform(0, 3));
                d.DrawGeometry(soft, new Pen(soft, 1.5), tile); d.Pop();
                d.DrawGeometry(fill, new Pen(ink, 1.5), tile);
                if (j == 0)
                {
                    d.DrawLine(new Pen(new SolidColorBrush(Colors.White) { Opacity = .68 }, 1.6), new(7, 19), new(29, 8));
                    if (drive)
                    {
                        d.DrawEllipse(ink, null, new(32, 20), 11, 5.5);
                        d.DrawEllipse(B("Glow"), null, new(32, 20), 3, 1.5);
                    }
                    else
                    {
                        var line = new Pen(ink, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                        d.DrawLine(line, new(21, 19), new(32, 13.5)); d.DrawLine(line, new(26, 22), new(42, 14));
                    }
                }
                d.Pop();
            }
        }
        drawing.Freeze();
        return new Image { Source = new DrawingImage(drawing), Width = size, Height = size * .86, Stretch = Stretch.Uniform, IsHitTestVisible = false };
    }
}

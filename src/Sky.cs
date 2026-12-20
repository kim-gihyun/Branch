using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Two shared pixel surfaces, independent of the file list and its layout.
public sealed class Sky : FrameworkElement
{
    internal bool Annular;
    readonly record struct Particle(double Phase, double Orbit, double Depth, double Power, int Tint);
    Particle[] stars;
    WriteableBitmap surface;
    int[] pixels;
    int nx, ny;
    Color[] colors;
    bool dark;
    int lastCount;
    double lastW, lastH;

    protected override void OnRender(DrawingContext dc)
    {
        var box = new Rect(RenderSize);
        if (!Annular)
        {
            var g = new RadialGradientBrush { Center = new(.5, .42), GradientOrigin = new(.5, .42), RadiusX = .72, RadiusY = .98 };
            g.GradientStops.Add(new(Palette.Get("Glow").Color, 0));
            g.GradientStops.Add(new(Palette.Get("Paper").Color, .62));
            g.GradientStops.Add(new(Palette.Get("Edge").Color, 1));
            dc.DrawRectangle(g, null, box);
        }
        if (surface != null) dc.DrawImage(surface, box);
    }
    void Setup(double w, double h)
    {
        double resolution = Annular ? 1.5 : Math.Min(1.0, Math.Sqrt(1360000 / (w * h)));
        int width = (int)Math.Ceiling(w * resolution), height = (int)Math.Ceiling(h * resolution);
        if (nx != width || ny != height)
        {
            nx = width; ny = height;
            pixels = new int[nx * ny];
            surface = new WriteableBitmap(nx, ny, 96, 96, PixelFormats.Pbgra32, null);
            InvalidateVisual();
        }
        if (colors == null || dark != Palette.Dark)
        {
            dark = Palette.Dark;
            colors = new[]{Palette.Get("Jade").Color,Palette.Get("Blue").Color,Palette.Get("Clay").Color,
                dark?Color.FromRgb(198,207,224):Color.FromRgb(96,100,115)};
            InvalidateVisual();
        }
        int count = Annular ? 1430 : Math.Clamp((int)(w * h / 282), 850, 8500);
        if (stars == null || stars.Length < count)
        {
            stars = new Particle[Annular ? count : Math.Min(8500, count + 1024)];
            var rand = new Random(Annular ? 340 : 114);
            for (int i = 0; i < stars.Length; i++)
            {
                double a = rand.NextDouble() * Math.Tau;
                double radius = Annular ? 112 + (rand.NextDouble() + rand.NextDouble() - 1) * (i % 4 == 0 ? 27 : 12) : .766 * Math.Sqrt(rand.NextDouble());
                int tint = rand.NextDouble() < (Annular ? .28 : .52) ? 3 : Annular ? (int)(a * 3 / Math.Tau + rand.NextDouble() * .26) % 3 : rand.Next(3);
                stars[i] = new(a, radius, rand.NextDouble(), Math.Pow(rand.NextDouble(), 3), tint);
            }
        }
        lastCount = count; lastW = w; lastH = h;
    }
    // A soft kernel with fractional pixel coverage prevents shimmer at very slow speeds.
    void Spot(double x, double y, double radius, Color c, double alpha, bool flare)
    {
        double r2 = radius * radius; double inv = 1 / r2;
        int pad = flare ? (int)Math.Ceiling(radius * 2.3) : (int)Math.Ceiling(radius);
        for (int j = Math.Max(0, (int)y - pad); j <= Math.Min(ny - 1, (int)y + pad); j++)
        {
            double dy = j - y;
            for (int i = Math.Max(0, (int)x - pad); i <= Math.Min(nx - 1, (int)x + pad); i++)
            {
                double dx = i - x, d = dx * dx + dy * dy;
                if (!flare && d >= r2) continue;
                double weight = Math.Max(0, 1 - d * inv);
                if (flare) weight += .48 * Math.Max(0, 1 - d / (r2 * 5)) * Math.Max(0, 1 - Math.Min(Math.Abs(dx), Math.Abs(dy)));
                int a = (int)(Math.Min(1, weight) * alpha);
                if (a <= 0) continue;
                int idx = j * nx + i, old = pixels[idx];
                if ((old >>> 24) > a) continue;
                pixels[idx] = (a << 24) | ((c.R * a / 255) << 16) | ((c.G * a / 255) << 8) | (c.B * a / 255);
            }
        }
    }
    internal void Paint(double time, Point cursor, Vector velocity, double strength, double pulse)
    {
        double w = Annular ? Width : ActualWidth, h = Annular ? Height : ActualHeight;
        if (w < 1 || h < 1) return;
        if (w != lastW || h != lastH || dark != Palette.Dark) Setup(w, h);
        Array.Clear(pixels);
        double sx = nx / w, sy = ny / h;
        double lens = Annular ? 55 : Math.Min(154, w * .20);
        double px = (cursor.X / w - .5) * 8 * strength, py = (cursor.Y / h - .5) * 6 * strength;
        for (int i = 0; i < lastCount; i++)
        {
            var star = stars[i];
            double z = star.Depth;
            double theta = star.Phase + time * (Annular ? .077 + z * .079 : .010 + z * .020);
            double r = star.Orbit;
            if (Annular) r += 3.7 * Math.Sin(theta * 3 + time * .48) + pulse * (8 + 8 * z);
            var (sin, cos) = Math.SinCos(theta);
            double x = w * .5 + cos * r * (Annular ? 1 : w) + px * (z - .5);
            double y = h * .5 + sin * r * (Annular ? 1 : h) + py * (z - .5);
            if (x < -12 || x > w + 12 || y < -12 || y > h + 12) continue;
            double f = 0;
            if (strength > .001)
            {
                double dx = x - cursor.X, dy = y - cursor.Y, ds = dx * dx + dy * dy;
                if (ds < lens * lens)
                {
                    double dist = Math.Sqrt(ds);
                    if (Annular)
                    {
                        f = Math.Pow(1 - ds / (lens * lens), 3) * strength;
                        double push = 14 / Math.Max(1, dist);
                        x += (dx * push + velocity.X) * f; y += (dy * push + velocity.Y) * f;
                    }
                    else
                    {
                        f = Math.Pow(1 - dist / lens, 2.2) * strength;
                        var (sn, cs) = Math.SinCos(1.32 * f);
                        x = cursor.X + (dx * cs - dy * sn) * (1 + .24 * f);
                        y = cursor.Y + (dx * sn + dy * cs) * (1 + .24 * f);
                    }
                }
            }
            double twinkle = .89 + .11 * Math.Sin(time * (1.3 + 1.8 * z) + star.Phase * 6);
            double opacity = (Annular ? .34 + .45 * z : .23 + .38 * z) * (dark ? 1 : .8);
            double radius = (Annular ? .79 : .91) + .86 * star.Power;
            Spot(x * sx, y * sy, Math.Max(1.05, sx * radius * twinkle * (1 + .35 * f)), colors[star.Tint],
                Math.Min(245, 255 * (opacity * twinkle + .32 * f + .12 * pulse)), star.Power > .952 && z > .54);
        }
        // A late compositor should never hold up the next input event.
        if (!surface.TryLock(new Duration(TimeSpan.Zero))) return;
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, surface.BackBuffer, pixels.Length);
            surface.AddDirtyRect(new Int32Rect(0, 0, nx, ny));
        }
        finally { surface.Unlock(); }
    }
}

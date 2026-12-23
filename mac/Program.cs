using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace BranchMac;

internal class App : Application
{
    internal static string Smoke;
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.SequenceEqual(new[] { "--self-test" })) return Checks.Run();
        if (args.Length == 2 && args[0] == "--smoke") Smoke = args[1];
        int exit=AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        return Environment.ExitCode==0 ? exit : Environment.ExitCode;
    }
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new Explorer();
        base.OnFrameworkInitializationCompleted();
    }
}

public class Sky : Control
{
    readonly Point[] stars = new Point[460];
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    internal Point CursorPoint = new(-500,-500);
    double tick;
    public Sky()
    {
        var rng = new Random(41);
        for (int i=0;i<stars.Length;i++) stars[i]=new Point(rng.NextDouble(),rng.NextDouble());
        timer.Tick += (_,_) => { tick += .02; InvalidateVisual(); };
        AttachedToVisualTree += (_,_) => timer.Start();
        DetachedFromVisualTree += (_,_) => timer.Stop();
    }
    static readonly IBrush[] paints = new[]{"#43B5C9FC","#60FFFFFF","#5071DAB6","#46EDAE94"}.Select(Brush.Parse).ToArray();
    public override void Render(DrawingContext dc)
    {
        for (int i=0;i<stars.Length;i++)
        {
            var p=stars[i];
            var at=new Point(p.X*Bounds.Width + 6*Math.Sin(i+tick*.6),p.Y*Bounds.Height+4*Math.Cos(i+tick));
            var delta=at-CursorPoint;
            double lift=Math.Max(0,1-Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y)/110);
            double size=.45+(i%5)*.11+.14*Math.Sin(i+tick)+lift*.8;
            dc.DrawEllipse(paints[i%4],null,at+delta*lift*.38,size,size);
        }
    }
}

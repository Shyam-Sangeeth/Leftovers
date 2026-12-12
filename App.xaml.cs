using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Leftovers.Scanning;

namespace Leftovers;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // WPF's GPU path draws a blank white window on the development PC (as in AudioDesk).
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);

        // Headless: Leftovers.exe --scan <report.txt> writes what a scan finds, grouped, and exits. Read-only.
        if (e.Args.Length == 2 && e.Args[0] == "--scan")
        {
            WriteReport(e.Args[1]);
            Shutdown();
            return;
        }

        // Headless: Leftovers.exe --selftest <report.txt> makes a folder of its own in Temp, moves it to the Recycle Bin
        // and reports whether it went. Touches nothing else.
        if (e.Args.Length == 2 && e.Args[0] == "--selftest")
        {
            string dir = Path.Combine(Path.GetTempPath(), $"Leftovers-selftest-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path.Combine(dir, "inner"));
            File.WriteAllText(Path.Combine(dir, "inner", "file.txt"), "Leftovers self-test");
            File.WriteAllText(Path.Combine(dir, "loose.txt"), "Leftovers self-test");
            // Several at once, as for a Temp row's parts, then the folder itself.
            int parts = Native.Recycle(new[] { Path.Combine(dir, "inner"), Path.Combine(dir, "loose.txt") }, IntPtr.Zero);
            bool partsGone = !Directory.Exists(Path.Combine(dir, "inner")) && !File.Exists(Path.Combine(dir, "loose.txt"));
            int code = Native.Recycle(dir, IntPtr.Zero);
            File.WriteAllText(e.Args[1], $"parts code {parts}, parts gone: {partsGone}; recycle code {code}, folder gone: {!Directory.Exists(dir)}\n");
            Shutdown();
            return;
        }

        // Headless: Leftovers.exe --snapshot <picture.png> [ticked] draws the window off-screen, without activating it,
        // after a scan, and saves it (for checking the layout and the README). "ticked" ticks the suggestions first;
        // "demo" replaces the list with made-up apps' folders in every group (the README's picture; nothing on disk);
        // "folded" folds the first group and regroups the list (the fold must survive it).
        if (e.Args.Length >= 2 && e.Args[0] == "--snapshot")
        {
            _ = Snapshot(e.Args[1], e.Args.Skip(2).Contains("ticked"), e.Args.Skip(2).Contains("demo"), e.Args.Skip(2).Contains("folded"));
            return;
        }

        // Leftovers.exe --demo: the real window with sample rows on every scan, for showing the app; nothing can be moved
        // or ignored.
        var window = new MainWindow(demo: e.Args.Contains("--demo"));
        MainWindow = window;
        window.Show();
    }

    // Always ends the process: on an error it writes <file>.error.txt and exits with code 1 (fire-and-forget, so an
    // exception would otherwise leave the hidden window running).
    private async Task Snapshot(string file, bool ticked, bool demo, bool folded)
    {
        try
        {
            var window = new MainWindow { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            MainWindow = window;
            window.Show();
            await window.Scanned;
            if (demo) window.ShowDemoLeftovers();
            if (ticked) window.TickSuggested();
            if (folded) await window.FoldFirstGroup();
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var content = (FrameworkElement)window.Content;
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(window.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            }
            bitmap.Render(visual);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using (var stream = File.Create(file)) png.Save(stream);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(file + ".error.txt", ex.ToString()); } catch (Exception) { }
            Shutdown(1);
            return;
        }
        Shutdown();
    }

    // Reads the history (to name former owners) but doesn't write it: --scan changes nothing.
    private static void WriteReport(string file)
    {
        var started = DateTime.Now;
        var found = Scanner.Scan(Settings.Load().IgnoredSet(), History.Load());
        File.WriteAllText(file, Report.Text(found, $"Leftovers scan, {started:yyyy-MM-dd HH:mm}, {(DateTime.Now - started).TotalSeconds:0.0} s, {found.Count} rows"));
    }
}

// The list as text, by group: for --scan and Export list.
public static class Report
{
    public static string Text(IEnumerable<Found> found, string heading)
    {
        var sb = new StringBuilder();
        sb.AppendLine(heading);
        foreach (var group in found.GroupBy(f => f.Category).OrderBy(g => g.Key))
        {
            sb.AppendLine();
            int n = group.Count();
            string rows = group.Key == Category.BrokenEntry ? (n == 1 ? "1 entry" : $"{n} entries") : $"{(n == 1 ? "1 row" : $"{n} rows")}, {Format.Size(group.Sum(f => f.Bytes))}";
            sb.AppendLine($"== {GroupKey.TitleOf(group.Key)}: {rows}");
            foreach (var f in group.OrderByDescending(f => f.Bytes))
                sb.AppendLine(f.Category == Category.BrokenEntry
                    ? $"{f.Name} | {f.Path} | {f.Reason}"
                    : $"{f.Location}\\{f.Name} | {Format.Size(f.Bytes)} | {(f.LastChanged == DateTime.MinValue ? "" : f.LastChanged.ToString("yyyy-MM-dd"))} | {f.Reason}");
        }
        return sb.ToString();
    }
}

public static class Format
{
    // One format everywhere: under 1,000 of each unit before moving to the next ("1000 KB" became "1.0 MB"), one
    // decimal below 10, whole numbers above.
    public static string Size(long bytes)
    {
        if (bytes == 0) return "Empty";
        if (bytes < 1024) return "< 1 KB";
        double value = bytes / 1024.0;
        string unit = "KB";
        foreach (var next in new[] { "MB", "GB", "TB" })
        {
            if (value < 1000) break;
            value /= 1024;
            unit = next;
        }
        return value < 10 && unit != "KB" ? $"{value:0.0} {unit}" : $"{value:0} {unit}";
    }
}

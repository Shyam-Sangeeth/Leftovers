using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Leftovers.Scanning;

namespace Leftovers;

public partial class MainWindow : Window
{
    public ObservableCollection<FolderItem> Items { get; } = new();
    private Settings settings = Settings.Load();
    private readonly TaskCompletionSource scanned = new();
    // Done when the first scan has filled the list (for --snapshot).
    public Task Scanned => scanned.Task;
    private double scanSeconds;
    // The groups folded away, kept while the window is open: the headings are made again when the list regroups (a scan,
    // "Show folders in use", Ignore), and a heading takes its state from here when it loads.
    private readonly HashSet<Category> folded = new();
    private static readonly bool Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    // Leftovers.exe --demo: every scan shows sample rows (ShowDemoLeftovers): made-up apps' folders that don't exist.
    // Moving to the Recycle Bin and Ignore are off.
    private readonly bool demo;

    public MainWindow(bool demo = false)
    {
        this.demo = demo;
        InitializeComponent();
        if (Elevated) Title += " (administrator)";
        if (demo) Title += " (sample data)";
        ApplyGroupColours();
        // Windows' light/dark switch: the theme's own brushes follow by themselves, the group colours here.
        Microsoft.Win32.UserPreferenceChangedEventHandler onTheme = (_, _) => Dispatcher.BeginInvoke(ApplyGroupColours, System.Windows.Threading.DispatcherPriority.Background);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += onTheme;
        Closed += (_, _) => Microsoft.Win32.SystemEvents.UserPreferenceChanged -= onTheme;
        Loaded += (_, _) => OnScan(this, new RoutedEventArgs());
    }

    private void OnFilter(object sender, FilterEventArgs e)
    {
        e.Accepted = e.Item is FolderItem f && (f.Category != Category.InUse || ShowInUse.IsChecked == true);
    }

    private void OnShowInUseChanged(object sender, RoutedEventArgs e) => ((CollectionViewSource)Resources["Rows"]).View?.Refresh();

    private async void OnScan(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = SuggestButton.IsEnabled = UntickButton.IsEnabled = ExportButton.IsEnabled = false;
        Items.Clear();
        UpdateSelection();
        SummaryFigure.Text = "Scanning";
        SummaryText.Text = "";
        SummaryBar.Children.Clear();
        SummaryBar.ColumnDefinitions.Clear();
        Legend.Children.Clear();
        var progress = new Progress<string>(text => ScanStatus.Text = text);
        var started = DateTime.Now;
        List<Found> found;
        try
        {
            if (settings.LoadError is not null) settings = Settings.Load(); // fixed by hand since?
            var ignored = settings.IgnoredSet();
            var history = History.Load();
            found = await Task.Run(() => Scanner.Scan(ignored, history, progress));
            // What each folder in use belongs to, for naming it once its app is gone (the scan's own results: the
            // demo rows are changed after this).
            history.Record(found);
            history.Save();
        }
        catch (Exception ex)
        {
            ScanStatus.Text = $"The scan failed: {ex.Message}";
            ScanButton.IsEnabled = true;
            scanned.TrySetResult();
            return;
        }
        // The list sorts and groups them itself (the Rows view).
        foreach (var f in found) Items.Add(new FolderItem(f));
        scanSeconds = (DateTime.Now - started).TotalSeconds;
        if (demo) ShowDemoLeftovers();
        else UpdateSummary();
        ScanButton.IsEnabled = SuggestButton.IsEnabled = UntickButton.IsEnabled = ExportButton.IsEnabled = true;
        scanned.TrySetResult();
    }

    public static string Folders(int n) => n == 1 ? "1 folder" : $"{n:N0} folders";

    // The groups the summary shows, in the list's order. Each has its colour (GroupBrush0 to 3, by Category).
    private static readonly Category[] Shown = { Category.Leftover, Category.RecentlyUsed, Category.GameSaves, Category.Cache };

    private Brush DotBrush(Category c) => (Brush)FindResource($"GroupBrush{(int)c}");

    // The group colours for the theme Windows uses now: light-mode steps on a light window, dark-mode steps on a
    // dark one (the dataviz skill's reference palette: aqua, amber, blue, pink; adjacent pairs checked for
    // colour-blind and normal vision against each theme's card). Again whenever Windows' colours change.
    private static readonly string[] LightColours = { "#00B894", "#F2A600", "#257DE0", "#EE7FAC" };
    private static readonly string[] DarkColours = { "#00A888", "#D28E05", "#338CED", "#E24D8B" };

    private void ApplyGroupColours()
    {
        var back = (TryFindResource("ApplicationBackgroundBrush") as SolidColorBrush)?.Color ?? Colors.Black;
        bool dark = (0.2126 * back.R + 0.7152 * back.G + 0.0722 * back.B) / 255 < 0.5;
        var colours = dark ? DarkColours : LightColours;
        for (int i = 0; i < colours.Length; i++)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colours[i]));
            brush.Freeze();
            Resources[$"GroupBrush{i}"] = brush;
        }
        if (Items.Count > 0) UpdateSummary();
    }

    // The summary card: what the leftovers come to, and one bar with the space of each group worth a look.
    private void UpdateSummary()
    {
        var leftovers = Items.Where(i => i.Category == Category.Leftover).ToList();
        if (leftovers.Count > 0)
        {
            SummaryFigure.Text = Format.Size(leftovers.Sum(i => i.Bytes));
            SummaryText.Text = $"in {Folders(leftovers.Count)} left by uninstalled apps";
        }
        else
        {
            SummaryFigure.Text = "Nothing left behind";
            SummaryText.Text = "No folder of an uninstalled app was found";
        }
        ScanStatus.Text = $"Scanned {Folders(demoScanned ?? Items.Count)} in {Math.Max(1, scanSeconds):0} s";
        if (settings.LoadError is not null)
            ScanStatus.Text += " · Couldn't read settings.json, so folders you ignored may show as suggestions";

        SummaryBar.Children.Clear();
        SummaryBar.ColumnDefinitions.Clear();
        Legend.Children.Clear();
        var groups = Shown.Select(c => (Category: c, Rows: Items.Where(i => i.Category == c).ToList()))
            .Where(g => g.Rows.Count > 0).ToList();
        long total = groups.Sum(g => g.Rows.Sum(i => i.Bytes));
        foreach (var (category, rows) in groups)
        {
            long bytes = rows.Sum(i => i.Bytes);
            if (total > 0)
            {
                // Every group gets at least a sliver, so a small one still shows.
                SummaryBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(bytes, total / 100.0), GridUnitType.Star) });
                var segment = new Border
                {
                    Background = DotBrush(category), CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(SummaryBar.ColumnDefinitions.Count > 1 ? 2 : 0, 0, 0, 0),
                    ToolTip = $"{GroupKey.TitleOf(category)}: {Format.Size(bytes)}",
                };
                Grid.SetColumn(segment, SummaryBar.ColumnDefinitions.Count - 1);
                SummaryBar.Children.Add(segment);
            }
            var entry = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 24, 4) };
            entry.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = DotBrush(category), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            var label = new TextBlock { Text = GroupKey.TitleOf(category), VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            entry.Children.Add(label);
            entry.Children.Add(new TextBlock { Text = Format.Size(bytes), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            Legend.Children.Add(entry);
        }
        SummaryBar.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
        Legend.Visibility = groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // For --demo and --snapshot demo (the README's picture): the list replaced by made-up apps' folders in every group,
    // so the window shows what it does without the PC's own folders. None of these paths exist, and the window can't
    // move or ignore anything in this mode. The in-use rows are only counted ("Scanned 241 folders").
    public void ShowDemoLeftovers()
    {
        var now = DateTime.Now;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string localLow = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(local)!, "LocalLow");
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        const long MB = 1024 * 1024;
        string Day(int daysAgo) => now.AddDays(-daysAgo).ToString("d MMM yyyy");
        Found Row(string root, string label, string name, bool admin, long bytes, int daysAgo, Category c, string reason) =>
            new(System.IO.Path.Combine(root, name), name, label, admin, bytes, now.AddDays(-daysAgo), c, reason);
        var rows = new List<Found>
        {
            Row(local, @"AppData\Local", "Lumenpad", false, 1843 * MB, 69, Category.Leftover, $"Lumenpad used it until {Day(68)} and is gone now; nothing else uses it"),
            Row(programs, "Program Files", "Brightnote", true, 412 * MB, 129, Category.Leftover, "Nothing installed, running, starting with Windows or on PATH uses it"),
            Row(roaming, @"AppData\Roaming", "Quillmate", false, 96 * MB, 173, Category.Leftover, $"Quillmate used it until {Day(163)} and is gone now; nothing else uses it"),
            Row(local, @"AppData\Local", "TinyClip", false, 4 * MB, 2, Category.RecentlyUsed, "Nothing installed uses it, but it changed 2 days ago"),
            Row(localLow, @"AppData\LocalLow", "Cobalt Racer", false, 38 * MB, 241, Category.GameSaves, "Nothing installed uses it, but it has save files (profile.sav)"),
            Row(local, @"AppData\Local", @"NVIDIA\DXCache", false, 2355 * MB, 0, Category.Cache, "NVIDIA's DirectX shader cache: games compile shaders again on their next start"),
            Row(local, @"AppData\Local", Scanner.TempName(214), false, 640 * MB, 8, Category.Cache,
                $"Temporary files that Windows and apps made and left; nothing changed them for {Scanner.TempAge.Days} days. Newer ones stay, and so does the Temp folder"),
            new(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Cobalt Racer Launcher", "Cobalt Racer Launcher", "Programs and Features", true, 0, DateTime.MinValue, Category.BrokenEntry,
                @"Its uninstaller isn't where this entry says (D:\Games\Cobalt Racer\unins000.exe). The program may have been moved or deleted; Uninstall in Windows' Installed apps won't work for it"),
        };
        Items.Clear();
        foreach (var f in rows) Items.Add(new FolderItem(f));
        demoScanned = 241;
        UpdateSummary();
    }

    // The number of folders a sample scan says it looked at (ShowDemoLeftovers); null for a real scan.
    private int? demoScanned;

    private static Category? GroupOf(object sender) =>
        (sender as FrameworkElement)?.DataContext is CollectionViewGroup { Name: GroupKey key } ? key.Category : null;

    private void OnGroupHeadingLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Primitives.ToggleButton t && GroupOf(sender) is Category c)
            t.IsChecked = !folded.Contains(c);
    }

    // From any toggle, by mouse, keyboard or automation (Loaded setting the state again changes nothing).
    private void OnGroupHeadingToggled(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton t || GroupOf(sender) is not Category c) return;
        if (t.IsChecked == true) folded.Remove(c);
        else folded.Add(c);
    }

    // For --snapshot folded: folds the first group, then regroups the list, which makes the headings again.
    public async Task FoldFirstGroup()
    {
        // The headings exist only once the list has drawn its groups (the demo has just regrouped it).
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var heading = (Style)FindResource("GroupHeading");
        var first = Descendants(List).OfType<System.Windows.Controls.Primitives.ToggleButton>().FirstOrDefault(t => t.Style == heading);
        if (first is not null) first.IsChecked = false;
        ((CollectionViewSource)Resources["Rows"]).View?.Refresh();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private void OnTickSuggested(object sender, RoutedEventArgs e) => TickSuggested();

    public void TickSuggested()
    {
        foreach (var item in Items) if (item.Category == Category.Leftover) item.IsChecked = true;
        UpdateSelection();
    }

    private void OnUntickAll(object sender, RoutedEventArgs e)
    {
        foreach (var item in Items) item.IsChecked = false;
        UpdateSelection();
    }

    private void OnTickChanged(object sender, RoutedEventArgs e) => UpdateSelection();

    private void UpdateSelection()
    {
        var ticked = Items.Where(i => i.IsChecked).ToList();
        Selection.Text = ticked.Count == 0 ? "Nothing ticked"
            : $"{Folders(ticked.Count)} ticked · {Format.Size(ticked.Sum(i => i.Bytes))}";
        if (demo) Selection.Text += " · sample data: nothing can be moved";
        RecycleButton.IsEnabled = !demo && ticked.Count > 0;
        AdminButton.Visibility = !demo && !Elevated &&ticked.Any(i => i.Found.NeedsAdmin) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var item = List.SelectedItem as FolderItem;
        OpenButton.IsEnabled = item is { IsFolder: true };
        IgnoreButton.IsEnabled = !demo && item is not null && item.Category != Category.InUse;
        IgnoreLabel.Text = item?.Category == Category.Ignored ? "Stop ignoring" : "Ignore";
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is FolderItem item && Directory.Exists(item.Path))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{item.Path}\"") { UseShellExecute = true });
    }

    // Ignore, or stop ignoring, the selected folder. Takes effect at once and on every later scan.
    private void OnIgnore(object sender, RoutedEventArgs e)
    {
        if (demo || List.SelectedItem is not FolderItem item) return;
        bool ignore = item.Category != Category.Ignored;
        var before = settings.Ignored.ToList();
        settings.Ignored.RemoveAll(p => p.Equals(item.Path, StringComparison.OrdinalIgnoreCase));
        if (ignore) settings.Ignored.Add(item.Path);
        try
        {
            settings.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            settings.Ignored = before;
            MessageBox.Show(this, $"Couldn't save the settings, so nothing changed: {ex.Message}", "Leftovers", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!ignore)
        {
            // What it is now (in use, a leftover, an uninstall entry) is only known after classifying it again, and
            // until then it mustn't be tickable: scan.
            OnScan(this, new RoutedEventArgs());
            return;
        }
        int index = Items.IndexOf(item);
        Items[index] = new FolderItem(item.Found with { Category = Category.Ignored, Reason = "You chose to ignore it" });
        UpdateSelection();
        UpdateSummary();
    }

    private void OnRecycle(object sender, RoutedEventArgs e)
    {
        var ticked = Items.Where(i => i.IsChecked).ToList();
        if (demo || ticked.Count == 0) return;
        string list = string.Join("\n", ticked.Take(12).Select(i => $"•  {i.Location}\\{i.Name}  ({i.SizeText})"));
        if (ticked.Count > 12) list += $"\n…and {ticked.Count - 12} more";
        var answer = MessageBox.Show(this,
            $"Move these to the Recycle Bin ({Format.Size(ticked.Sum(i => i.Bytes))})?\n\n{list}\n\nYou can restore them from the Recycle Bin. A folder too big for the Recycle Bin makes Windows ask before deleting it for good.",
            "Leftovers", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK) return;

        IntPtr owner = new WindowInteropHelper(this).Handle;
        var failed = new List<string>();
        int moved = 0;
        long freed = 0;
        Cursor = System.Windows.Input.Cursors.Wait;
        try
        {
            for (int k = 0; k < ticked.Count; k++)
            {
                var item = ticked[k];
                bool cancelled;
                if (item.Found.Parts is { } parts)
                {
                    // A Temp row: only its old files and folders go, never the Temp folder itself.
                    if (RecycleParts(item, parts, owner, ref freed, out cancelled) is string stayed) failed.Add(stayed);
                    else moved++;
                    if (cancelled) { NotMoved(k + 1); break; }
                    continue;
                }
                if (!Directory.Exists(item.Path))
                {
                    Items.Remove(item); // already gone: moved with a folder it was in, or by hand
                    continue;
                }
                int result = Native.Recycle(item.Path, owner);
                if (result == -1)
                {
                    // Cancelled (Windows' "delete for good?" for a folder too big for the bin): stop here.
                    if (Directory.Exists(item.Path)) failed.Add($"{item.Location}\\{item.Name}: you cancelled");
                    else { moved++; freed += item.Bytes; Items.Remove(item); }
                    NotMoved(k + 1);
                    break;
                }
                if (result == 0 && !Directory.Exists(item.Path))
                {
                    moved++;
                    freed += item.Bytes;
                    Items.Remove(item);
                }
                else
                {
                    failed.Add($"{item.Location}\\{item.Name}: {Why(result, item)}");
                }
            }
        }
        finally
        {
            Cursor = null;
            UpdateSelection();
            UpdateSummary();
        }
        string text = $"Moved {Format.Size(freed)} to the Recycle Bin.";
        if (failed.Count > 0) text += $"\n\nThese stayed:\n{string.Join("\n", failed)}";
        MessageBox.Show(this, text, "Leftovers", MessageBoxButton.OK, failed.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

        // After a cancel: the rows not tried, for the summary.
        void NotMoved(int from)
        {
            foreach (var rest in ticked.Skip(from)) failed.Add($"{rest.Location}\\{rest.Name}: not moved, you cancelled");
        }
    }

    // Moves a Temp row's old files and folders, all at once and then one by one if Windows stopped on one in use.
    // Null when all went; otherwise what stayed, and the row keeps only those.
    // Cancelled: the user cancelled Windows' question, so nothing after it is moved.
    private string? RecycleParts(FolderItem item, IReadOnlyList<Part> parts, IntPtr owner, ref long freed, out bool cancelled)
    {
        static bool Exists(Part p) => File.Exists(p.Path) || Directory.Exists(p.Path);
        cancelled = false;
        // Checked again: a part that an app or a setup started using since the scan isn't old any more, and stays.
        var present = parts.Where(p => Scanner.IsOldTempPart(p.Path)).ToList();
        int code = 0;
        if (present.Count > 0)
        {
            code = Native.Recycle(present.Select(p => p.Path), owner);
            if (code == -1) cancelled = true;
            else if (code != 0)
            {
                code = 0;
                foreach (var p in present.Where(Exists))
                {
                    int one = Native.Recycle(p.Path, owner);
                    if (one == -1) { cancelled = true; break; }
                    if (one != 0) code = one;
                }
            }
        }
        var left = present.Where(Exists).ToList();
        freed += present.Except(left).Sum(p => p.Bytes);
        int index = Items.IndexOf(item);
        if (left.Count == 0)
        {
            Items.RemoveAt(index);
            return null;
        }
        Items[index] = new FolderItem(item.Found with { Name = Scanner.TempName(left.Count), Bytes = left.Sum(p => p.Bytes), Parts = left });
        string what = left.Count == 1 ? "1 file or folder" : $"{left.Count} files and folders";
        return $"{item.Location}\\Temp: {what} stayed, {(cancelled ? "you cancelled" : Why(code, item))}";
    }

    // The row menu: what can be done with the row under the mouse (right-clicking selects it).
    private void OnRowMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (List.SelectedItem is not FolderItem item)
        {
            e.Handled = true;
            return;
        }
        MenuOpen.IsEnabled = MenuProperties.IsEnabled = item.IsFolder;
        MenuSearch.IsEnabled = item.Found.Parts is null;
        MenuIgnore.IsEnabled = IgnoreButton.IsEnabled;
        MenuIgnore.Header = item.Category == Category.Ignored ? "Stop ignoring" : "Ignore";
    }

    // Searches the web for the folder's name (or the program's, for an uninstall entry), to find out whose it is.
    private void OnSearchWeb(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not FolderItem item) return;
        string query = item.IsFolder ? $"\"{item.Name}\" folder in {item.Location}" : $"\"{item.Name}\" uninstall";
        Process.Start(new ProcessStartInfo($"https://www.google.com/search?q={Uri.EscapeDataString(query)}") { UseShellExecute = true });
    }

    private void OnProperties(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is FolderItem { IsFolder: true } item && Directory.Exists(item.Path))
            Native.ShowProperties(item.Path, new WindowInteropHelper(this).Handle);
    }

    private void OnCopyPath(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is FolderItem item) Clipboard.SetText(item.Path);
    }

    // Saves the whole list, every group, as text: a record to keep before a clean-up.
    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Leftovers {DateTime.Now:yyyy-MM-dd}.txt",
            Filter = "Text file|*.txt",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(this) != true) return;
        string heading = $"Leftovers, {DateTime.Now:yyyy-MM-dd HH:mm}, {Items.Count} rows" + (demo ? " (sample data: some groups are made up)" : "");
        try
        {
            File.WriteAllText(dialog.FileName, Report.Text(Items.Select(i => i.Found), heading));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Couldn't save the list: {ex.Message}", "Leftovers", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string Why(int code, FolderItem item) => code switch
    {
        5 or 0x78 when !Elevated && item.Found.NeedsAdmin => "needs administrator rights (Restart as administrator)",
        5 or 0x78 => "access denied",
        0x20 or 0x21 => "a program is using a file in it",
        _ => $"Windows couldn't move it (code {code}); a program may be using it",
    };

    // Starts Leftovers again with administrator rights (Windows asks), for folders in Program Files and ProgramData.
    private void OnRestartAsAdmin(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The user said no to the prompt.
        }
    }
}

// A group heading's figures: "6 folders · 1.2 GB".
public sealed class GroupSummary : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var rows = (values[0] as System.Collections.IEnumerable)?.OfType<FolderItem>().ToList() ?? new List<FolderItem>();
        if (rows.Count > 0 && rows.All(r => r.Category == Category.BrokenEntry)) return rows.Count == 1 ? "1 entry" : $"{rows.Count} entries";
        return $"{MainWindow.Folders(rows.Count)} · {Format.Size(rows.Sum(r => r.Bytes))}";
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

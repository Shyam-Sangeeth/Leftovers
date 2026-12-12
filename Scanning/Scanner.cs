using System.IO;
using System.Text.RegularExpressions;

namespace Leftovers.Scanning;

public enum Category
{
    Leftover,       // nothing on the PC uses it, and it hasn't changed lately
    RecentlyUsed,   // nothing found that uses it, but it changed lately: maybe a portable tool
    GameSaves,      // nothing uses it, but it may hold game saves
    Cache,          // a cache that fills again when needed, or old temporary files
    BrokenEntry,    // not a folder: an entry in Programs and Features whose uninstaller is gone (never ticked)
    Ignored,        // the user chose to keep it out of the way
    InUse,          // an installed app, service, running program or shortcut uses it
}

// One row. `Owner`: the app that uses it, for History; `Proof`: the running program that showed it (see UsedPath).
// `Parts`: for a Temp folder, the old files and folders in it, which are what gets moved (never the folder itself).
public sealed record Found(
    string Path,
    string Name,
    string Location,
    bool NeedsAdmin,
    long Bytes,
    DateTime LastChanged,
    Category Category,
    string Reason,
    string? Owner = null,
    string? Proof = null,
    IReadOnlyList<Part>? Parts = null);

// A file or folder inside a Temp folder, with its size.
public sealed record Part(string Path, long Bytes);

// Finds the folders apps leave behind: every top-level folder in AppData (Roaming, Local, LocalLow), ProgramData and
// Program Files, plus the known caches, measured and sorted into categories. Only reads.
public static class Scanner
{
    private sealed record Root(string Path, string Label, bool NeedsAdmin);

    private static IEnumerable<Root> Roots()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return new Root(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"AppData\Roaming", false);
        yield return new Root(local, @"AppData\Local", false);
        yield return new Root(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(local)!, "LocalLow"), @"AppData\LocalLow", false);
        yield return new Root(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ProgramData", true);
        yield return new Root(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Program Files", true);
        yield return new Root(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Program Files (x86)", true);
    }

    // Temporary files untouched this long are listed for clearing; newer ones may belong to a setup or an app at work.
    public static readonly TimeSpan TempAge = TimeSpan.FromDays(7);

    public static List<Found> Scan(ISet<string> ignored, History? history = null, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        history ??= new History();
        progress?.Report("Looking at what's installed and running…");
        var signals = Signals.Collect();
        var matcher = new NameMatcher(signals.Names);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var temps = new List<(string Path, string Location, bool NeedsAdmin)>
        {
            (System.IO.Path.Combine(local, "Temp"), @"AppData\Local", false),
            (System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), "Windows", true),
        };

        // Every candidate folder, with its location.
        var candidates = new List<(string Path, Root Root, string? CacheWhat)>();
        var cachePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var roots = Roots().Where(r => r.Path.Length > 0 && Directory.Exists(r.Path)).ToList();
        foreach (var (rootName, relative, what) in Rules.Caches)
        {
            var root = roots.FirstOrDefault(r => r.Label.EndsWith(rootName, StringComparison.OrdinalIgnoreCase));
            if (root is null) continue;
            string path = System.IO.Path.Combine(root.Path, relative);
            if (Directory.Exists(path))
            {
                cachePaths[path] = what;
                candidates.Add((path, root, what));
            }
        }
        foreach (var root in roots.DistinctBy(r => r.Path, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var dir in new DirectoryInfo(root.Path).EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
            {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) continue; // links to other places
                if (cachePaths.ContainsKey(dir.FullName)) continue;                // listed as a cache already
                if (temps.Any(t => t.Path.Equals(dir.FullName, StringComparison.OrdinalIgnoreCase))) continue; // its own row
                candidates.Add((dir.FullName, root, null));
            }
        }

        // A cache inside a candidate (NVIDIA\DXCache in NVIDIA) has its own row: don't count it in the parent's too.
        var nestedCaches = new HashSet<string>(cachePaths.Keys, StringComparer.OrdinalIgnoreCase);
        var results = new Found[candidates.Count];
        int done = 0;
        Parallel.For(0, candidates.Count, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancel }, i =>
        {
            var (path, root, cacheWhat) = candidates[i];
            var m = Measure(path, cancel, nestedCaches);
            string name = System.IO.Path.GetFileName(path);
            string shownName = cacheWhat is null ? name : System.IO.Path.GetRelativePath(root.Path, path);
            var (category, reason, owner, proof) = Classify(path, name, root, m, cacheWhat, signals, matcher, ignored, history);
            results[i] = new Found(path, shownName, root.Label, root.NeedsAdmin, m.Bytes, m.LastChanged, category, reason, owner, proof);
            int n = Interlocked.Increment(ref done);
            if (n % 10 == 0) progress?.Report($"Measuring folders: {n} of {candidates.Count}");
        });
        var list = results.ToList();

        progress?.Report("Looking at temporary files…");
        foreach (var (path, location, needsAdmin) in temps)
        {
            if (OldTempFiles(path, cancel) is Found temp)
                list.Add(ignored.Contains(path) ? temp with { Location = location, NeedsAdmin = needsAdmin, Category = Category.Ignored, Reason = "You chose to ignore it" }
                                                : temp with { Location = location, NeedsAdmin = needsAdmin });
        }
        foreach (var b in signals.Broken)
            list.Add(new Found(b.Key, b.Name, "Programs and Features", b.NeedsAdmin, 0, DateTime.MinValue,
                ignored.Contains(b.Key) ? Category.Ignored : Category.BrokenEntry, ignored.Contains(b.Key) ? "You chose to ignore it" : b.Reason));
        return list;
    }

    // "Temp: 312 files and folders older than 7 days".
    public static string TempName(int parts) => $"Temp: {(parts == 1 ? "1 file or folder" : $"{parts:N0} files and folders")} older than {TempAge.Days} days";

    // The files and folders directly in a Temp folder that nothing has changed for TempAge, as one row; null when
    // there are none (or the folder can't be read without administrator rights).
    private static Found? OldTempFiles(string path, CancellationToken cancel)
    {
        if (!Directory.Exists(path)) return null;
        var parts = new List<Part>();
        DateTime newest = DateTime.MinValue;
        var cutoff = DateTime.Now - TempAge;
        try
        {
            foreach (var e in new DirectoryInfo(path).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                cancel.ThrowIfCancellationRequested();
                if (TempPartAge(e, cancel) is not { } age || age.Changed > cutoff) continue;
                parts.Add(new Part(e.FullName, age.Bytes));
                if (age.Changed > newest) newest = age.Changed;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        if (parts.Count == 0) return null;
        return new Found(path, TempName(parts.Count), "", false, parts.Sum(p => p.Bytes), newest, Category.Cache,
            $"Temporary files that Windows and apps made and left; nothing changed them for {TempAge.Days} days. Newer ones stay, and so does the Temp folder",
            Parts: parts);
    }

    // Unreadable: some of it couldn't be read (no access), so its size, last change and saves may be missing.
    // A Temp entry's size and last change (a file's newer of write and creation time, a folder's newest file); null for a
    // folder it can't read all of, which therefore isn't offered for moving.
    private static (long Bytes, DateTime Changed)? TempPartAge(FileSystemInfo e, CancellationToken cancel)
    {
        if (e is FileInfo f) return (f.Length, f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime);
        var m = Measure(e.FullName, cancel);
        return m.Unreadable ? null : (m.Bytes, m.LastChanged);
    }

    // Checked again just before moving a Temp row: still there and still untouched for TempAge. A part that an app or a
    // setup started using since the scan stays.
    public static bool IsOldTempPart(string path)
    {
        FileSystemInfo? e = File.Exists(path) ? new FileInfo(path) : Directory.Exists(path) ? new DirectoryInfo(path) : null;
        return e is not null && TempPartAge(e, CancellationToken.None) is { } age && age.Changed <= DateTime.Now - TempAge;
    }

    private sealed record Measured(long Bytes, DateTime LastChanged, string? SaveHint, bool Unreadable);

    // A Steam account's 64-bit id: games keep each account's saves in a folder named after it.
    private static readonly Regex SteamId = new(@"^7656119\d{10}$");

    private static readonly bool Elevated = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    // Size, the latest change of any file in it, and whether it looks like it holds game saves. Walks one folder at a
    // time so that a folder it may not read is noticed (Unreadable) instead of silently counting as empty. Folders in
    // `skip` (caches inside it that have rows of their own) aren't counted.
    private static Measured Measure(string path, CancellationToken cancel, ISet<string>? skip = null)
    {
        long bytes = 0;
        DateTime latest = DateTime.MinValue;
        string? saves = null;
        bool unreadable = false;
        var opts = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint };
        var pending = new Stack<DirectoryInfo>();
        var top = new DirectoryInfo(path);
        try
        {
            latest = top.LastWriteTime;
            pending.Push(top);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { unreadable = true; }
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            try
            {
                foreach (var e in dir.EnumerateFileSystemInfos("*", opts))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (e is FileInfo f)
                    {
                        bytes += f.Length;
                        if (f.LastWriteTime > latest) latest = f.LastWriteTime;
                        if (saves is null && Rules.SaveExtensions.Contains(f.Extension)) saves = $"has save files ({f.Name})";
                        continue;
                    }
                    if (skip is not null && skip.Contains(e.FullName)) continue;
                    if (saves is null && Rules.SaveFolderNames.Contains(e.Name)) saves = $"has a \"{e.Name}\" folder";
                    else if (saves is null && SteamId.IsMatch(e.Name)) saves = "has a folder named after a Steam account, where games keep saves";
                    pending.Push((DirectoryInfo)e);
                }
            }
            catch (DirectoryNotFoundException) { }  // deleted while measuring
            catch (UnauthorizedAccessException) { unreadable = true; }
            catch (IOException) { unreadable = true; }
        }
        if (saves is null && path.Contains("save", StringComparison.OrdinalIgnoreCase)) saves = "its name says saves";
        return new Measured(bytes, latest, saves, unreadable);
    }

    private static (Category, string, string?, string?) Classify(string path, string name, Root root, Measured m, string? cacheWhat, Signals signals, NameMatcher matcher, ISet<string> ignored, History history)
    {
        if (ignored.Contains(path)) return (Category.Ignored, "You chose to ignore it", null, null);
        if (cacheWhat is not null) return (Category.Cache, char.ToUpper(cacheWhat[0]) + cacheWhat[1..], null, null);
        if (Rules.IsSystem(name)) return (Category.InUse, "Part of Windows or shared by many apps", null, null);
        string prefix = path.TrimEnd('\\') + "\\";
        var used = signals.Paths.FirstOrDefault(u => u.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || u.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (used is not null) return (Category.InUse, used.Reason, used.Owner, used.Proof);
        foreach (var (folder, owner, what) in Rules.KnownOwners)
            if (name.Equals(folder, StringComparison.OrdinalIgnoreCase) && matcher.Match(owner) is AppName ownerApp)
                return (Category.InUse, $"{char.ToUpper(what[0])}{what[1..]} ({ownerApp.Source})", ownerApp.Owner, ownerApp.Proof);
        if (matcher.Match(name) is AppName app) return (Category.InUse, $"Matches {app.Name} ({app.Source})", app.Owner, app.Proof);
        // A folder holding one named after an app on the PC is that app's ("Logishrd\LGHUB" is Logitech G HUB's).
        if (InnerMatch(path, matcher) is var (inner, innerApp)) return (Category.InUse, $"Holds {inner}, which matches {innerApp.Name} ({innerApp.Source})", innerApp.Owner, innerApp.Proof);

        // Nothing uses it now. What used it before, if a scan saw that (History).
        var before = history.Of(path);
        string when = before is null ? "" : before.LastSeen.ToString("d MMM yyyy");
        // A program that was seen running and is still on the PC: a portable tool that isn't running now.
        if (before?.Proof is string proof && File.Exists(proof))
            return (Category.InUse, $"{before.Owner} used it when it was running on {when}, and {System.IO.Path.GetFileName(proof)} is still on the PC", null, null);
        string nothing = before is null ? "Nothing installed uses it" : $"{before.Owner} used it until {when} and is gone now";

        if (m.SaveHint is not null) return (Category.GameSaves, $"{nothing}, but it {m.SaveHint}", null, null);
        if (root.Label.EndsWith("LocalLow")) return (Category.GameSaves, $"{nothing}; games keep saves and settings in LocalLow", null, null);
        // Parts of it couldn't be read, so its size, age and saves aren't known: err towards in use.
        if (m.Unreadable)
            return (Category.InUse, $"{nothing}, but Leftovers couldn't read all of it{(Elevated ? "" : " without administrator rights")}, so it can't tell", null, null);
        var age = DateTime.Now - m.LastChanged;
        if (age < Rules.Recent) return (Category.RecentlyUsed, $"{nothing}, but it changed {Ago(age)}", null, null);
        return (Category.Leftover, before is null ? "Nothing installed, running, starting with Windows or on PATH uses it" : $"{nothing}; nothing else uses it", null, null);
    }

    // The first folder directly inside `path` (of the first 32) whose name matches an app; names of common words
    // ("Logs", "Cache") and short ones are skipped.
    private static (string, AppName)? InnerMatch(string path, NameMatcher matcher)
    {
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(path).Take(32))
            {
                string inner = Path.GetFileName(dir);
                if (inner.Length < 4 || Rules.GenericWords.Contains(inner) || Rules.IsSystem(inner)) continue;
                if (matcher.Match(inner) is AppName app) return (inner, app);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    private static string Ago(TimeSpan t) => t.TotalHours < 24 ? "today" : t.TotalDays < 2 ? "yesterday" : $"{(int)t.TotalDays} days ago";
}


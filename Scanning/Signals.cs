using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Leftovers.Scanning;

// A name that says an app is on the PC (an installed program, its publisher, a Store app, a folder or program file
// of one), and where it came from. `WordMatch`: whether one shared word is enough (not for Store apps' compound names).
// `OwnerName`: the app the name stands for, when that isn't the name itself (a publisher's program); `Proof`: a
// program file that was running, for History (see UsedPath).
public sealed record AppName(string Name, string Source, bool WordMatch = true, string? OwnerName = null, string? Proof = null)
{
    public string Owner => OwnerName ?? Name;
}

// A file or folder something on the PC uses now, what uses it ("Running: obs64.exe") and its name ("obs64.exe").
// `Proof` is set for running programs only: a portable tool runs now and then, so History keeps its folders in use
// while that program file is still on the PC.
public sealed record UsedPath(string Path, string Reason, string Owner, string? Proof = null);

// An entry in Programs and Features whose uninstaller is gone, and its install folder too: the program was removed
// without it, or deleted by hand. `Key` is the full registry path of the entry.
public sealed record BrokenEntry(string Key, string Name, string Reason, bool NeedsAdmin);

// Everything that says a folder still belongs to something: read once per scan, read-only.
public sealed class Signals
{
    public List<AppName> Names { get; } = new();
    public List<UsedPath> Paths { get; } = new();
    public List<BrokenEntry> Broken { get; } = new();

    public static Signals Collect()
    {
        var s = new Signals();
        s.ReadUninstallEntries();
        s.ReadStoreApps();
        s.ReadPerUserPrograms();
        s.ReadProcesses();
        s.ReadServices();
        s.ReadRunKeys();
        s.ReadPath();
        s.ReadShortcuts();
        s.ReadEditorExtensions();
        s.AddPathNames();
        return s;
    }

    // Programs and Features: names, publishers, and the folders their entries point to. An entry whose uninstaller
    // and install folder aren't there (IsBroken) is also listed in Broken.
    private void ReadUninstallEntries()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, sub) in new[] { (Registry.LocalMachine, key), (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.CurrentUser, key) })
        {
            using var root = hive.OpenSubKey(sub);
            if (root is null) continue;
            foreach (string id in root.GetSubKeyNames())
            {
                using var e = root.OpenSubKey(id);
                if (e is null) continue;
                string? name = e.GetValue("DisplayName") as string;
                string label = name ?? id;
                // A broken entry is listed, and its paths are gone, but its names still count: a program moved to
                // another folder leaves the same broken entry as one deleted by hand (Unity's editor, moved from
                // D:\Unity Engine to D:\Unity\Engine, on 2026-12-10), and a name keeps its folders in use.
                bool broken = false;
                if (IsBroken(e) is string why)
                {
                    Broken.Add(new BrokenEntry($@"{hive.Name}\{sub}\{id}", label, why, hive == Registry.LocalMachine));
                    broken = true;
                }
                if (name is not null) Names.Add(new AppName(name, "Installed program"));
                if (e.GetValue("Publisher") is string publisher && publisher.Trim().Length > 0) Names.Add(new AppName(publisher, $"Publisher of {label}", OwnerName: label));
                if (broken) continue;
                if (e.GetValue("InstallLocation") is string loc && Rooted(loc) is string dir)
                {
                    Paths.Add(new UsedPath(dir, $"Installed program: {label}", label));
                    AddInnerFolderNames(dir, label);
                }
                foreach (string value in new[] { "DisplayIcon", "UninstallString", "QuietUninstallString" })
                {
                    if (e.GetValue(value) is string cmd && ExeOf(cmd) is string exe) Paths.Add(new UsedPath(exe, $"Installed program: {label}", label));
                }
            }
        }
    }

    // Why an entry is broken, or null when it isn't (or can't be told). Broken means: Programs and Features shows it,
    // its uninstaller is a file that is gone, and its install folder and icon are gone too, on a drive that is there.
    // An entry whose uninstaller is msiexec or another program without a full path is never called broken.
    private static string? IsBroken(RegistryKey e)
    {
        string? uninstaller = e.GetValue("UninstallString") is string cmd ? ExeOf(cmd) : null;
        if (e.GetValue("DisplayName") is not string || e.GetValue("SystemComponent") is 1 || e.GetValue("ParentKeyName") is string) return null;
        if (uninstaller is null || !Gone(uninstaller)) return null;
        string? install = e.GetValue("InstallLocation") is string loc ? Rooted(loc) : null;
        if (install is not null && !Gone(install)) return null;
        if (e.GetValue("DisplayIcon") is string icon && ExeOf(icon) is string iconFile && !Gone(iconFile)) return null;
        return $"Its uninstaller isn't where this entry says ({uninstaller}){(install is null ? "" : ", and neither is its install folder")}. " +
               "The program may have been moved or deleted; Uninstall in Windows' Installed apps won't work for it";
    }

    // Whether a file or folder is surely gone: not there, nor under the other Program Files (a 32-bit entry's
    // %ProgramFiles% reads as the 64-bit folder here), on a local drive that is there. A missing drive or a network
    // path can't tell.
    private static bool Gone(string path)
    {
        if (path.StartsWith(@"\\")) return false;
        string? root = System.IO.Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return false;
        if (File.Exists(path) || Directory.Exists(path)) return false;
        string x64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        foreach (var (from, to) in new[] { (x64 + "\\", x86 + "\\"), (x86 + "\\", x64 + "\\") })
        {
            if (from.Length > 1 && path.StartsWith(from, StringComparison.OrdinalIgnoreCase))
            {
                string other = to + path[from.Length..];
                if (File.Exists(other) || Directory.Exists(other)) return false;
            }
        }
        return true;
    }

    // The folders right inside a program's install folder, as names. An Unreal Engine game keeps its saves in
    // AppData\Local\<project>, named after the project folder inside the install folder ("Sandfall" in Clair Obscur's).
    private void AddInnerFolderNames(string installDir, string label)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (installDir.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || installDir.Length <= 3) return;
        try
        {
            foreach (string inner in Directory.EnumerateDirectories(installDir).Take(60))
            {
                string name = System.IO.Path.GetFileName(inner);
                if (name.Length >= 4 && !PathStop.Contains(name) && !Rules.GenericWords.Contains(name) && !name.StartsWith('_'))
                    Names.Add(new AppName(name, $"Folder inside {label}", OwnerName: label));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Store apps for this user, by package name ("DellInc.AlienwareCommandCenter").
    private void ReadStoreApps()
    {
        using var root = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
        if (root is null) return;
        foreach (string full in root.GetSubKeyNames())
        {
            // "DellInc.AlienwareCommandCenter_6.1..." -> "AlienwareCommandCenter", matched whole, not by one word.
            string name = full.Split('_')[0];
            int dot = name.IndexOf('.');
            Names.Add(new AppName(dot > 0 ? name[(dot + 1)..] : name, "Store app", WordMatch: false));
        }
    }

    // Apps installed for this user only, which don't always register with Programs and Features.
    private void ReadPerUserPrograms()
    {
        string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(programs)) Names.Add(new AppName(System.IO.Path.GetFileName(dir), "Installed for you (AppData\\Local\\Programs)"));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void ReadProcesses()
    {
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (Native.ProcessPath(p.Id) is string exe) Paths.Add(new UsedPath(exe, $"Running: {System.IO.Path.GetFileName(exe)}", System.IO.Path.GetFileName(exe), exe));
            }
        }
    }

    private void ReadServices()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        if (root is null) return;
        foreach (string name in root.GetSubKeyNames())
        {
            using var svc = root.OpenSubKey(name);
            if (svc?.GetValue("ImagePath") is string cmd && ExeOf(cmd) is string exe) Paths.Add(new UsedPath(exe, $"Service: {name}", $"the service {name}"));
        }
    }

    private void ReadRunKeys()
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        foreach (var (hive, sub) in new[] { (Registry.CurrentUser, run), (Registry.LocalMachine, run), (Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run") })
        {
            using var key = hive.OpenSubKey(sub);
            if (key is null) continue;
            foreach (string name in key.GetValueNames())
            {
                if (key.GetValue(name) is string cmd && ExeOf(cmd) is string exe) Paths.Add(new UsedPath(exe, $"Starts with Windows: {name}", name));
            }
        }
    }

    // Tools on PATH, such as a command-line tool kept in AppData.
    private void ReadPath()
    {
        foreach (var target in new[] { EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            string? path = Environment.GetEnvironmentVariable("PATH", target);
            if (path is null) continue;
            foreach (string part in path.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (Rooted(part) is string dir) Paths.Add(new UsedPath(dir, "On PATH", $"the PATH entry {dir}"));
            }
        }
    }

    // Start menu and desktop shortcuts: a portable app you start from a shortcut is still in use.
    private void ReadShortcuts()
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic? shell = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            if (shell is null) return;
            foreach (var folder in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
            {
                string dir = Environment.GetFolderPath(folder);
                if (dir.Length == 0) continue;
                IEnumerable<string> links;
                try
                {
                    links = Directory.EnumerateFiles(dir, "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).ToList();
                }
                catch (IOException) { continue; }
                foreach (string link in links)
                {
                    try
                    {
                        string target = (string)shell.CreateShortcut(link).TargetPath;
                        if (Rooted(target) is string t) Paths.Add(new UsedPath(t, $"Shortcut: {System.IO.Path.GetFileNameWithoutExtension(link)}", System.IO.Path.GetFileNameWithoutExtension(link)));
                    }
                    catch (Exception)
                    {
                        // A broken shortcut says nothing.
                    }
                }
            }
        }
        catch (Exception)
        {
            // Without the scripting host there are no shortcut signals; the others still work.
        }
        finally
        {
            if (shell is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    // Editors built on VS Code and where they keep their extensions. Extensions install tools of their own outside the
    // editor (GitLens puts the GitKraken CLI in AppData\Local\GitKrakenCLI and its data in AppData\Local\gk), so an
    // installed extension's names say its folders are in use.
    private static readonly (string Folder, string Editor)[] Editors =
    {
        (".vscode", "VS Code"), (".vscode-insiders", "VS Code Insiders"), (".cursor", "Cursor"), (".vscode-oss", "VSCodium"),
        (".windsurf", "Windsurf"), (".antigravity", "Antigravity"),
    };

    // Sites that host many projects: their name says nothing about whose extension it is.
    private static readonly HashSet<string> HostSites = new(StringComparer.OrdinalIgnoreCase)
    {
        "github", "gitlab", "bitbucket", "visualstudio", "microsoft", "aka", "npmjs", "sourceforge", "google", "codeberg",
        "readthedocs", "githubusercontent", "vscode", "marketplace", "go", "open-vsx",
    };

    // Each installed extension's publisher, name, display name, author and homepage site ("gitkraken.com" ->
    // "GitKraken", spelled as the extension's own texts spell it, so its initials "gk" match too).
    private void ReadEditorExtensions()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var (folder, editor) in Editors)
        {
            string root = System.IO.Path.Combine(home, folder, "extensions");
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> dirs;
            try { dirs = Directory.EnumerateDirectories(root).ToList(); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            foreach (string dir in dirs)
            {
                try
                {
                    string manifest = System.IO.Path.Combine(dir, "package.json");
                    if (!File.Exists(manifest)) continue;
                    string json = File.ReadAllText(manifest);
                    string nlsFile = System.IO.Path.Combine(dir, "package.nls.json");
                    string nls = File.Exists(nlsFile) ? File.ReadAllText(nlsFile) : "";
                    using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                    var p = doc.RootElement;
                    string? Text(string key) => p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    string? name = Text("name");
                    string label = $"{editor} extension {Localized(Text("displayName"), nls) ?? name}";
                    foreach (string? n in new[] { Text("publisher"), name, Localized(Text("displayName"), nls), Author(p) })
                        if (!string.IsNullOrWhiteSpace(n)) Names.Add(new AppName(n.Trim(), label, WordMatch: false, OwnerName: label));
                    foreach (string? url in new[] { Text("homepage"), Url(p, "repository"), Url(p, "bugs") })
                        if (SiteName(url) is string site) Names.Add(new AppName(Spelled(site, json + nls), label, WordMatch: false, OwnerName: label));
                }
                catch (Exception)
                {
                    // A manifest that can't be read says nothing; the other extensions still count.
                }
            }
        }

        // "%gitlens.displayName%" -> the text in package.nls.json.
        static string? Localized(string? text, string nls)
        {
            if (text is null || !text.StartsWith('%') || !text.EndsWith('%')) return text;
            var m = Regex.Match(nls, "\"" + Regex.Escape(text.Trim('%')) + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        static string? Author(JsonElement p) => p.TryGetProperty("author", out var a)
            ? a.ValueKind == JsonValueKind.String ? a.GetString() : a.ValueKind == JsonValueKind.Object && a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null
            : null;

        static string? Url(JsonElement p, string key) => p.TryGetProperty(key, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Object && v.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null
            : null;

        // "https://gitkraken.com/gitlens" -> "gitkraken"; nothing for hosting sites.
        static string? SiteName(string? url)
        {
            if (url is null || !Uri.TryCreate(url.Replace("git+", ""), UriKind.Absolute, out var uri)) return null;
            var parts = uri.Host.Split('.');
            if (parts.Length < 2) return null;
            string site = parts[^2];
            return site.Length >= 3 && !HostSites.Contains(site) && !HostSites.Contains(uri.Host) ? site : null;
        }

        // The site's name as the extension writes it ("GitKraken"), or as it is.
        static string Spelled(string site, string texts)
        {
            foreach (Match x in Regex.Matches(texts, $@"\b{Regex.Escape(site)}\b", RegexOptions.IgnoreCase))
                if (x.Value.Any(char.IsUpper)) return x.Value;
            return site;
        }
    }

    // Folders and program files of everything in use, as names: data folders are often named after the install folder
    // or the program ("LGHUB", "EADesktop", "Sandfall") rather than after the name in Programs and Features.
    private void AddPathNames()
    {
        string user = Environment.UserName;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var used in Paths.ToList())
        {
            string[] parts = used.Path.Split(System.IO.Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < parts.Length; i++) // parts[0] is the drive
            {
                string part = i == parts.Length - 1 && IsFile(parts[i]) ? System.IO.Path.GetFileNameWithoutExtension(parts[i]) : parts[i];
                if (part.Length < 2 || part.Equals(user, StringComparison.OrdinalIgnoreCase) || PathStop.Contains(part)) continue;
                if (Rules.GenericWords.Contains(part)) continue;
                if (seen.Add(part)) Names.Add(new AppName(part, $"Folder or program of {used.Reason}", OwnerName: used.Owner, Proof: used.Proof));
            }
        }
        static bool IsFile(string s) => System.IO.Path.HasExtension(s) && s.Length > 4;
    }

    // Folder names in paths that say nothing about which app it is.
    private static readonly HashSet<string> PathStop = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program Files", "Program Files (x86)", "ProgramData", "Windows", "System32", "SysWOW64", "SystemApps", "WinSxS",
        "Users", "AppData", "Local", "Roaming", "LocalLow", "Programs", "Common Files", "Microsoft", "WindowsApps",
        "OneDrive", "Documents", "Desktop", "Downloads", "Projects", "Temp", "bin", "binaries", "win64", "win32", "x64",
        "x86", "amd64", "lib", "libs", "resources", "current", "app", "apps", "tools", "Game Installations", "steamapps",
        "common", "content", "data", "Packages", "Package Cache", "Installer", "drivers", "DriverStore", "FileRepository",
        "svchost", "rundll32", "dllhost", "conhost", "explorer", "msiexec", "cmd", "powershell", "WindowsPowerShell",
        "v1.0", "Framework", "Framework64", "dotnet", "shared", "runtime", "runtimes", "release", "debug", "build",
        "dist", "out", "native", "plugins", "modules", "node_modules", "Scripts", "update", "updates", "launcher",
    };

    // A full path, environment variables expanded, without quotes or a trailing separator; null for anything else.
    internal static string? Rooted(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string v = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"')).TrimEnd('\\', '/');
        if (v.Length < 3 || !System.IO.Path.IsPathFullyQualified(v)) return null;
        try
        {
            return System.IO.Path.GetFullPath(v);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // The program a command line runs: "\"C:\x\a.exe\" /u" or "C:\x\a.exe,0" or "C:\x y\a.exe -k". Null when the
    // command names no full path (msiexec /x{...}).
    internal static string? ExeOf(string command)
    {
        string c = Environment.ExpandEnvironmentVariables(command.Trim());
        if (c.StartsWith(@"\??\")) c = c[4..];
        string candidate;
        if (c.StartsWith('"'))
        {
            int end = c.IndexOf('"', 1);
            candidate = end > 0 ? c[1..end] : c[1..];
        }
        else
        {
            int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            candidate = exe > 0 ? c[..(exe + 4)] : c.Split(',')[0];
        }
        int comma = candidate.LastIndexOf(',');
        if (comma > 2 && int.TryParse(candidate[(comma + 1)..], out _)) candidate = candidate[..comma];
        return Rooted(candidate);
    }
}

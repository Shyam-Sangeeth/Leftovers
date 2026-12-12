namespace Leftovers.Scanning;

// What Leftovers knows without asking the PC: folders that belong to Windows, caches that rebuild themselves, and
// words too common to tell apps apart.
public static class Rules
{
    // A folder untouched this long, and used by nothing, is a leftover; one changed more recently might belong to a
    // portable tool or a running setup, so it's shown apart and never ticked by "Tick suggested".
    public static readonly TimeSpan Recent = TimeSpan.FromDays(30);

    // Folders of Windows itself, .NET, installers' caches (deleting them breaks repairing or uninstalling programs) and
    // shared folders. Never listed. Names, case ignored.
    private static readonly HashSet<string> SystemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Packages", "Programs", "Temp", "Common Files", "ModifiableWindowsApps", "WindowsApps",
        "Uninstall Information", "Internet Explorer", "Windows Defender", "Windows Defender Advanced Threat Protection",
        "Windows Mail", "Windows Media Player", "Windows NT", "Windows Photo Viewer", "Windows Sidebar",
        "WindowsPowerShell", "Windows Kits", "Windows Security", "Reference Assemblies", "MSBuild", "dotnet", "Microsoft.NET",
        "Microsoft SDKs", "Microsoft Visual Studio", "Microsoft DevDiv", "Hyper-V", "InstallShield Installation Information",
        "Package Cache", "Caphyon", "Packages", "regid.1991-06.com.microsoft", "SoftwareDistribution", "ssh",
        "USOPrivate", "USOShared", "Whesvc", "CrossDevice", "Comms", "ConnectedDevicesPlatform", ".IdentityService",
        "PeerDistRepub", "VirtualStore", "Publishers", "PlaceholderTileLogoFolder", "ToastNotificationManagerCompat",
        "WindowsOobeAppHost", "Application Data", "History", "Temporary Internet Files", "Desktop", "Documents",
        "Start Menu", "Templates", "NuGet", "Microsoft Help", "speech", "Backup", "OneDrive",
        // Anti-cheat shared by games: games install it again when they start, but may need administrator rights to.
        "EasyAntiCheat", "EasyAntiCheat_EOS", "EasyAntiCheat_EOS_Setup",
        // The Sentry crash reporter's install id, shared by every app built with it.
        "Sentry",
    };

    // Name starts that are always Windows' or an installer's cache.
    private static readonly string[] SystemPrefixes = { "Windows ", "Microsoft ", "Intel Package Cache", "Package Cache" };

    public static bool IsSystem(string name) => SystemNames.Contains(name) || SystemPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    // Caches that apps and Windows fill again when needed, relative to AppData\Local or ProgramData. Clearing one
    // frees space; the cost is a slower first start (shader caches) or downloading again (package caches).
    public static readonly (string Root, string Relative, string What)[] Caches =
    {
        ("Local", @"NVIDIA\DXCache", "NVIDIA's DirectX shader cache: games compile shaders again on their next start"),
        ("Local", @"NVIDIA\GLCache", "NVIDIA's OpenGL shader cache"),
        ("Local", @"D3DSCache", "Windows' DirectX shader cache"),
        ("Local", @"AMD\DxCache", "AMD's DirectX shader cache"),
        ("Local", @"CrashDumps", "crash reports of programs that crashed"),
        ("Local", @"pip", "pip's download cache for Python packages"),
        ("Local", @"npm-cache", "npm's download cache, plus packages that npx runs (downloaded again on next use)"),
        ("Local", @"Yarn", "Yarn's download cache"),
        ("Local", @"uv", "uv's download cache for Python packages"),
        ("Local", @"ms-playwright", "browsers Playwright downloaded; it downloads them again when a tool needs them"),
        ("Local", @"ort.pyke.io", "ONNX Runtime downloads; downloaded again when an app needs them"),
        ("ProgramData", @"NVIDIA Corporation\NV_Cache", "NVIDIA's shader cache shared by all users"),
        ("ProgramData", @"dbg", "the Windows debugger's symbol cache: it downloads symbols again when needed"),
        ("Local", @"DBG", "the Windows debugger's own cache"),
        ("Local", @"fontconfig", "the font cache of programs built on fontconfig (KiCad, GIMP, Inkscape and others)"),
        ("Local", @"NEO", "the compiler cache of Intel's graphics driver (its compute runtime, NEO)"),
    };

    // Folders whose name doesn't say whose they are, and the app they belong to: in use while that app is installed,
    // a leftover once it's gone. Each one found on the real PC by searching the programs for the folder's name.
    public static readonly (string Folder, string Owner, string What)[] KnownOwners =
    {
        // IDMan.exe builds "%s%sDMCache\%s" and "%s\settings.bak" (its CIDMCacheDatabase); found 2026-12-10.
        ("DMCache", "Internet Download Manager", "Internet Download Manager's cache and settings backup"),
    };

    // Words that don't identify an app: "Games" alone mustn't make "Rockstar Games" look like "Riot Games".
    public static readonly HashSet<string> GenericWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "games", "game", "software", "studio", "studios", "interactive", "entertainment", "technologies", "technology",
        "systems", "data", "app", "apps", "application", "launcher", "client", "cache", "common", "shared", "files",
        "program", "programs", "update", "updater", "helper", "service", "services", "tools", "tool", "windows",
        "desktop", "online", "digital", "production", "productions", "company", "default", "temp", "local", "user",
        "plugins", "plugin", "engine", "components", "installer", "setup", "runtime", "driver", "drivers", "corporation",
        "corp", "inc", "ltd", "llc", "gmbh", "limited", "the", "and", "for", "x64", "x86", "64bit", "32bit", "edition",
        "microsoft", "manager", "center", "control", "settings", "config", "logs", "data", "support", "bonuscontent",
        "content", "media", "audio", "video", "player", "network", "web", "browser", "cloud", "code", "core", "open",
        "free", "pro", "plus", "global", "international", "group", "labs", "lab", "team", "works", "world", "mobile",
        "old", "new", "beta", "preview", "sdk", "net", "com", "org", "secrets", "messenger", "session", "heartbeat",
        "server", "statistics", "anti", "webview", "webview2", "view", "edge", "community", "wireless", "desk", "panel",
        "development", "debugging", "additional", "minimum", "redistributable", "speech", "platform", "recognition",
        "language", "pack", "targeting", "host", "resolver", "toolset", "manifest", "workload", "toolchain", "current",
        "mono", "visual", "studios", "store", "extension", "extensions", "prerequisites", "container", "notification",
        "utility", "peripheral", "display", "smart", "documentation", "chipset", "management", "provider", "wmi",
        "serial", "bluetooth", "optimization", "interface", "framework", "templates", "intellisense", "package",
        "packages", "assets", "library", "graphics", "virtual", "backend", "watchdog", "telemetry", "share", "remote",
        "play", "version", "contributors", "project", "foundation", "authors", "author",
    };

    // File and folder names that mark game saves. Saves are never ticked by "Tick suggested".
    public static readonly HashSet<string> SaveFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "SaveGames", "SaveGame", "Saves", "Save", "SaveData", "savedata", "GSE Saves", "Savegames", "remote",
    };

    public static readonly HashSet<string> SaveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sav", ".save", ".sl2", ".co2", ".savegame", ".ess", ".dat_save",
    };
}

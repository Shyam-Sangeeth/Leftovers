using System.IO;
using System.Text.Json;

namespace Leftovers.Scanning;

// %APPDATA%\Leftovers\history.json: which app each folder belonged to at the last scan that found it in use. When a
// later scan finds nothing using the folder, its reason names that app ("Used by Discord until 3 Dec 2026, which is
// gone now"). A folder last seen used by a program that ran from it stays in use while that program file is there:
// a portable tool doesn't always run. History never moves a folder towards the suggestions on its own.
public sealed class History
{
    public sealed record Entry(string Owner, string? Proof, DateTime LastSeen);

    public Dictionary<string, Entry> Folders { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Leftovers", "history.json");

    public static History Load()
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<History>(File.ReadAllText(FilePath));
            if (loaded is not null)
            {
                loaded.Folders = new Dictionary<string, Entry>(loaded.Folders, StringComparer.OrdinalIgnoreCase);
                return loaded;
            }
        }
        catch (Exception)
        {
            // No history yet, or a file that can't be read: start a new one.
        }
        return new History();
    }

    public Entry? Of(string path) => Folders.TryGetValue(path, out var e) ? e : null;

    // After a scan: every folder in use with a known owner is noted again with today's date; folders that are gone
    // from the disk are forgotten.
    public void Record(IEnumerable<Found> found)
    {
        var today = DateTime.Today;
        foreach (var f in found)
        {
            if (f.Category == Category.InUse && f.Owner is not null && f.Parts is null)
                Folders[f.Path] = new Entry(f.Owner, f.Proof ?? Of(f.Path)?.Proof, today);
        }
        foreach (string path in Folders.Keys.ToList())
        {
            if (!Directory.Exists(path)) Folders.Remove(path);
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception)
        {
            // History only improves the reasons; a scan works without it.
        }
    }
}

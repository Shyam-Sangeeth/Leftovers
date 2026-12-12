using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Leftovers;

// %APPDATA%\Leftovers\settings.json: the folders the user chose to ignore.
public sealed class Settings
{
    public List<string> Ignored { get; set; } = new();

    // Why the file couldn't be read, when it exists but couldn't be: the window says so (folders the user ignored may
    // show as suggestions), and the first save keeps the old file as settings.unreadable.json instead of writing over it.
    [JsonIgnore] public string? LoadError { get; private set; }

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Leftovers", "settings.json");

    public static Settings Load()
    {
        if (!File.Exists(FilePath)) return new Settings();
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            }
            catch (IOException) when (attempt < 3)
            {
                Thread.Sleep(200); // a sync tool or antivirus may have it open for a moment
            }
            catch (Exception ex)
            {
                return new Settings { LoadError = ex.Message };
            }
        }
    }

    // Throws IOException or UnauthorizedAccessException when the file can't be written.
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        if (LoadError is not null && File.Exists(FilePath))
        {
            File.Copy(FilePath, Path.ChangeExtension(FilePath, ".unreadable.json"), true);
            LoadError = null;
        }
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, true);
    }

    public HashSet<string> IgnoredSet() => new(Ignored, StringComparer.OrdinalIgnoreCase);
}

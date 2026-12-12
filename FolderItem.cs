using System.ComponentModel;
using Leftovers.Scanning;

namespace Leftovers;

// One row of the list.
public sealed class FolderItem : INotifyPropertyChanged
{
    public FolderItem(Found f)
    {
        Found = f;
    }

    public Found Found { get; }
    public string Path => Found.Path;
    public string Name => Found.Name;
    public string Location => Found.Location;
    public long Bytes => Found.Bytes;
    public string SizeText => Found.Category == Category.BrokenEntry ? "" : Format.Size(Found.Bytes);
    public string LastChangedText => Found.LastChanged == DateTime.MinValue ? "" : Found.LastChanged.ToString("d MMM yyyy");
    public string Reason => Found.Reason;
    public Category Category => Found.Category;
    public bool CanTick => Found.Category is not (Category.InUse or Category.Ignored or Category.BrokenEntry);
    // A folder on the disk (not an entry in Programs and Features).
    public bool IsFolder => Found.Category != Category.BrokenEntry && !Found.Path.StartsWith("HKEY_");

    // The group this row is listed under (the list groups by it, in the order of Category).
    public GroupKey Group => GroupKey.Of(Found.Category);

    private bool isChecked;
    public bool IsChecked
    {
        get => isChecked;
        set
        {
            if (isChecked == value || (value && !CanTick)) return;
            isChecked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

// A group of the list: its place, its heading and the category it holds. A record, so rows with the same category
// fall into one group.
public sealed record GroupKey(int Order, string Title, Category Category)
{
    public static GroupKey Of(Category c) => new((int)c, TitleOf(c), c);

    public static string TitleOf(Category c) => c switch
    {
        Category.Leftover => "Left by uninstalled apps",
        Category.RecentlyUsed => "Not matched to an app, but changed lately",
        Category.GameSaves => "May hold game saves",
        Category.Cache => "Caches and temporary files",
        Category.BrokenEntry => "Installed apps entries whose uninstaller isn't there",
        Category.Ignored => "Ignored by you",
        _ => "In use, shown for reference",
    };

    public override string ToString() => Title;
}

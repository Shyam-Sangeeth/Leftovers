using System.Text.RegularExpressions;

namespace Leftovers.Scanning;

// Whether a folder's name names an app on the PC. Matches only on word boundaries, so "Logi" matches "Logitech G HUB"
// but not "Unity Technologies", and "Unity" matches "UnityHub" but not "Git Development Community":
//   - the same name, letters and digits only ("MSI" and "MSI", "LGHUB" and "LGHUB");
//   - one name starting the other ("Logi" / "Logitech", "Unity" / "UnityHub"), 4 letters or more;
//   - one name being a run of whole words of the other ("Code" in "Microsoft Visual Studio Code");
//   - a distinctive word both share ("steelseries-gg-client" and "SteelSeries GG"), common words left out;
//   - initials ("IDM" for "Internet Download Manager").
// Matching too much only keeps a folder off the list; matching too little would suggest deleting an app's data, so
// when in doubt the rules match.
public sealed class NameMatcher
{
    private sealed record Entry(string Norm, List<string> Tokens, HashSet<string> Words, string Initials, AppName App);

    private readonly List<Entry> entries = new();

    public NameMatcher(IEnumerable<AppName> names)
    {
        foreach (var a in names)
        {
            string norm = Norm(a.Name);
            if (norm.Length < 2) continue;
            var tokens = Tokens(a.Name);
            entries.Add(new Entry(norm, tokens, a.WordMatch ? Distinctive(tokens, a.Name) : new HashSet<string>(), Initials(tokens), a));
        }
    }

    public AppName? Match(string folder)
    {
        string norm = Norm(folder);
        if (norm.Length < 2) return null;
        var tokens = Tokens(folder);
        var words = Distinctive(tokens, folder);
        foreach (var e in entries)
        {
            if (norm == e.Norm) return e.App;
            if (norm.Length >= 4 && e.Norm.StartsWith(norm)) return e.App;
            if (e.Norm.Length >= 4 && norm.StartsWith(e.Norm)) return e.App;
            if (norm.Length >= 4 && IsWordRun(norm, e.Tokens)) return e.App;
            if (e.Norm.Length >= 4 && IsWordRun(e.Norm, tokens)) return e.App;
            if (e.App.WordMatch && words.Overlaps(e.Words)) return e.App;
            if (norm.Length is >= 2 and <= 5 && norm.All(char.IsLetter) && e.Initials.Length >= 2 && norm == e.Initials) return e.App;
        }
        return null;
    }

    private static string Norm(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    // The words of a name, lower case: split at anything that isn't a letter or digit and at camelCase.
    private static List<string> Tokens(string s)
    {
        string spaced = Regex.Replace(s, "([a-z0-9])([A-Z])", "$1 $2");
        spaced = Regex.Replace(spaced, "([A-Z]+)([A-Z][a-z])", "$1 $2"); // "EADesktop" -> "EA Desktop"
        return Regex.Split(spaced.ToLowerInvariant(), "[^a-z0-9]+").Where(t => t.Length > 0).ToList();
    }

    // Whether `norm` is some run of whole consecutive words: "code" in [microsoft, visual, studio, code].
    private static bool IsWordRun(string norm, List<string> tokens)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            string run = "";
            for (int j = i; j < tokens.Count && run.Length < norm.Length; j++)
            {
                run += tokens[j];
                if (run == norm) return true;
            }
        }
        return false;
    }

    // Words that tell apps apart: 4 letters or more, not common, not all digits. Both the camelCase parts and the
    // unsplit words, so "SteelSeries" and "steelseries" share "steelseries".
    private static HashSet<string> Distinctive(List<string> tokens, string original)
    {
        var whole = Regex.Split(original.ToLowerInvariant(), "[^a-z0-9]+");
        // Trailing digits are versions or counts: "view2" is "view", which is common.
        return tokens.Concat(whole)
            .Select(w => w.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'))
            .Where(w => w.Length >= 4 && !Rules.GenericWords.Contains(w))
            .ToHashSet();
    }

    private static readonly HashSet<string> NotInInitials = new() { "the", "inc", "corp", "corporation", "ltd", "llc", "co", "gmbh", "x64", "x86" };

    // "Internet Download Manager" -> "idm". Only for names of two words or more, without versions in brackets.
    private static string Initials(List<string> tokens)
    {
        var letters = tokens.Where(t => !NotInInitials.Contains(t) && char.IsLetter(t[0])).Select(t => t[0]).ToArray();
        return letters.Length >= 2 ? new string(letters) : "";
    }
}

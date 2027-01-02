/// <summary>A shared tree as the database has it. Only the server reads this.</summary>
public sealed class SharedTree
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Maker { get; set; } = "";
    public string MakerId { get; set; } = "";

    /// <summary>Both names passed the check for words that everybody may read.</summary>
    public bool Checked { get; set; }

    /// <summary>The maker chose to show it in the public gallery.</summary>
    public bool Listed { get; set; }

    public int Day { get; set; }
    public int Score { get; set; }
    public int Pads { get; set; }
    public int Trunks { get; set; }
    public int Forks { get; set; }
    public DateTime Created { get; set; }

    /// <summary>The server's own drawing of the saved tree, or null until it is drawn.</summary>
    public byte[]? Drawing { get; set; }
}

/// <summary>A shared tree as one person's page gets it.</summary>
public sealed class TreeCard
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Maker { get; set; } = "";
    public bool Mine { get; set; }
    public bool Listed { get; set; }
    public int Score { get; set; }
    public int Forks { get; set; }
    public byte[]? Picture { get; set; }
}

/// <summary>What of a shared tree reaches other people, and what a name must be like.</summary>
public static class Sharing
{
    public const int LongestName = 40;
    public const int GalleryShown = 60;
    public const int OwnShown = 200;

    /// <summary>Shown in place of names that were never checked.</summary>
    public const string SomeTree = "A bonsai";
    public const string SomeMaker = "A gardener";

    /// <summary>What a log line calls a page. Whoever has the address of a shared tree can open it, so the address itself is never logged.</summary>
    public static string KindOfPage(string? path)
    {
        if (path is not null && path.StartsWith("/tree/", StringComparison.Ordinal))
        {
            return "a shared tree";
        }

        return path is not null && path.StartsWith("/gallery", StringComparison.Ordinal) ? "the gallery" : "the first page";
    }

    /// <summary>One line of ordinary text: no line breaks, control or invisible characters, no runs of spaces, at most <see cref="LongestName"/> long.</summary>
    public static string Clean(string? text)
    {
        var kept = new StringBuilder();

        foreach (var rune in (text ?? "").Normalize(NormalizationForm.FormKC).EnumerateRunes())
        {
            var isSpace = Rune.IsWhiteSpace(rune) || Rune.IsControl(rune);

            if (Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.Surrogate or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.OtherNotAssigned)
            {
                continue;
            }

            if (isSpace && (kept.Length == 0 || kept[^1] == ' '))
            {
                continue;
            }

            if (kept.Length + rune.Utf16SequenceLength > LongestName)
            {
                break;
            }

            kept.Append(isSpace ? " " : rune.ToString());
        }

        return kept.ToString().TrimEnd();
    }

    /// <summary>Why these two cleaned names can't even be sent to the check, or null.</summary>
    public static string? WhyNot(string name, string maker)
    {
        if (name.Length == 0 || maker.Length == 0)
        {
            return "Give the tree a name and say who made it.";
        }

        // An address or a number to call is not a name, whatever a model says of it
        return LooksLikeContact(name) || LooksLikeContact(maker) ? "A name can't be an address or a number." : null;
    }

    /// <param name="scores">What a moderation model found, 0 to 1 for each kind.</param>
    /// <returns>False also for a score that is not a number, and when the model gave no scores at all.</returns>
    public static bool IsForAll(IEnumerable<(string Kind, double Score)> scores)
    {
        var all = scores.ToList();
        return all.Count > 0 && all.All(score => score.Score < Limit(score.Kind));
    }

    /// <summary>What <paramref name="viewer"/> gets of a tree. Names that were not checked reach only their own maker.</summary>
    public static TreeCard Card(SharedTree tree, string viewer)
    {
        var mine = IsMine(tree, viewer);
        var named = mine || tree.Checked;
        return new TreeCard
        {
            Id = tree.Id, Name = named ? tree.Name : SomeTree, Maker = named ? tree.Maker : SomeMaker, Mine = mine,
            Listed = tree.Listed && tree.Checked, Score = tree.Score, Forks = tree.Forks, Picture = tree.Drawing,
        };
    }

    /// <summary>The gallery for one person: all of their own trees first, whatever their age, then the newest that their makers show to everybody.</summary>
    public static List<TreeCard> Gallery(IEnumerable<SharedTree> trees, string viewer)
    {
        var newest = trees.OrderByDescending(tree => tree.Created).ToList();
        var own = newest.Where(tree => IsMine(tree, viewer)).Take(OwnShown);
        var others = newest.Where(tree => !IsMine(tree, viewer) && tree.Listed && tree.Checked).Take(GalleryShown);
        return [.. own.Concat(others).Select(tree => Card(tree, viewer))];
    }

    /// <summary>The gallery's picture of a tree, drawn here from what was saved of it.</summary>
    public static byte[] Picture(string saved) => Bonsai.Load(saved).Portrait();

    // Everybody without a user id has the same id, "guest", so no tree can be said to belong to one of them
    private static bool IsMine(SharedTree tree, string viewer) => viewer.Length > 0 && viewer != Keeping.Nobody && tree.MakerId == viewer;

    private static bool LooksLikeContact(string text) =>
        text.Contains('@') || text.Contains("://") || text.Contains("www.", StringComparison.OrdinalIgnoreCase) || text.Count(char.IsDigit) >= 6;

    // A tree may be called Thunder or Dragon's Blood, so the limit for violence is higher than for the rest
    private static double Limit(string kind) =>
        kind.StartsWith("violence", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("illicit", StringComparison.OrdinalIgnoreCase) ? 0.6 : 0.25;
}

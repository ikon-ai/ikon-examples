/// <summary>What the model that writes the memo fills in. Every part is held to <see cref="MemoRules"/> before anybody reads it.</summary>
public sealed class MemoForm
{
    [System.ComponentModel.Description("Up to three short points that the advisers ended up agreeing on, one sentence each")]
    public List<string> Agree { get; set; } = [];

    [System.ComponentModel.Description("The strongest reason of those who ended for the proposal: one sentence that names no adviser. Empty when nobody ended for it")]
    public string WhyFor { get; set; } = "";

    [System.ComponentModel.Description("The strongest reason of those who ended against the proposal: one sentence that names no adviser. Empty when nobody ended against it")]
    public string WhyAgainst { get; set; } = "";

    [System.ComponentModel.Description("What would change Marlow's mind: one sentence")]
    public string Sceptic { get; set; } = "";

    [System.ComponentModel.Description("What would change Ines's mind: one sentence")]
    public string Builder { get; set; } = "";

    [System.ComponentModel.Description("What would change Abel's mind: one sentence")]
    public string Accountant { get; set; } = "";

    [System.ComponentModel.Description("What would change Priya's mind: one sentence")]
    public string Advocate { get; set; } = "";

    [System.ComponentModel.Description("What would change Soren's mind: one sentence")]
    public string LongView { get; set; } = "";

    [System.ComponentModel.Description("The one thing to find out first, before deciding: one sentence that starts with a verb")]
    public string First { get; set; } = "";
}

/// <param name="Opened">Where the adviser stood at the start.</param>
/// <param name="Mind">What would change their mind.</param>
public sealed record Stand(Seat Seat, int Opened, int Stance, string Mind);

/// <summary>The advisers who ended on one side, and their strongest reason. Who is on which side comes from the tally and never from a model.</summary>
/// <param name="Name">"For", "Against" or "Undecided".</param>
/// <param name="Why">One sentence, or nothing when none could be used.</param>
public sealed record Side(string Name, IReadOnlyList<Seat> Who, string Why);

/// <summary>The table's memo on one decision. The count, who moved and by whom come from the record. The sentences are a model's, held to the rules.</summary>
/// <param name="IsWritten">False when nothing could be written or checked, and also when any sentence that a model wrote was left out or replaced by one of the table's own.</param>
public sealed record Memo(string Decision, string Proposal, DateTimeOffset At, string Headline, IReadOnlyList<Stand> Stands, IReadOnlyList<string> Moved, IReadOnlyList<string> Agree, IReadOnlyList<Side> Sides, string First, bool IsWritten)
{
    /// <summary>Whether somebody ended for the proposal and somebody against it.</summary>
    [JsonIgnore]
    public bool IsSplit => Sides.Any(s => s.Name == MemoRules.For) && Sides.Any(s => s.Name == MemoRules.Against);

    /// <summary>The memo with every list in place. One that was written by an earlier version of the app may lack a part.</summary>
    public Memo Whole() => this with { Stands = Stands ?? [], Moved = Moved ?? [], Agree = Agree ?? [], Sides = Sides ?? [], Decision = Decision ?? "", Proposal = Proposal ?? "", Headline = Headline ?? "", First = First ?? "" };
}

public static partial class MemoRules
{
    [GeneratedRegex(@"\b(?:he|she|him|his|her|hers|himself|herself)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Gendered();

    /// <summary>Whether a sentence says "he", "she", "his" or "her" of somebody.</summary>
    public static bool Genders(string text) => Gendered().IsMatch(text);

    public const int LongestPoint = 220;
    public const string For = "For";
    public const string Against = "Against";
    public const string Undecided = "Undecided";
    public const int MostAgreed = 3;

    public const string NoFirst = "The table did not settle on one thing to find out first.";

    /// <summary>Builds the memo from the record and from what a model wrote, if anything.</summary>
    /// <param name="form">Null when nothing could be written, or when it did not pass the safety check.</param>
    public static Memo Build(Debate debate, MemoForm? form, DateTimeOffset at)
    {
        var given = Numbers.Of(debate.Record.Where(s => s.Who == null).Select(s => s.Words).Append(debate.Decision));
        var isWhole = form != null;

        // A sentence that the memo can't use is left out or replaced, and then the memo is no longer wholly the advisers' own
        string? Whole(string? written, string? kept)
        {
            isWhole &= kept != null || string.IsNullOrWhiteSpace(written);
            return kept;
        }

        // A sentence about an adviser calls them by name or "they". A model that guesses "he" or "she" guesses wrong for somebody
        string? Keep(string? text, bool isAboutAnAdviser = false) => Whole(text, Point(text, given) is { } point && !(Genders(point) && (isAboutAnAdviser || Enum.GetValues<Seat>().Any(s => Table.Names(point, s)))) ? point : null);

        string Replaced(string own)
        {
            isWhole = false;
            return own;
        }

        var minds = new[] { form?.Sceptic, form?.Builder, form?.Accountant, form?.Advocate, form?.LongView };
        var stands = Enum.GetValues<Seat>().Select(s => new Stand(s, debate.Opened[(int)s], debate.Stances[(int)s], Keep(minds[(int)s], isAboutAnAdviser: true) ?? Replaced(Ready.Mind(s)))).ToList();
        var sides = new[] { (For, 1, form?.WhyFor), (Against, -1, form?.WhyAgainst), (Undecided, 0, null) }
            .Select(side => (side.Item1, Who: Enum.GetValues<Seat>().Where(s => Math.Sign(debate.Stances[(int)s]) == side.Item2).ToList(), side.Item3))
            .Where(side => side.Who.Count > 0)
            .Select(side => new Side(side.Item1, side.Who, Whole(side.Item3, Reason(Keep(side.Item3), side.Who)) ?? ""))
            .ToList();
        var first = Keep(form?.First) ?? Replaced(NoFirst);
        var agree = (form?.Agree ?? []).Select(point => Keep(point)).OfType<string>().Distinct(StringComparer.Ordinal).Take(MostAgreed).ToList();
        return new Memo(debate.Decision, debate.Proposal, at, Tally.Headline(debate.Stances), stands, [.. debate.Moves.Select(Tell)], agree, sides, first, isWhole);
    }

    /// <summary>A side's reason may name nobody from another side: a model that puts an adviser on the wrong side would make the memo contradict its own count.</summary>
    private static string? Reason(string? why, IReadOnlyList<Seat> side) => why != null && !Enum.GetValues<Seat>().Any(s => !side.Contains(s) && Table.Names(why, s)) ? why : null;

    /// <summary>A sentence of the memo as it may be read: one line of a sensible length with no figure that the person did not give. Otherwise null.</summary>
    public static string? Point(string? text, IReadOnlySet<string> given)
    {
        var line = Regex.Replace(text ?? "", @"\s+", " ").Trim();

        if (line.Length < 8 || line.Length > LongestPoint || line.Contains('«') || line.Contains('»') || Numbers.Invented(line, given).Count > 0)
        {
            return null;
        }

        return line;
    }

    private const string AfterYou = "after you spoke.";

    /// <summary>What the memo's small print says about where it comes from. Somebody who reads a memo by its link is not the person the advisers heard.</summary>
    public static string Source(bool isOwner) => $"Written by AI advisers from what {(isOwner ? "you" : "the person who asked")} told them. It is not legal, medical or investment advice.";

    /// <summary>A change of mind in words, from the record alone, as the memo's owner reads it.</summary>
    public static string Tell(Move move)
    {
        var by = move.By == Table.You ? AfterYou : $"after {Table.OfKey(move.By)!.Name} spoke.";
        return $"{Table.Of(move.Who).Name} moved from {Stance.Label(move.From).ToLowerInvariant()} to {Stance.Label(move.To).ToLowerInvariant()} {by}";
    }

    /// <summary>A change of mind as a memo keeps it, for whoever reads it. Only its owner is "you".</summary>
    public static string ForReader(string moved, bool isOwner) => isOwner || !moved.EndsWith(AfterYou, StringComparison.Ordinal) ? moved : $"{moved[..^AfterYou.Length]}after the person who asked spoke.";
}

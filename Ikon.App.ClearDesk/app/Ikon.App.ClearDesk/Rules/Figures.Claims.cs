/// <summary>A date or an amount of money that a text mentions.</summary>
/// <param name="Day">The date, when it is one.</param>
public sealed record Mentioned(int Start, int End, Day? Day);

// What a reply needs of the number check: each number, date and name of a sentence by itself, so that code can find the words that back it
public static partial class Figures
{
    // Words that begin a sentence of a letter with a capital and name nobody
    private static readonly HashSet<string> LetterOpeners = new(StringComparer.Ordinal)
    {
        "thanks", "thank", "hi", "hello", "dear", "please", "sorry", "apologies", "understood", "noted", "received", "happy", "glad", "let", "just", "regarding", "kind", "best", "many", "sure", "great", "good",
        "unfortunately", "meanwhile", "first", "second", "third", "finally", "next", "one", "two", "three", "see", "looking", "hope", "hoping", "sincerely", "regards", "cheers", "ok", "okay", "agreed", "confirmed",
        "attached", "below", "above", "still", "now", "today", "tomorrow", "again", "perhaps", "maybe", "alternatively", "could", "would", "can", "may", "might", "should", "shall", "will", "do", "does", "did",
        "is", "are", "was", "were", "am", "i", "me", "us", "ours", "mine", "which", "whichever", "either", "both", "noting", "following", "further", "before", "after", "once", "quick", "short", "brief",
        "hey", "yep", "yeah", "nope", "well", "right", "oh", "absolutely", "certainly", "definitely", "appreciate", "talk", "speak", "sounds", "looks", "seems", "got", "send", "sending", "checking", "confirming",
        "wondering", "all", "any", "anything", "everything", "nothing", "also", "then", "so", "and", "but", "or", "if", "when", "as", "for", "with", "on", "in", "at", "to", "from", "by", "about",
        "perfect", "given", "excellent", "wonderful", "lovely", "fine", "yes", "no", "indeed", "fair", "true", "apologies", "congratulations", "welcome", "nice", "glad", "considering", "concerning", "according", "since",
    };

    /// <summary>Whether a text has a number of a sentence: the same value, counting the same thing.</summary>
    public static bool Has(Read said, Figure claim) => said.Figures.Any(s => s.Unit == claim.Unit && s.Values.Contains(claim.Values[0])) || (claim.IsOne && said.Ones.Contains(claim.Unit));

    /// <summary>Whether a text has a date of a sentence.</summary>
    public static bool Has(Read said, Day claim) => said.Days.Any(s => IsSame(claim, s));

    /// <summary>The words of a sentence that could name somebody or something: each must be found where the sentence takes its facts from.</summary>
    public static IReadOnlyList<string> NamesIn(string sentence, Read read) =>
        [.. Names(sentence, read)
            .Where(n => !(n.IsFirst && !n.IsCapitals && (Openers.Contains(Bare(n.Word)) || LetterOpeners.Contains(Bare(n.Word)))) && !n.Word.StartsWith("I'", StringComparison.Ordinal) && !n.Word.StartsWith("I\u2019", StringComparison.Ordinal))
            .Select(n => n.Word)];

    // "We'll" and "That's" begin a sentence as "we" and "that" do
    private static string Bare(string word) => word.ToLowerInvariant().Split('\'', '\u2019')[0];

    /// <summary>A word as names are compared: "Brenner's" and "brenner" are one.</summary>
    public static string NameKey(string word) => Key(word);

    /// <summary>Every word of a text as names are compared.</summary>
    public static HashSet<string> NameKeys(string text) => Scan(text).Where(t => t.Kind == Kind.Word).Select(t => Key(text[t.Start..t.End])).ToHashSet(StringComparer.Ordinal);

    /// <summary>The dates and the amounts of money in a text, with where they stand. An amount is one with a currency that the code knows: euros, dollars, pounds.</summary>
    public static IReadOnlyList<Mentioned> Mentions(string text)
    {
        var found = new List<Mentioned>();

        foreach (var (start, end) in Of(text, isQuote: true).Spans)
        {
            var alone = Of(text[start..end], isQuote: true);

            if (alone.Days.FirstOrDefault(d => d.Readings.Any(r => r.Day > 0)) is { } day)
            {
                found.Add(new Mentioned(start, end, day));
            }
            else if (alone.Days.Count == 0 && alone.Figures.Any(f => f.Unit is Unit.Euro or Unit.Dollar or Unit.Pound))
            {
                found.Add(new Mentioned(start, end, null));
            }
        }

        return found;
    }
}

/// <summary>Whether the AI's explanation is on the page.</summary>
public enum Explained
{
    Yes,
    No,

    /// <summary>The numbers changed before the text was there.</summary>
    TooLate,
}

/// <summary>What the page needs when there is no explanation.</summary>
public enum Unsaid
{
    Nothing,
    ShowNote,
    TryAgain,
}

/// <summary>Puts the numbers into a text, and refuses a text that has numbers of its own.</summary>
public static partial class Telling
{
    /// <summary>More than a short sentence isn't read. The rest is on the cards.</summary>
    public const int Longest = 180;

    private const int MostNumbers = 2;

    // One is left out, because it is also a word for a person or a thing. Languages that are not here are checked for digits only
    private static readonly HashSet<string> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "twenty", "thirty", "forty", "fifty", "sixty", "hundred", "hundreds", "thousand", "thousands", "million", "dozen", "dozens",
        "twice", "double", "doubles", "doubled", "triple", "triples", "tripled", "half", "halves", "halved", "third", "quarter", "percent",
        "kaksi", "kolme", "neljä", "viisi", "kuusi", "seitsemän", "kahdeksan", "yhdeksän", "kymmenen", "sata", "satoja", "tuhat", "tuhansia", "puolet", "kaksinkertainen", "kaksinkertaistuu", "prosenttia", "neljännes",
        "två", "tre", "fyra", "fem", "sex", "sju", "åtta", "nio", "tio", "hundra", "tusen", "hälften", "dubbelt", "dubbla", "procent",
        "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun", "zehn", "hundert", "tausend", "hälfte", "doppelt", "verdoppelt", "prozent", "drittel", "viertel",
        "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "cent", "cents", "mille", "moitié", "double", "tiers", "quart", "pourcent",
        "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve", "diez", "cien", "cientos", "mil", "miles", "mitad", "doble", "tercio", "cuarto",
        "due", "quattro", "cinque", "sei", "sette", "otto", "nove", "dieci", "cento", "mille", "mila", "metà", "doppio", "terzo", "percento",
    };

    [GeneratedRegex(@"\{([a-z_]+)\}")]
    private static partial Regex Slot();

    [GeneratedRegex(@"[\p{L}]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"[.!?](?=\s+\S)|[。！？](?=\S)")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"\p{N}+(?:[.,:]\p{N}+)*")]
    private static partial Regex Digits();

    /// <summary>The text with its numbers, or why it can't be used.</summary>
    /// <param name="said">What the person said. Their own numbers may be repeated.</param>
    public static (string? Text, string? Problem) Fill(string text, IReadOnlyList<Fact> facts, string said)
    {
        text = text.Trim();

        if (text.Length is 0 or > Longest)
        {
            return (null, text.Length == 0 ? "The text is empty." : "The text is too long.");
        }

        var known = facts.ToDictionary(f => f.Name, f => f.Text);
        var unknown = Slot().Matches(text).Select(m => m.Groups[1].Value).FirstOrDefault(n => !known.ContainsKey(n));

        if (unknown != null)
        {
            return (null, $"There is no slot {{{unknown}}}.");
        }

        var rest = Slot().Replace(text, " ");

        if (rest.Contains('{') || rest.Contains('}'))
        {
            return (null, "A slot is written wrong.");
        }

        if (SentenceEnd().IsMatch(rest))
        {
            return (null, "Write one sentence only.");
        }

        if (Slot().Count(text) + Digits().Count(rest) > MostNumbers)
        {
            return (null, "Use at most two numbers.");
        }

        var saidNumbers = Digits().Matches(said).Select(m => m.Value).ToHashSet();
        var saidWords = Word().Matches(said).Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (Digits().Matches(rest).Select(m => m.Value).FirstOrDefault(n => !saidNumbers.Contains(n)) is { } number)
        {
            return (null, $"The number {number} is not a slot.");
        }

        if (Word().Matches(rest).Select(m => m.Value).FirstOrDefault(w => NumberWords.Contains(w) && !saidWords.Contains(w)) is { } word)
        {
            return (null, $"The number word «{word}» is not a slot.");
        }

        return (Slot().Replace(text, m => known[m.Groups[1].Value]), null);
    }

    /// <summary>A change shows what it did without the AI. A plain question changes nothing on the page, so without an answer the page must say so.</summary>
    public static Unsaid Without(Explained explained, bool hasChange, string cannot) =>
        explained == Explained.Yes || hasChange ? Unsaid.Nothing : cannot.Length > 0 ? Unsaid.ShowNote : Unsaid.TryAgain;

    /// <summary>What can always be said without the AI: one sentence with two numbers at most.</summary>
    public static string Plain(Business now, SeasonResult nowResult, SeasonResult? thenResult)
    {
        var money = now.Money;
        var left = nowResult.Ledger.Result;

        if (thenResult == null)
        {
            var result = left >= 0 ? $"The {now.Period} leaves {money.Round(left)} after all costs" : $"The {now.Period} loses {money.Round(-left)}";
            var lost = nowResult.Lost > 0 ? $", and {Words.Number(nowResult.Lost)} {Words.LostOnes(now.Mode, nowResult.Lost)}" : "";
            return $"{result}{Why(now, nowResult) ?? lost}.";
        }

        var gain = thenResult.Ledger.Result - left;
        var people = thenResult.Lost - nowResult.Lost;
        var change = people == 0 ? "" : $", and {Words.Number(Math.Abs(people))} {(people > 0 ? "more" : "fewer")} {Words.LostOnes(now.Mode, Math.Abs(people))}";
        return $"{(gain == 0 ? "It makes no difference to the money" : $"{money.Round(Math.Abs(gain))} {(gain > 0 ? "more" : "less")} is left at the end of the {now.Period}")}{Why(now, thenResult) ?? change}.";
    }

    /// <summary>A loss is never shown without what costs most.</summary>
    private static string? Why(Business now, SeasonResult result) =>
        result.Ledger.Result < 0 && Facts.BiggestCost(now, result) is { } cost ? $", and the biggest cost is {cost.Name}, {now.Money.Round(cost.Amount)}" : null;
}

/// <summary>
/// How somebody writes, counted from their own lines. The Ringer gets the counts with the lines, its drafts are corrected by them, and what is told
/// about a person at the end comes from here too. Nothing in it is a guess.
/// </summary>
public sealed partial record Habits
{
    /// <summary>A habit that holds this often is followed.</summary>
    private const double Mostly = 0.75;

    public int Lines { get; init; }

    /// <summary>Lines that begin with a small letter, of those that begin with a letter that has both sizes.</summary>
    public Count SmallStarts { get; init; }

    /// <summary>Lines without a single capital letter.</summary>
    public Count NoCapitals { get; init; }

    /// <summary>Lines with a whole word in capitals, of at least three letters.</summary>
    public Count Shouts { get; init; }

    /// <summary>Lines that end in a full stop.</summary>
    public Count FullStops { get; init; }

    /// <summary>Lines that end without any mark or emoji.</summary>
    public Count OpenEnds { get; init; }
    public Count Exclamations { get; init; }
    public Count Questions { get; init; }
    public Count Dots { get; init; }
    public Count Commas { get; init; }
    public Count Brackets { get; init; }
    public Count Emoji { get; init; }
    public Count Laughs { get; init; }

    /// <summary>Words such as "dont" and "im", of all the words that take an apostrophe.</summary>
    public Count BareApostrophes { get; init; }

    /// <summary>The emoji they use, the most frequent first.</summary>
    public IReadOnlyList<string> Favourites { get; init; } = [];
    public string Laugh { get; init; } = "";
    public double Words { get; init; }
    public int FewestWords { get; init; }
    public int MostWords { get; init; }

    /// <param name="Of">How many there could have been.</param>
    public readonly record struct Count(int Times, int Of)
    {
        public double Share => Of == 0 ? 0 : (double)Times / Of;
        public bool IsUsual => Of > 0 && Share >= Mostly;
        public bool IsNever => Of > 0 && Times == 0;
    }

    public static Habits Of(IReadOnlyList<string> lines)
    {
        lines = [.. lines.Where(l => l.Length > 0)];
        var words = lines.Select(l => Rules.WordsOf(l).Count).DefaultIfEmpty(0).ToList();
        var starts = lines.Select(l => l.FirstOrDefault(char.IsLetter)).Where(c => char.IsLower(c) || char.IsUpper(c)).ToList();
        var emoji = lines.SelectMany(EmojiIn).ToList();
        var laughs = lines.SelectMany(l => LaughWords().Matches(l.ToLowerInvariant()).Select(m => m.Value)).ToList();
        return new Habits
        {
            Lines = lines.Count,
            SmallStarts = new Count(starts.Count(char.IsLower), starts.Count),
            NoCapitals = CountOf(l => !l.Any(char.IsUpper)) with { Of = lines.Count(l => l.Any(c => char.IsLower(c) || char.IsUpper(c))) },
            Shouts = CountOf(l => ShoutedWords().IsMatch(l)),
            FullStops = CountOf(l => l.EndsWith('.') && !l.EndsWith("..", StringComparison.Ordinal)),
            OpenEnds = CountOf(l => char.IsLetterOrDigit(l[^1])),
            Exclamations = CountOf(l => l.Contains('!')),
            Questions = CountOf(l => l.Contains('?')),
            Dots = CountOf(l => l.Contains("..")),
            Commas = CountOf(l => l.Contains(',')),
            Brackets = CountOf(l => l.Contains('(')),
            Emoji = CountOf(l => EmojiIn(l).Any()),
            Laughs = CountOf(l => LaughWords().IsMatch(l.ToLowerInvariant())),
            BareApostrophes = new Count(lines.Sum(l => Bare().Count(l)), lines.Sum(l => Bare().Count(l) + Contractions().Count(l))),
            Favourites = [.. emoji.GroupBy(e => e).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(6)],
            Laugh = laughs.GroupBy(l => l).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "",
            Words = words.Average(),
            FewestWords = words.Min(),
            MostWords = words.Max(),
        };

        Count CountOf(Func<string, bool> has) => new(lines.Count(has), lines.Count);
    }

    /// <summary>The counts in words, for the Ringer.</summary>
    public string InWords()
    {
        var counts = new List<string>
        {
            $"words in a line: {FewestWords} to {MostWords}, {Words.ToString("0.#", CultureInfo.InvariantCulture)} on average",
            Say("starts with a small letter", SmallStarts),
            Say("has no capital letter at all", NoCapitals),
            Say("has a word in ALL CAPITALS", Shouts),
            Say("ends in a full stop", FullStops),
            Say("ends with no mark at all", OpenEnds),
            Say("has an exclamation mark", Exclamations),
            Say("has a question mark", Questions),
            Say("has trailing dots (..)", Dots),
            Say("has a comma", Commas),
            Say("has brackets", Brackets),
            Say($"has emoji{(Favourites.Count > 0 ? $" ({string.Join(" ", Favourites)})" : "")}", Emoji),
            Say($"laughs in writing{(Laugh.Length > 0 ? $" (\"{Laugh}\")" : "")}", Laughs),
        };

        if (BareApostrophes.Of > 0)
        {
            counts.Add(Say("leaves the apostrophe out of words that need one", BareApostrophes));
        }

        return string.Join("\n", counts.Select(c => $"- {c}"));

        static string Say(string what, Count count) => $"{what}: {count.Times} of {count.Of}";
    }

    /// <summary>
    /// Corrects a draft where a model slips: small letters, end marks, apostrophes, emoji. Only habits that hold in nearly every line are followed.
    /// </summary>
    public string Wear(string draft)
    {
        // A dash that joins two halves of a sentence is a model's habit. Hardly anybody types it on a phone
        draft = Rules.Clean(LongDashes().Replace(draft, ", "), Rules.LongestAnswer);

        if (Lines == 0 || draft.Length == 0)
        {
            return draft;
        }

        if (Emoji.IsNever)
        {
            draft = Rules.Clean(EmojiMatch().Replace(draft, ""), Rules.LongestAnswer);
        }

        if (Exclamations.IsNever)
        {
            draft = draft.Replace("!", "");
        }

        if (NoCapitals.IsUsual)
        {
            draft = draft.ToLowerInvariant();
        }
        else if (SmallStarts.IsUsual || SmallStarts.IsNever)
        {
            var first = draft.ToList().FindIndex(char.IsLetter);

            if (first >= 0)
            {
                var letter = SmallStarts.IsUsual ? char.ToLowerInvariant(draft[first]) : char.ToUpperInvariant(draft[first]);
                var isShout = draft.Length > first + 1 && char.IsUpper(draft[first + 1]);
                draft = isShout ? draft : $"{draft[..first]}{letter}{draft[(first + 1)..]}";
            }
        }

        if (BareApostrophes.IsUsual)
        {
            draft = Contractions().Replace(draft, m => m.Value.Replace("'", ""));
        }

        if (FullStops.IsNever && draft.EndsWith('.') && !draft.EndsWith("..", StringComparison.Ordinal))
        {
            draft = draft[..^1];
        }
        else if (FullStops.IsUsual && draft.Length > 0 && char.IsLetterOrDigit(draft[^1]))
        {
            draft += ".";
        }

        return draft.Trim();
    }

    /// <summary>How far a line is from the way this person writes, from 0. The Ringer shows the draft that is nearest.</summary>
    public double GapTo(string line)
    {
        if (Lines == 0)
        {
            return 0;
        }

        var other = Of([line]);
        var words = other.Words < FewestWords ? (FewestWords - other.Words) / Math.Max(1, FewestWords) : other.Words > MostWords ? (other.Words - MostWords) / Math.Max(1.0, MostWords) : 0;
        var typical = Math.Abs(other.Words - Words) / Math.Max(2, Words) * 0.5;
        (Count Usual, Count Now)[] pairs =
        [
            (SmallStarts, other.SmallStarts), (Shouts, other.Shouts), (FullStops, other.FullStops), (OpenEnds, other.OpenEnds), (Exclamations, other.Exclamations),
            (Questions, other.Questions), (Dots, other.Dots), (Commas, other.Commas), (Brackets, other.Brackets), (Emoji, other.Emoji), (Laughs, other.Laughs),
        ];

        // A habit that comes and goes says little, so only the ones that hold weigh much
        return (words * 2) + typical + pairs.Where(p => p.Usual.Of > 0 && p.Now.Of > 0).Sum(p => Math.Pow(p.Usual.Share - p.Now.Share, 2));
    }

    /// <summary>As a sentence that was said aloud is written down: the same for everybody, so that no comma gives a person away.</summary>
    public static string Spoken(string text)
    {
        text = Rules.Clean(EmojiMatch().Replace(text, ""), Rules.LongestAnswer);

        if (text.Length == 0)
        {
            return text;
        }

        text = TypedMarks().Replace(ShoutedWords().Replace(text, m => m.Value.ToLowerInvariant()), m => m.Value.StartsWith('!') ? "." : ",").TrimEnd(',');
        text = BareWords().Replace(text, m => m.Value[..^m.Groups["end"].Length] + "'" + m.Groups["end"].Value);
        text = SentenceStarts().Replace(LoneI().Replace(text, "I"), m => m.Value.ToUpperInvariant());
        return text.Length > 0 && char.IsLetterOrDigit(text[^1]) ? $"{text}." : text;
    }

    private static IEnumerable<string> EmojiIn(string line) => EmojiMatch().Matches(line).Select(m => m.Value);

    [GeneratedRegex(@"[☀-➿⬀-⯿](?:\uFE0F)?|(?:\uD83C[\uDC00-\uDFFF]|\uD83D[\uDC00-\uDFFF]|\uD83E[\uDC00-\uDFFF])(?:\uFE0F)?(?:\u200D(?:[☀-➿]|\uD83C[\uDC00-\uDFFF]|\uD83D[\uDC00-\uDFFF]|\uD83E[\uDC00-\uDFFF])\uFE0F?)*")]
    private static partial Regex EmojiMatch();

    [GeneratedRegex(@"\b(?:a?ha(?:ha)+h?|he(?:he)+|hi(?:hi)+|lol|lmao|xd+|jaja(?:ja)*|w{3,}|mdr)\b")]
    private static partial Regex LaughWords();

    [GeneratedRegex(@"\b\p{Lu}{3,}\b")]
    private static partial Regex ShoutedWords();

    [GeneratedRegex(@"\b(?:dont|cant|wont|didnt|doesnt|isnt|wasnt|im|ive|ill|thats|its a|whats|hes|shes|theres|youre|theyre|couldnt|wouldnt|shouldnt|id)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Bare();

    [GeneratedRegex(@"\b(?:don|can|won|didn|doesn|isn|wasn|couldn|wouldn|shouldn)'t\b|\b(?:i|you|they|we)'(?:m|ve|ll|d|re)\b|\b(?:that|it|what|he|she|there)'s\b", RegexOptions.IgnoreCase)]
    private static partial Regex Contractions();

    [GeneratedRegex(@"!+|\s*\.{2,}")]
    private static partial Regex TypedMarks();

    [GeneratedRegex(@"\b(?:(?:don|can|won|didn|doesn|isn|wasn|couldn|wouldn|shouldn)(?<end>t)|i(?<end>m|ve)|(?:that|what|he|she|there)(?<end>s)|(?:you|they)(?<end>re)|it(?<end>s)(?=\s+(?:a|an|the|not|just|been|so|too)\b))\b", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex BareWords();

    [GeneratedRegex(@"\bi\b(?=[\s',.]|$)")]
    private static partial Regex LoneI();

    [GeneratedRegex(@"(?:^|[.?]\s+)\p{Ll}")]
    private static partial Regex SentenceStarts();

    [GeneratedRegex(@"\s*[—–]\s*")]
    private static partial Regex LongDashes();
}

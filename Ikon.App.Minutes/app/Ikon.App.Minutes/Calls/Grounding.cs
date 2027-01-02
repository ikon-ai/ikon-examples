/// <summary>Something that a piece writes in another way than it was said, such as "20" for "twenty".</summary>
public sealed class Fact
{
    [Description("As it stands in what you write")]
    public string Written { get; set; } = "";

    [Description("The exact words from the call that say it")]
    public string Said { get; set; } = "";
}

/// <summary>
/// Keeps numbers, dates and names that nobody said out of the pieces. The AI writes, and this looks for each number and
/// each name in what was said. What isn't there becomes a gap that somebody can answer. The first word of a sentence, and
/// one after a dash or a colon, has a capital letter whatever it is, so it is not taken for a name.
/// </summary>
public static partial class Grounding
{
    public const string AskNumber = "[Which number?]";
    public const string AskName = "[Which name?]";

    /// <summary>What has been said, ready to be searched.</summary>
    public sealed class Ground
    {
        private readonly HashSet<string> _words;
        private readonly HashSet<string> _numbers;
        private readonly string _all;

        /// <param name="texts">What people said and wrote, and their names.</param>
        public Ground(IEnumerable<string> texts)
        {
            var said = texts.ToList();
            _all = $" {string.Join(" ", said.Select(Plain))} ";
            _words = [.. _all.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
            _numbers = [.. said.SelectMany(ValuesOf)];
        }

        /// <summary>Whether these words were said, one after another.</summary>
        public bool Has(string words) => Plain(words) is { Length: > 0 } plain && _all.Contains($" {plain} ", StringComparison.Ordinal);

        /// <summary>Whether a number of this value was said, however it is written: "1,200" is "1200", and "12.00" is "12" and never "1200".</summary>
        public bool HasNumber(string number) => _numbers.Contains(Value(number));

        /// <summary>Whether a word was said in this form or in one with another ending.</summary>
        public bool HasWord(string word)
        {
            var plain = Plain(word);
            return _words.Contains(plain) || _words.Any(w => IsSame(Shared(w, plain), Math.Min(w.Length, plain.Length)));

            // "Mondays" is Monday and "Helsingissä" is Helsinki, but Martha is not Martin
            static bool IsSame(int shared, int shorter) => (shared >= 4 && shared >= shorter - 1) || (shared >= 6 && shared >= shorter - 2);
        }

        /// <summary>The share of these words that were said.</summary>
        public double Share(string words)
        {
            var all = Plain(words).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return all.Length == 0 ? 0 : all.Count(_words.Contains) / (double)all.Length;
        }

        private static int Shared(string a, string b) => a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
    }

    /// <summary>Lower case letters and digits with one space between words.</summary>
    public static string Plain(string text) => NotWord().Replace(Marks().Replace(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), ""), " ").Trim();

    /// <summary>The words with a gap in place of each number and each name that nobody said.</summary>
    /// <param name="hasNames">False in a language that writes other words than names with a capital letter.</param>
    public static string Check(string text, Ground ground, IReadOnlyCollection<Fact> facts, bool hasNames = true)
    {
        var known = facts.Where(f => ground.Has(f.Said)).Select(f => Plain(f.Written)).Where(w => w.Length > 0).ToHashSet();
        text = Outside(text, part => Number().Replace(part, m => ground.HasNumber(m.Value) || IsListNumber(part, m) || IsKnown(m.Value) ? m.Value : AskNumber));
        return hasNames ? Outside(text, part => Name().Replace(part, m => IsFirstWord(part, m.Index) || IsShortForm(m.Value) || ground.HasWord(m.Value) || IsKnown(m.Value) ? m.Value : AskName)) : text;

        bool IsKnown(string written) => Plain(written) is var plain && known.Any(k => $" {k} ".Contains($" {plain} ", StringComparison.Ordinal));
    }

    /// <summary>Changes the text outside the brackets. What is inside them is a question already.</summary>
    private static string Outside(string text, Func<string, string> change)
    {
        var parts = new StringBuilder();
        var from = 0;

        foreach (Match gap in Gaps.Pattern().Matches(text))
        {
            parts.Append(change(text[from..gap.Index])).Append(gap.Value);
            from = gap.Index + gap.Length;
        }

        return parts.Append(change(text[from..])).ToString();
    }

    /// <summary>The numbers in a text as digits only. "1,200" counts as 1200, "9:30" also as 9 and as 30, and "twenty" as 20.</summary>
    public static IEnumerable<string> NumbersOf(string text) =>
        Number().Matches(text).Concat(DigitsOnly().Matches(text)).Select(m => Digits(m.Value)).Concat(SpokenNumbers.In(Plain(text)).Select(n => $"{n}"));

    /// <summary>The value of each number in a text. A time also counts as its hours and its minutes, and the parts of "1 200" by themselves, but "1.5" is never 1 or 5.</summary>
    public static IEnumerable<string> ValuesOf(string text) =>
        Number().Matches(text).SelectMany(m => IsDecimal(m.Value) ? [Value(m.Value)] : DigitsOnly().Matches(m.Value).Select(d => Digits(d.Value)).Prepend(Value(m.Value)))
            .Concat(SpokenNumbers.In(Plain(text)).Select(n => $"{n}"));

    /// <summary>A number as its value: the digits, and after a point the decimals without the zeros at their end. The last point, comma or colon with one or two digits after it is taken as the decimal point, and every other separator groups thousands.</summary>
    public static string Value(string number)
    {
        var point = number.LastIndexOfAny(['.', ',', ':']);

        if (point < 0 || number.Length - point - 1 > 2)
        {
            return Digits(number);
        }

        var decimals = Digits(number[point..]).TrimEnd('0');
        return decimals.Length == 0 ? Digits(number[..point]) : $"{Digits(number[..point])}.{decimals}";
    }

    private static bool IsDecimal(string number) => number.LastIndexOfAny(['.', ',']) is var point && point >= 0 && number.Length - point - 1 <= 2 && point > number.LastIndexOf(':');

    public static string Digits(string number) => new([.. number.Where(char.IsDigit).Select(c => (char)('0' + (int)char.GetNumericValue(c)))]);

    /// <summary>The "1." that begins a line of a list says nothing about the world.</summary>
    private static bool IsListNumber(string text, Match number)
    {
        var line = text.LastIndexOf('\n', Math.Max(0, number.Index - 1)) + 1;
        return number.Length <= 2 && text[line..number.Index].Trim().Length == 0 && number.Index + number.Length < text.Length && text[number.Index + number.Length] is '.' or ')';
    }

    /// <summary>Such as VAT or PDF.</summary>
    private static bool IsShortForm(string word) => word.Length <= 5 && word.All(char.IsUpper);

    private static bool IsFirstWord(string text, int index)
    {
        var before = text[..index].TrimEnd(' ', '"', '“', '«', '(', '\'', '*');
        return before.Length == 0 || before[^1] is '.' or '!' or '?' or ':' or '\n' or '-' or '–' or '—' or '•' or '/' or ']' || text[before.Length..index].Contains('\n');
    }

    // The separators inside a number, as in "1,200.50", "9:30" and "1.5", belong to it
    [GeneratedRegex(@"\p{Nd}+(?:[.,:\u00a0' ]\p{Nd}{2,3}(?!\p{Nd}))*(?:[.,]\p{Nd}(?!\p{Nd}))?")]
    private static partial Regex Number();

    [GeneratedRegex(@"\p{Nd}+")]
    private static partial Regex DigitsOnly();

    [GeneratedRegex(@"(?<![\p{L}\p{N}'’])\p{Lu}[\p{L}\p{M}]+(?![\p{L}\p{N}])")]
    private static partial Regex Name();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NotWord();

    // An apostrophe inside a word, so that "it's" stays one word
    [GeneratedRegex(@"(?<=\p{L})['’](?=\p{L})|\p{Mn}")]
    private static partial Regex Marks();
}

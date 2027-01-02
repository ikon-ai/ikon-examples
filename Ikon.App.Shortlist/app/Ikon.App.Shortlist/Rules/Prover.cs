/// <summary>What a cell of the table says.</summary>
public enum State
{
    /// <summary>Nobody has looked for it in this offer yet.</summary>
    Pending,

    /// <summary>The offer states it, and the quoted words are in the offer.</summary>
    Stated,

    /// <summary>The model found nothing in the offer.</summary>
    NotStated,

    /// <summary>The model claimed something that the code could not find in the offer as claimed. It counts as not stated.</summary>
    NotProven,

    /// <summary>The number can be read in two ways and the offer does not settle which. It has no value until the buyer says which it is, and an offer with such a cell that is scored is not ranked until then.</summary>
    TwoReadings,

    /// <summary>The model found nothing in the parts of the offer that were read, and the rest has not been read yet. Nothing is said of the offer until it has.</summary>
    PartRead,
}

/// <summary>The words of an offer that a cell rests on.</summary>
/// <param name="Quote">The offer's own words, found by the code. Not the model's copy.</param>
/// <param name="Paragraph">The number of the paragraph, from 1, for an offer without pages.</param>
/// <param name="Spans">Where the words stand in the offer, for its owner's page to light them. A reader of a link gets none.</param>
/// <param name="Beside">A second quote that says how the offer's prices are to be read, or nothing.</param>
/// <param name="Sum">The arithmetic from the written amount to the comparable one, or nothing.</param>
/// <param name="Why">For a line that was not proven: what is wrong with it. Empty for a proven one.</param>
/// <param name="Claimed">For a line that was not proven: what the model claimed, which the page strikes out.</param>
public sealed record Evidence(string Quote, int Page, bool HasPages, int Paragraph, IReadOnlyList<Span> Spans, string Beside, IReadOnlyList<Span> BesideSpans, string Sum, string Why = "", string Claimed = "");

/// <summary>One cell: what one offer says about one requirement, as far as the code could prove it.</summary>
/// <param name="Shown">What the cell says: "52,340.00 EUR", "14 days", "Yes", "22 Feb 2027". Written by code from the offer's words.</param>
/// <param name="Value">What the scoring compares: the cost, the number, the day, or 1 for yes and 0 for no. Null unless the cell is stated.</param>
/// <param name="Claim">For a cell that is not proven: what the model claimed.</param>
/// <param name="Why">For a cell that is not proven: what is wrong.</param>
/// <param name="Caution">Something that the code noticed and a person should read.</param>
/// <param name="Readings">For a number with two readings: both, as the page offers them.</param>
/// <param name="Notes">What was assumed in working out the value, such as "VAT not stated".</param>
/// <param name="Unit">For a number: the unit it was read in, <see cref="Prover.Money"/> for an amount in a currency, or nothing. Numbers are compared only in the same unit.</param>
/// <param name="PickLine">For a cell with two readings: the line whose readings are shown, which is the line that the buyer's choice settles.</param>
/// <param name="IsPartRead">Only a part of the offer has been read for this requirement so far.</param>
public sealed record Cell(string Req, State State, string Shown = "", decimal? Value = null, string Claim = "", string Why = "", string Caution = "", IReadOnlyList<Evidence>? Evidence = null,
    IReadOnlyList<string>? Readings = null, IReadOnlyList<string>? Notes = null, string Unit = "", int PickLine = 0, bool IsPartRead = false)
{
    public IReadOnlyList<Evidence> Evidence { get; init; } = Evidence ?? [];
    public IReadOnlyList<string> Readings { get; init; } = Readings ?? [];
    public IReadOnlyList<string> Notes { get; init; } = Notes ?? [];

    /// <summary>The cell as a reader of a link gets it: the quoted words and where they stand by page, and no place in the offer's text. What the model claimed and could not prove is left out.</summary>
    public Cell ForReader() => this with
    {
        Claim = "",
        Evidence = [.. Evidence.Where(e => e.Why.Length == 0).Select(e => e with { Spans = [], BesideSpans = [] })],
    };
}

/// <summary>Proves what a model claims about an offer, or refuses it. A cell is filled only from words that stand in the offer, and a number only when it is the one that the model named:
/// the code never puts another number in its place.</summary>
public static partial class Prover
{
    public const int FewestWords = 2;
    public const int MostWords = 80;

    /// <summary>The most characters of a quote. Every pattern that reads quoted words runs on no more than this, so its work is bounded whatever the words are.</summary>
    public const int LongestQuote = 2000;

    /// <summary>The unit of a cell whose number is an amount in a currency.</summary>
    public const string Money = "money";

    /// <summary>A number with more readings than this is not asked about: it is not proven.</summary>
    public const int MostReadings = 6;

    [GeneratedRegex(@"\b(?:not|no|non|never|without|neither|nor|none|unavailable|excluded|excluding|except|cannot|unless)\b|n['\u2019]t\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Denial { get; }

    [GeneratedRegex(@"^(?:qty\.?|quantity|pcs\.?|pieces|units|no\. of units|number of units|number)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex QuantityHeading { get; }

    /// <summary>Which reading the buyer chose for a number with two.</summary>
    public static string PickKey(string requirement, int line) => string.Create(CultureInfo.InvariantCulture, $"{requirement}:{line}");

    /// <param name="claims">What the model said of this requirement in this offer. Empty when nobody has looked yet.</param>
    /// <param name="picks">For a number with two readings: which the buyer chose, by <see cref="PickKey"/>.</param>
    /// <param name="isPartRead">Parts of the offer have not been read for this requirement yet.</param>
    public static Cell Prove(Requirement requirement, Terms terms, IReadOnlyList<Claim> claims, Indexed offer, Writing writing, IReadOnlyDictionary<string, int>? picks = null, bool isPartRead = false)
    {
        Cell cell;

        try
        {
            cell = Proven(requirement, terms, claims, offer, writing, picks);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Words that are built to keep a pattern busy, a figure too large to count with, or a claim of a shape that nobody foresaw prove nothing. Whatever went wrong is this one cell's:
            // the rest of the table is not held up, and the person's comparison can still be read
            cell = new Cell(requirement.Id, State.NotProven, Why: "The quoted words could not be checked: they hold a figure that the code can't count with.");
        }

        if (!isPartRead || cell.State == State.Pending)
        {
            return cell;
        }

        // "Not stated" is said only of an offer that was read to its end
        return cell.State == State.NotStated
            ? cell with { State = State.PartRead, IsPartRead = true }
            : cell with { IsPartRead = true, Notes = [.. cell.Notes, requirement.Kind == Kind.Price ? PartPrice : PartRead] };
    }

    public const string PartRead = "Only a part of this offer has been read so far. Press Compare to read the rest.";
    private const string PartPrice = "Only a part of this offer has been read so far, so a fee in the rest is not in this sum. It is not ranked until the rest is read. Press Compare.";

    private static Cell Proven(Requirement requirement, Terms terms, IReadOnlyList<Claim> claims, Indexed offer, Writing writing, IReadOnlyDictionary<string, int>? picks)
    {
        if (claims.Count == 0)
        {
            return new Cell(requirement.Id, State.Pending);
        }

        List<Claim> said = [.. claims.Where(c => !c.IsNone)];

        if (said.Count == 0)
        {
            return new Cell(requirement.Id, State.NotStated);
        }

        if (requirement.Kind == Kind.Price)
        {
            return Price(requirement, terms, said, offer, writing, picks);
        }

        // Of several claims the first that holds is taken. When none holds, the first is shown as not proven
        Cell? first = null;

        foreach (var claim in said.Where(c => c.Answer is not (Claim.Cut or Claim.Broken)).DistinctBy(c => (Quotes.Bare(c.Quote), c.Value)))
        {
            var cell = requirement.Kind switch
            {
                Kind.YesNo => YesNo(requirement, claim, offer),
                Kind.Date => Date(requirement, claim, offer, writing, picks),
                _ => Counted(requirement, terms, claim, offer, writing, picks),
            };

            if (cell.State is State.Stated or State.TwoReadings)
            {
                return cell;
            }

            first ??= cell;
        }

        return first ?? new Cell(requirement.Id, State.NotProven, Why: Unreadable);
    }

    private const string Unreadable = "The AI's answer for this could not be read whole, so nothing of it is proven. Press Compare again after changing the requirement, or read the offer.";

    /// <param name="Skip">How many characters at the beginning of the words are the number of a clause, which is no figure of theirs.</param>
    /// <param name="Heading">The second quote, and the whole of its row when it is part of the heading row of a table: then each cell of a row under it is read under its own heading.</param>
    private sealed record Quoted(string Text, Evidence Evidence, Found Found, int Skip, string Heading);

    /// <summary>The quote as it stands in the offer, or why it does not count.</summary>
    private static (Quoted? Found, string Why) Find(string quote, Indexed offer, string beside = "")
    {
        var words = Quotes.Words(Quotes.Bare(quote));

        if (words is < FewestWords or > MostWords || quote.Length > LongestQuote)
        {
            return (null, words == 0 ? "The AI gave no quote." : "The quote is too short or too long to prove anything.");
        }

        if (offer.Find(quote) is not { } found)
        {
            return (null, "The quoted words are not in the offer word for word.");
        }

        // A line for each paragraph that the quote runs over: a gap would let the last figure of one row and the first of the next read as one number
        var text = Words(offer.Doc, found.Spans);

        if (text.Length > LongestQuote)
        {
            return (null, "The quote is too short or too long to prove anything.");
        }

        var second = beside.Length is > 0 and <= LongestQuote && Quotes.Words(Quotes.Bare(beside)) is >= FewestWords and <= MostWords ? offer.Find(beside) : null;
        var besideText = second == null ? "" : Words(offer.Doc, second.Spans);
        var skip = found.Spans[0].Start == 0 && offer.Clauses.TryGetValue(found.Spans[0].Block, out var clause) ? clause : 0;
        besideText = besideText.Length > LongestQuote ? "" : besideText;
        var heading = second is { Spans: [var only] } && offer.Doc.Blocks[only.Block].Text is { Length: <= LongestQuote } row && row.Contains(" | ", StringComparison.Ordinal) ? row : besideText;
        return (new Quoted(text, new Evidence(text, found.Page, offer.Doc.Pages > 1, found.Spans[0].Block + 1, found.Spans, besideText, second?.Spans ?? [], ""), found, skip, heading), "");
    }

    private static string Words(Doc doc, IEnumerable<Span> spans) => string.Join("\n", spans.Select(s => doc.Blocks[s.Block].Text[s.Start..s.End]));

    /// <summary>Where a character of the quoted words stands in the offer: its paragraph and its place there. The same number quoted twice has the same place.</summary>
    private static (int Block, int At) Place(Quoted words, int at)
    {
        foreach (var span in words.Found.Spans)
        {
            if (at <= span.End - span.Start)
            {
                return (span.Block, span.Start + at);
            }

            at -= span.End - span.Start + 1;
        }

        return (words.Found.Spans[^1].Block, words.Found.Spans[^1].End);
    }

    private static Cell Refused(Requirement requirement, string claim, string why, Evidence? evidence = null) =>
        new(requirement.Id, State.NotProven, Claim: Stored.Cut(claim, 80), Why: why, Evidence: evidence == null ? [] : [evidence with { Why = why, Claimed = Stored.Cut(claim, 80) }]);

    /// <summary>A quote that is not in the offer, as the page shows it struck out beside what the model claimed: the model's own words, which its owner may read and a reader of a link never gets.</summary>
    private static Evidence NotFound(string quote) => new(Stored.Cut(Quotes.Bare(quote), 200), 0, false, 0, [], "", [], "");

    private static Cell Unfound(Requirement requirement, string claim, string quote, Indexed offer) =>
        Refused(requirement, claim, Find(quote, offer).Why, Quotes.Bare(quote).Length > 0 ? NotFound(quote) : null);

    private static Cell YesNo(Requirement requirement, Claim claim, Indexed offer)
    {
        if (claim.Answer is not ("yes" or "no"))
        {
            return Refused(requirement, claim.Answer, "The AI did not answer yes or no.");
        }

        var isYes = claim.Answer == "yes";

        if (Find(claim.Quote, offer) is not ({ } words, _))
        {
            return Unfound(requirement, isYes ? "Yes" : "No", claim.Quote, offer);
        }

        // The code can't tell whether the words mean yes. It can tell when they deny something and the answer is yes, or the other way round
        var denies = Denial.IsMatch(words.Text);
        var caution = isYes && denies ? "The quoted words have a \u201Cnot\u201D or \u201Cwithout\u201D in them. Read them." : !isYes && !denies ? "The quoted words do not clearly say no. Read them." : "";
        return new Cell(requirement.Id, State.Stated, isYes ? "Yes" : "No", isYes ? 1m : 0m, Caution: caution, Evidence: [words.Evidence]);
    }

    /// <summary>The currency of a number: the one beside it, where a "$" without a country is the one kind of dollar that the offer names, or the US dollar when it names none.</summary>
    /// <returns>Null when no currency stands beside the number, and <see cref="Numbers.NoCurrency"/> for one that the code does not know.</returns>
    private static string? CurrencyOf(string? beside, Writing writing) => beside == Numbers.AnyDollar ? writing.Dollar ?? "USD" : beside;

    private sealed record Option(decimal Value, string Shown, string Sum, string Unit);

    /// <summary>A number of the quoted words in what the requirement counts: its unit, a currency, or as it stands with the unit that the offer gives it. Null when it does not fit.</summary>
    private static Option? Measure(Requirement requirement, Terms terms, string text, Number number, decimal reading, Writing writing)
    {
        var asked = Numbers.CurrencyOf(requirement.Unit);
        var beside = CurrencyOf(Numbers.CurrencyAt(text, number), writing);

        if (asked != null || (requirement.Unit.Length == 0 && beside != null))
        {
            // An amount is compared in one currency: the requirement's, or the buyer's when the requirement names none
            var (from, to) = (beside ?? CurrencyOf(Numbers.CurrencyIn(text), writing), asked ?? terms.Currency);

            if (from == null || Rates.Convert(reading, from, to) is not { } converted)
            {
                return null;
            }

            return new Option(converted, Rates.Money(converted, to), from == to ? "" : $"{Rates.Written(reading, from)}{Rates.Steps(from, to)} ({Rates.Named}) = {Rates.Money(converted, to)}", Money);
        }

        if (Numbers.InUnit(text, number, reading, requirement.Unit) is not { } measured)
        {
            return null;
        }

        var unit = measured.Value == 1m && requirement.Unit.Length > 3 && requirement.Unit.EndsWith('s') ? requirement.Unit[..^1] : requirement.Unit;
        return new Option(measured.Value, string.Create(CultureInfo.InvariantCulture, $"{measured.Value:#,##0.##} {unit}").Trim(), measured.Sum, measured.Unit);
    }

    /// <summary>Why a number that the model named has more than one reading.</summary>
    private static string WhyTwo(string text, Number number) => number.Doubt switch
    {
        Doubt.Gap => $"\u201C{text[number.Start..number.End]}\u201D may be one number, or two numbers with a gap between them. The offer does not settle which.",
        _ when number.Pair >= 0 => "The quoted words give a range, not one number.",
        Doubt.Mark => $"\u201C{text[number.Start..number.End]}\u201D can be read in two ways, and the offer's other numbers do not settle which.",
        _ => "The AI's number stands more than once in the quoted words, with different meanings.",
    };

    private static Cell Counted(Requirement requirement, Terms terms, Claim claim, Indexed offer, Writing writing, IReadOnlyDictionary<string, int>? picks)
    {
        var claimed = $"{claim.Value} {requirement.Unit}".Trim();

        if (Find(claim.Quote, offer) is not ({ } words, _))
        {
            return Unfound(requirement, claimed, claim.Quote, offer);
        }

        // The number is the offer's own, and it is the one that the model named. When the model's number is not in the quoted words (it converted, or worked something out), nothing is proven
        var all = Numbers.In(words.Text, writing);
        List<Number> numbers = [.. all.Where(n => n.Start >= words.Skip)];
        var named = Numbers.Named(numbers, claim.Value, writing);

        if (named.Count == 0)
        {
            return Refused(requirement, claimed, "The number is not in the quoted words as the AI gave it. A part of a longer number does not count, and the code does not put another number in its place.", words.Evidence);
        }

        // Every value that the named number can have: its readings, both ends of a range, and each place where it stands
        var options = new List<Option>();

        foreach (var number in named.SelectMany(n => n.Pair >= 0 ? new[] { n, all[n.Pair] } : [n]).Distinct())
        {
            // "10-12 days": the unit of a range stands after its second end, and is the first end's too
            var place = number.Pair > all.ToList().IndexOf(number) ? all[number.Pair] : number;

            foreach (var reading in number.Readings)
            {
                if (Measure(requirement, terms, words.Text, place, reading, writing) is { } option && options.All(o => o.Value != option.Value))
                {
                    options.Add(option);
                }
            }
        }

        if (options.Count == 0)
        {
            return Refused(requirement, claimed, named.All(n => n.Readings.Count == 0) ? $"\u201C{words.Text[named[0].Start..named[0].End]}\u201D can't be read as one number."
                : requirement.Unit.Length == 0 ? "The quoted words name a currency for the number that the code can't convert."
                : $"The quoted words do not give the number in {requirement.Unit}, or in a unit that converts to it.", words.Evidence);
        }

        var chosen = 0;

        if (options.Count > 1)
        {
            if (options.Count > MostReadings)
            {
                return Refused(requirement, claimed, "The number can be read in too many ways to choose from.", words.Evidence);
            }

            if (picks == null || !picks.TryGetValue(PickKey(requirement.Id, 0), out chosen) || chosen < 0 || chosen >= options.Count)
            {
                return new Cell(requirement.Id, State.TwoReadings, Evidence: [words.Evidence with { Why = WhyTwo(words.Text, named[0]) }], Readings: [.. options.Select(o => o.Shown)], Why: WhyTwo(words.Text, named[0]));
            }
        }

        var taken = options[chosen];
        // "Thirty (30) days" is one number said twice
        var others = numbers.Where(n => n.Readings.Count > 0).Select(n => Measure(requirement, terms, words.Text, n, n.Readings[0], writing)?.Value).Where(v => v != null).Distinct().Count();
        return new Cell(requirement.Id, State.Stated, taken.Shown, taken.Value, Caution: others > 1 ? Several(others) : "", Evidence: [words.Evidence with { Sum = taken.Sum }],
            Notes: options.Count > 1 ? ["You chose this reading of the number."] : [], Unit: taken.Unit);
    }

    private static Cell Date(Requirement requirement, Claim claim, Indexed offer, Writing writing, IReadOnlyDictionary<string, int>? picks)
    {
        if (Find(claim.Quote, offer) is not ({ } words, _))
        {
            return Unfound(requirement, claim.Value, claim.Quote, offer);
        }

        // A date may run over the end of a line of the offer: "on 22" and "February 2027". The places stay the same
        var text = words.Text.Replace('\n', ' ');

        // The date must stand in the quoted words, whole
        var (plain, wanted) = (Plain.Of(text), Plain.Of(claim.Value).Text);
        var at = wanted.Length == 0 ? -1 : plain.Text.IndexOf(wanted, StringComparison.Ordinal);

        // "2 March 2027" stands inside "12 March 2027" too. The place where it stands whole is the one that counts
        while (at >= 0 && (Figures.Splits(text, plain.From[at]) || Figures.Splits(text, plain.From[at + wanted.Length - 1] + 1)))
        {
            at = plain.Text.IndexOf(wanted, at + 1, StringComparison.Ordinal);
        }

        if (at < 0)
        {
            return Refused(requirement, claim.Value, "The date is not in the quoted words as the AI gave it.", words.Evidence);
        }

        var days = Figures.Of(text[plain.From[at]..(plain.From[at + wanted.Length - 1] + 1)], isQuote: true).Days;
        var dates = new List<DateOnly>();

        foreach (var (day, month, year) in days.Count == 1 ? days[0].Readings : [])
        {
            if (day > 0 && month is >= 1 and <= 12 && year is >= 1990 and <= 2100 && day <= DateTime.DaysInMonth(year, month) && !dates.Contains(new DateOnly(year, month, day)))
            {
                dates.Add(new DateOnly(year, month, day));
            }
        }

        static string Shown(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

        if (dates.Count == 0)
        {
            return Refused(requirement, claim.Value, "The quoted words do not give a whole date: a day, a month and a year.", words.Evidence);
        }

        var notes = new List<string>();
        var chosen = 0;

        if (dates.Count > 1)
        {
            // "01.03.2027": the day stands first in the first reading. The offer's other dates settle it when one of them can only be read one way ("22.02.2027")
            if (writing.IsDayFirst is { } isDayFirst && days[0].Written is var (first, _, _))
            {
                chosen = dates.FindIndex(d => (d.Day == first) == isDayFirst);
                notes.Add(isDayFirst ? "The offer's other dates show that it writes the day first." : "The offer's other dates show that it writes the month first.");
            }
            else if (picks != null && picks.TryGetValue(PickKey(requirement.Id, 0), out var pick) && pick >= 0 && pick < dates.Count)
            {
                chosen = pick;
                notes.Add("You chose this reading of the date.");
            }
            else
            {
                chosen = -1;
            }

            if (chosen < 0)
            {
                var why = $"\u201C{claim.Value}\u201D can be read day first or month first, and the offer's other dates do not settle which.";
                return new Cell(requirement.Id, State.TwoReadings, Evidence: [words.Evidence with { Why = why }], Readings: [.. dates.Select(Shown)], Why: why);
            }
        }

        // A sentence with two dates: the code read the one that the model named, and can't tell whether it is the one asked for
        var whole = Figures.Of(text, isQuote: true).Days.Count(d => d.Readings.Any(r => r.Day > 0 && r.Year > 0));
        var caution = whole > 1 ? $"The quoted words have {whole} dates. The code read the one the AI named and can't tell whether it is the one asked for. Read the words." : "";
        return new Cell(requirement.Id, State.Stated, Shown(dates[chosen]), dates[chosen].DayNumber, Caution: caution, Evidence: [words.Evidence], Notes: notes);
    }

    /// <summary>What a row of a table says about the amount in it.</summary>
    /// <param name="Quantity">The row's own quantity, when the row proves it: its "Quantity" column, or the number with which the row's own product adds up.</param>
    /// <param name="IsTotal">The amount is the row's total: quantity times unit price gives it.</param>
    /// <param name="Maybe">A whole number in the row that may be its quantity, when nothing proves it.</param>
    /// <param name="Heading">The heading of the amount's own column, or nothing.</param>
    private sealed record Row(decimal? Quantity, bool IsTotal, decimal? Maybe, string Heading);

    private static Row RowOf(string text, string heading, IReadOnlyList<Number> numbers, Number amount, decimal reading)
    {
        static bool IsCount(string text, Number n) =>
            !n.IsWord && n.Readings is [var only] && only == decimal.Truncate(only) && only is >= 1m and <= Terms.MostQuantity && Numbers.CurrencyAt(text, n) == null && Numbers.InUnit(text, n, only, "")!.Unit.Length == 0;

        List<Number> others = [.. numbers.Where(n => n != amount && n.Readings.Count == 1)];
        List<Number> counts = [.. others.Where(n => IsCount(text, n))];
        var own = "";

        // A row with bars under a heading with as many: each cell is read under its own heading
        if (text.Contains(" | ", StringComparison.Ordinal) && heading.Split(" | ") is { Length: > 1 } heads && text.Split(" | ") is var cells && cells.Length == heads.Length)
        {
            var starts = new int[cells.Length];

            for (var i = 1; i < cells.Length; i++)
            {
                starts[i] = starts[i - 1] + cells[i - 1].Length + 3;
            }

            int CellOf(Number n) => Array.FindLastIndex(starts, s => s <= n.Start);
            own = heads[CellOf(amount)].Trim();

            if (Array.FindIndex(heads, h => QuantityHeading.IsMatch(h.Trim())) is >= 0 and var column && counts.Where(n => CellOf(n) == column).ToList() is [var quantity])
            {
                var isTotal = others.Any(u => u != quantity && Rates.Round(quantity.Readings[0] * u.Readings[0]) == reading && CellOf(u) < CellOf(amount));
                return new Row(quantity.Readings[0], isTotal, null, own);
            }
        }

        // Quantity times unit price is the total: a row that adds up says which of its figures is which
        foreach (var quantity in counts)
        {
            if (others.Any(t => t != quantity && t.Readings[0] != reading && Rates.Round(quantity.Readings[0] * reading) == t.Readings[0]))
            {
                return new Row(quantity.Readings[0], false, null, own);
            }

            if (others.Any(u => u != quantity && Rates.Round(quantity.Readings[0] * u.Readings[0]) == reading && (quantity.Readings[0] != 1m || u.Start < amount.Start)))
            {
                return new Row(quantity.Readings[0], true, null, own);
            }
        }

        // A whole number that fills a cell by itself may be the row's quantity. "Level 7" is a name
        var alone = counts.Where(n => text.Split(" | ").Any(cell => cell.Trim() == text[n.Start..n.End])).ToList();
        return new Row(null, false, text.Contains(" | ", StringComparison.Ordinal) && alone is [var maybe] ? maybe.Readings[0] : null, own);
    }

    private sealed record Way(decimal Cost, string Sum, string Label);

    private static Cell Price(Requirement requirement, Terms terms, IReadOnlyList<Claim> claims, Indexed offer, Writing writing, IReadOnlyDictionary<string, int>? picks)
    {
        var (lines, total, notes, cautions) = (new List<Evidence>(), 0m, new List<string>(), new List<string>());
        var (isRefused, twoWays) = (false, (Line: -1, Readings: (IReadOnlyList<string>)[], Why: ""));
        var used = new Dictionary<(int, int), decimal?>();
        var counted = new List<(decimal Amount, string Currency, string Quote, (int, int) Place)>();

        for (var i = 0; i < claims.Count; i++)
        {
            var claim = claims[i];
            var isAgain = false;

            void Refuse(Evidence evidence, string why)
            {
                // A second quote of an amount that is already counted adds nothing and takes nothing away
                if (isAgain)
                {
                    return;
                }

                isRefused = true;
                lines.Add(evidence with { Why = why, Claimed = Stored.Cut(claim.Value.Length > 0 ? claim.Value : "?", 40) });
            }

            if (claim.Answer is Claim.Cut or Claim.Broken)
            {
                Refuse(NotFound(claim.Quote), claim.Answer == Claim.Cut ? $"The AI wrote more findings than are read ({Draft.MostClaims}), and amounts of this price were among those left out." : "The AI wrote a block without its answer line, so the amount in it was not read.");
                continue;
            }

            if (Find(claim.Quote, offer, claim.Beside) is not ({ } words, _))
            {
                Refuse(NotFound(claim.Quote), Find(claim.Quote, offer).Why);
                continue;
            }

            // The amount is the offer's own, and it is the one that the model named. When the model's is not in the quoted words (it multiplied or added), nothing is put in its place
            var all = Numbers.In(words.Text, writing);
            List<Number> numbers = [.. all.Where(n => n.Start >= words.Skip)];
            var named = Numbers.Named(numbers, claim.Value, writing);

            if (named.Count == 0)
            {
                Refuse(words.Evidence, "The amount is not in the quoted words as the AI gave it. A part of a longer number does not count, and the code does not put another amount in its place.");
                continue;
            }

            // Each place where an amount stands is counted once. Two blocks that name the same place are one amount, and two equal amounts in one sentence are two
            var number = named.FirstOrDefault(n => !used.ContainsKey(Place(words, n.Start))) ?? named[0];
            var place = Place(words, number.Start);
            isAgain = used.ContainsKey(place);

            if (isAgain)
            {
                Note(Twice);
            }

            if (number.Readings.Count == 0)
            {
                Refuse(words.Evidence, $"\u201C{words.Text[number.Start..number.End]}\u201D can't be read as one amount.");
                continue;
            }

            if (number.IsLoose)
            {
                Refuse(words.Evidence, "The quoted words give a \u201Cfrom\u201D, \u201Cup to\u201D or \u201Cabout\u201D price, not one amount.");
                continue;
            }

            var row = RowOf(words.Text, words.Heading, numbers, number, number.Readings[0]);
            var beside = Numbers.CurrencyAt(words.Text, number);

            // The currency stands beside the amount, or is the only one that the quoted words, the column's heading or the second quote name
            if (CurrencyOf(beside ?? Numbers.CurrencyIn(words.Text) ?? Numbers.CurrencyIn(row.Heading) ?? Numbers.CurrencyIn(words.Evidence.Beside), writing) is not { } currency)
            {
                Refuse(words.Evidence, "The quoted words name no currency for the amount.");
                continue;
            }

            if (currency == Numbers.NoCurrency)
            {
                Refuse(words.Evidence, "The currency sign has letters before it that the code does not know, so the amount can't be converted.");
                continue;
            }

            // A cell under a heading of its own is read with that heading, not with the headings of the other columns. What the second quote says about VAT holds for the whole row
            var reading = row.Heading.Length > 0 ? Prices.Read(words.Text, row.Heading, requirement.Text) : Prices.Read(words.Text, words.Evidence.Beside, requirement.Text);

            if (row.Heading.Length > 0 && reading.Vat == Vat.NotStated && Prices.Read("", words.Evidence.Beside) is { Vat: not Vat.NotStated } whole)
            {
                reading = reading with { Vat = whole.Vat, VatPercent = whole.VatPercent, Why = reading.Why ?? whole.Why };
            }

            // A row that adds up says what its figures are, whatever the words beside it say
            reading = row is { Quantity: not null, IsTotal: true } ? reading with { Basis = Basis.Total } : row.Quantity != null ? reading with { Basis = Basis.Unit } : reading;

            if (reading.Why != null)
            {
                Refuse(words.Evidence, reading.Why);
                continue;
            }

            if (Mismatch(claim, reading) is { } mismatch)
            {
                Refuse(words.Evidence, mismatch);
                continue;
            }

            // Money for everything has no thousandths, so "45.960" in total is forty-five thousand, whatever the offer's other numbers say. A price for one unit can have them
            List<decimal> amounts = reading.Basis == Basis.Total && number.Thousands is { } thousands ? [thousands] : [.. number.Readings];

            if (number.Pair >= 0)
            {
                amounts.AddRange(all[number.Pair].Readings.Where(r => !amounts.Contains(r)));
            }

            // A row's own quantity is used when the row proves it. A whole number in a row that may be its quantity is offered beside the buyer's units
            List<decimal?> quantities = reading.Basis != Basis.Unit ? [null] : row.Quantity != null ? [row.Quantity] : row.Maybe is { } maybe && maybe != terms.Quantity ? [maybe, null] : [null];

            // An amount under the word "discount" may be taken off or may be the price after it. The code can't tell, so it offers both
            var isDiscount = Prices.SpeaksOfDiscount(words.Text) && amounts.All(a => a > 0m);
            decimal[] signs = isDiscount ? [-1m, 1m] : [1m];
            var ways = new List<Way>();
            string? failed = null;

            foreach (var amount in amounts)
            {
                foreach (var quantity in quantities)
                {
                    foreach (var sign in signs)
                    {
                        var (cost, sum) = Prices.Cost(new PriceLine(amount * sign, currency, reading.Basis, reading.Period, reading.Vat, reading.VatPercent, quantity), terms);

                        if (cost is not { } known)
                        {
                            failed ??= sum;
                        }
                        else if (ways.All(w => w.Cost != known))
                        {
                            var label = $"{Rates.Written(amount, currency)}{(quantities.Count < 2 ? "" : quantity is { } q ? string.Create(CultureInfo.InvariantCulture, $" × {q:0.####}, the row's own number") : $" × {terms.Quantity}, your units")}{(isDiscount ? sign < 0m ? ", taken off" : ", added" : "")}";
                            ways.Add(new Way(known, sum, label));
                        }
                    }
                }
            }

            if (failed != null || ways.Count > MostReadings)
            {
                Refuse(words.Evidence, failed ?? "The amount can be read in too many ways to choose from.");
                continue;
            }

            var chosen = 0;

            if (ways.Count > 1)
            {
                if (picks == null || !picks.TryGetValue(PickKey(requirement.Id, i), out chosen) || chosen < 0 || chosen >= ways.Count)
                {
                    var why = isDiscount && amounts.Count == 1 && quantities.Count == 1 ? "The quoted words speak of a discount. The code can't tell whether this amount is taken off the price or is the price after the discount."
                        : quantities.Count > 1 && amounts.Count == 1 ? "The row has a number that may be its own quantity. The code can't tell whether the price is for that many or for your units."
                        : WhyTwo(words.Text, number);

                    // The first line that is not settled is the one that the page asks about
                    if (isAgain)
                    {
                        continue;
                    }

                    if (twoWays.Line < 0)
                    {
                        twoWays = (i, [.. ways.Select(w => w.Label)], why);
                    }

                    used[place] = null;
                    lines.Add(words.Evidence with { Why = why });
                    continue;
                }

                Note("You chose the reading of an amount.");
            }

            var way = ways[chosen];

            if (isAgain)
            {
                // The same amount under other words that give another sum: the code can't tell which words are the right ones for it
                if (used[place] is { } first && first != way.Cost)
                {
                    Caution("The AI quoted one amount twice, with words that give different sums. The code counted the first. Read both quotes.");
                }

                continue;
            }

            used[place] = way.Cost;

            if (reading.Vat == Vat.NotStated)
            {
                Note(NoVat);
            }

            if (beside == Numbers.AnyDollar && writing.Dollar == null)
            {
                Note("A \u201C$\u201D without a country is read as US dollars.");
            }

            if (way.Cost < 0m)
            {
                Caution("An amount was taken off the price as a discount. Read the words.");
            }

            if (row.Quantity is { } own && reading.Basis == Basis.Unit && own != terms.Quantity)
            {
                Caution(string.Create(CultureInfo.InvariantCulture, $"A row of the offer is for {own:0.####}, and you count {terms.Quantity} units. The code used the row's own quantity. Read the row."));
            }

            if (reading.Period != Period.Once && Prices.IsForPartOfTerm(words.Text))
            {
                Caution("The quoted words say that a fee is not paid in every period (\u201Cfirst year\u201D, \u201Cfrom the second\u201D, \u201Cfree\u201D). The code counted it for the whole term. Read the words.");
            }

            // A row of a table has a figure for each column. Unless the row itself proves which is which, the code can't tell which column is asked for
            var could = beside != null ? numbers.Count(n => Numbers.CurrencyAt(words.Text, n) != null) : numbers.Count(n => !n.IsWord && n != number && n.Readings.Count > 0) + 1;

            if (could > 1 && row.Quantity == null)
            {
                Caution(Several(could));
            }

            total += way.Cost;
            counted.Add((amounts[0], currency, Plain.Of(words.Text).Text, place));
            lines.Add(words.Evidence with { Sum = way.Sum });

            void Note(string note)
            {
                if (!notes.Contains(note))
                {
                    notes.Add(note);
                }
            }

            void Caution(string caution)
            {
                if (!cautions.Contains(caution))
                {
                    cautions.Add(caution);
                }
            }
        }

        // One line that does not hold makes the whole price unproven: a sum without it would be too low, and the offer would look cheaper than it is
        if (isRefused)
        {
            var bad = lines.First(l => l.Why.Length > 0 && l.Claimed.Length > 0);
            return new Cell(requirement.Id, State.NotProven, Claim: string.Join(" + ", claims.Select(c => c.Value).Where(v => v.Length > 0).Take(6)), Why: bad.Why, Evidence: lines);
        }

        if (twoWays.Line >= 0)
        {
            return new Cell(requirement.Id, State.TwoReadings, Evidence: lines, Readings: twoWays.Readings, Why: twoWays.Why, PickLine: twoWays.Line);
        }

        if (lines.Count == 0)
        {
            return new Cell(requirement.Id, State.NotProven, Why: Unreadable);
        }

        if (lines.Count > 1)
        {
            notes.Insert(0, $"{lines.Count} amounts added.");
        }

        // The same words with the same amount in two places of the offer, such as a table and the terms: both were added, and they may be one fee
        if (counted.GroupBy(c => (c.Amount, c.Currency, c.Quote)).Any(g => g.Select(c => c.Place).Distinct().Count() > 1))
        {
            cautions.Add("The same amount with the same words stands in two places of the offer, and both were added. They may be one fee. Read both.");
        }

        return new Cell(requirement.Id, State.Stated, Rates.Money(total, terms.Currency), total, Caution: string.Join(" ", cautions), Evidence: lines, Notes: notes);
    }

    private const string Twice = "The AI quoted the same amount twice. It is counted once.";

    // A row of a table has a figure for each column. The code finds the figure in the row. It can't tell which column the requirement asks about
    private static string Several(int count) => $"The quoted words have {count} numbers that could be meant. The code can't tell which column is asked for. Read the row.";

    private const string NoVat = "The quoted words do not say whether VAT is in an amount. It is taken as written.";

    /// <summary>A label of the model that the quoted words do not carry, in words for the page. Null when every label that the model gave is what the code reads.</summary>
    private static string? Mismatch(Claim claim, Reading reading)
    {
        var basis = claim.Basis is "unit" ? Basis.Unit : claim.Basis is "total" ? Basis.Total : (Basis?)null;
        var period = claim.Period switch { "year" => Period.Year, "halfyear" or "half-year" or "half year" => Period.HalfYear, "quarter" => Period.Quarter, "month" => Period.Month, "week" => Period.Week, "once" => Period.Once, _ => (Period?)null };
        var vat = claim.Vat switch { "excl" => Vat.Excluded, "incl" => Vat.Included, "none" => Vat.NotStated, _ => (Vat?)null };

        return basis is { } b && b != reading.Basis ? (b == Basis.Unit ? "The AI read this as a price for one unit, and the quoted words do not say so." : "The AI read this as a price for everything, and the quoted words say it is for one unit.")
            : period is { } p && p != reading.Period ? (reading.Period == Period.Once ? "The AI read this as paid again and again, and the quoted words do not say so." : "The AI read this as paid another number of times than the quoted words say.")
            : vat is { } v && v != reading.Vat ? "The AI and the quoted words do not agree on whether VAT is in this amount."
            : null;
    }

    /// <summary>The key of the reading that a pick settles, for the page's buttons: the line of a price, or 0.</summary>
    public static int LineOfTwoReadings(Cell cell) => cell.PickLine;
}

/// <summary>A company rule that a receipt breaks.</summary>
/// <param name="Rule">The rule's short name: "limit", "old", "alcohol", "weekend", "vat-number" or "duplicate".</param>
/// <param name="Says">The rule in one plain line, with this receipt's numbers.</param>
/// <param name="Key">The figure it is about, where there is one (<see cref="Keys"/>).</param>
public sealed record Breach(string Rule, string Says, string? Key = null);

/// <summary>A receipt that was there before the one being checked.</summary>
/// <param name="Print">Its <see cref="Policy.Print"/>.</param>
/// <param name="IsEarlierReport">It is in another, earlier report of the same person.</param>
public sealed record Earlier(string Print, bool IsEarlierReport);

/// <summary>
/// The company's expense rules. This file is meant to be edited: change a number, drop a rule from <see cref="Rules"/> or write one more.
/// A rule gets one receipt's figures and returns a breach or nothing. No model reads or applies these rules, and none can waive one.
/// </summary>
public static class Policy
{
    /// <summary>The most one receipt may come to in each category, in euros.</summary>
    public static readonly IReadOnlyDictionary<string, decimal> Limits = new Dictionary<string, decimal>(StringComparer.Ordinal)
    {
        [Categories.Meals] = 60m,
        [Categories.Lodging] = 400m,
        [Categories.Transport] = 300m,
        [Categories.Fuel] = 120m,
        [Categories.Office] = 100m,
        [Categories.Other] = 50m,
    };

    /// <summary>A receipt older than this many days is not paid without a word from the approver.</summary>
    public const int OldestDays = 90;

    /// <summary>From this many euros on, a receipt must show the seller's VAT number.</summary>
    public const decimal VatNumberFrom = 150m;

    /// <summary>Spending on a Saturday or Sunday is asked about, except where travel makes it ordinary.</summary>
    public static readonly IReadOnlyList<string> FineAtWeekends = [Categories.Lodging, Categories.Transport];

    /// <summary>
    /// Words that make a line alcohol whatever a model called it, compared without case. A model's own "alcohol" on a line counts too, and neither can take the other's away.
    /// "Ale" is not here: on a Finnish receipt it is a discount.
    /// </summary>
    public static readonly IReadOnlyList<string> AlcoholWords =
    [
        "wine", "beer", "lager", "cider", "vodka", "whisky", "whiskey", "gin", "rum", "cocktail", "champagne", "prosecco", "spirits", "liqueur",
        "vin", "viini", "olut", "wein", "bier", "vino", "cerveza", "bière",
    ];

    /// <summary>Endings that make a word alcohol: "punaviini", "rödvin", "Weißwein", "Weißbier".</summary>
    public static readonly IReadOnlyList<string> AlcoholEndings = ["viini", "vin", "wein", "bier", "olut"];

    /// <summary>Words and endings that count only on a receipt in one currency. "Öl" is beer in Swedish and oil in German.</summary>
    public static readonly IReadOnlyDictionary<string, string> AlcoholInCurrency = new Dictionary<string, string>(StringComparer.Ordinal) { ["öl"] = "SEK" };

    /// <summary>Words that are not alcohol although they end as it does.</summary>
    public static readonly IReadOnlyList<string> NotAlcohol = ["schwein"];

    /// <summary>Words that make a whole line something else, whatever stands beside them: wine vinegar is not wine.</summary>
    public static readonly IReadOnlyList<string> NotAlcoholLines = ["vinegar"];

    /// <summary>Every rule, in the order the page lists breaches.</summary>
    public static readonly IReadOnlyList<Func<Figures, Facts, Breach?>> Rules = [OverLimit, TooOld, Alcohol, Weekend, NoVatNumber, Duplicate];

    /// <summary>What a rule may know besides the receipt itself.</summary>
    /// <param name="InEuros">The receipt's total in euros, or null when it has no total or no rate.</param>
    /// <param name="Today">Today's date.</param>
    /// <param name="Before">The same person's receipts that were there before this one.</param>
    public sealed record Facts(decimal? InEuros, DateOnly Today, IReadOnlyList<Earlier> Before);

    public static IReadOnlyList<Breach> Check(Figures f, DateOnly today, IReadOnlyList<Earlier> before)
    {
        var facts = new Facts(f.Total is { } total ? Rates.ToEuro(total, f.Currency) : null, today, before);
        return [.. Rules.Select(rule => rule(f, facts)).OfType<Breach>()];
    }

    private static Breach? OverLimit(Figures f, Facts facts) =>
        facts.InEuros is { } euros && Limits.TryGetValue(f.Category, out var limit) && euros > limit
            ? new Breach("limit", $"{f.Category}: {Money.Show(euros)} EUR is over the limit of {Money.Show(limit)} EUR for one receipt.", Keys.Total)
            : null;

    private static Breach? TooOld(Figures f, Facts facts) =>
        f.Date is { } date && facts.Today.DayNumber - date.DayNumber > OldestDays
            ? new Breach("old", string.Create(CultureInfo.InvariantCulture, $"The receipt is {facts.Today.DayNumber - date.DayNumber} days old. The limit is {OldestDays} days."), Keys.Date)
            : null;

    private static Breach? Alcohol(Figures f, Facts facts)
    {
        var lines = f.Lines.Select((line, index) => (line, index)).Where(l => IsAlcohol(l.line, f.Currency)).ToList();

        if (lines.Count == 0)
        {
            return null;
        }

        var sum = lines.All(l => l.line.Amount != null) ? $", {Money.Show(lines.Sum(l => l.line.Amount!.Value), f.Currency)} {f.Currency}" : "";
        return new Breach("alcohol", string.Create(CultureInfo.InvariantCulture, $"Alcohol: {lines.Count} {(lines.Count == 1 ? "line" : "lines")}{sum}. It is in the total, and the approver decides."), Keys.LineAmount(lines[0].index));
    }

    /// <param name="currency">The receipt's currency, for the words that count in one currency only.</param>
    public static bool IsAlcohol(Line line, string currency)
    {
        if (line.IsAlcohol)
        {
            return true;
        }

        var words = Words(line.Text).ToList();

        if (words.Any(word => NotAlcoholLines.Contains(word, StringComparer.Ordinal)))
        {
            return false;
        }

        return words.Where(word => !NotAlcohol.Contains(word, StringComparer.Ordinal)).Any(word => AlcoholWords.Contains(word, StringComparer.Ordinal)
            || AlcoholEndings.Any(ending => word.EndsWith(ending, StringComparison.Ordinal))
            || AlcoholInCurrency.Any(only => only.Value == currency && word.EndsWith(only.Key, StringComparison.Ordinal)));
    }

    private static Breach? Weekend(Figures f, Facts facts) =>
        f.Date is { DayOfWeek: DayOfWeek.Saturday or DayOfWeek.Sunday } date && !FineAtWeekends.Contains(f.Category, StringComparer.Ordinal)
            ? new Breach("weekend", $"Bought on a {date.DayOfWeek}. The approver decides on weekend spending.", Keys.Date)
            : null;

    private static Breach? NoVatNumber(Figures f, Facts facts) =>
        facts.InEuros is { } euros && euros >= VatNumberFrom && f.VatNumber.Length == 0
            ? new Breach("vat-number", $"No seller's VAT number, which a receipt of {Money.Show(VatNumberFrom)} EUR or more must show.")
            : null;

    private static Breach? Duplicate(Figures f, Facts facts)
    {
        if (Print(f) is not { } print || facts.Before.FirstOrDefault(e => e.Print == print) is not { } twin)
        {
            return null;
        }

        return new Breach("duplicate", twin.IsEarlierReport ? "Same merchant, date and total as a receipt in an earlier report." : "Same merchant, date and total as another receipt in this report.", Keys.Total);
    }

    /// <summary>What makes two receipts the same purchase: the merchant's name without case, spaces or punctuation, the date, the currency and the total.</summary>
    /// <returns>Null when the receipt has no merchant, date or total, so that two unreadable receipts are not called duplicates.</returns>
    public static string? Print(Figures f)
    {
        var merchant = string.Concat(Words(f.Merchant));
        return merchant.Length == 0 || f.Date is not { } date || f.Total is not { } total ? null : $"{merchant}|{Dates.Plain(date)}|{f.Currency}|{Money.Plain(total, f.Currency)}";
    }

    private static IEnumerable<string> Words(string text) => new string([.. text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

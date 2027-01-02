/// <summary>Whether an amount is for one unit or for everything.</summary>
public enum Basis
{
    Total,
    Unit,
}

/// <summary>How often an amount is paid.</summary>
public enum Period
{
    Once,
    Year,
    HalfYear,
    Quarter,
    Month,
    Week,
}

/// <summary>What an offer says about VAT in an amount.</summary>
public enum Vat
{
    /// <summary>The words that were quoted do not say. The amount is taken as written, and the cell says so.</summary>
    NotStated,
    Excluded,
    Included,
}

/// <summary>What the words of an offer say about how to read an amount. Code finds these words. A model's label that the words do not carry is refused (Claims.cs).</summary>
/// <param name="VatPercent">The rate that the words name ("including VAT at 20%"), or null.</param>
/// <param name="Why">Why the words can't be read one way: two different periods, a "per" before a word that the code does not know, a VAT rate that it can't read. Null when they can.</param>
public sealed record Reading(Basis Basis, Period Period, Vat Vat, decimal? VatPercent, string? Why = null);

/// <summary>One amount of an offer, read and ready to be made comparable.</summary>
/// <param name="RowQuantity">For an amount for one unit in a row that has a quantity of its own: that quantity, which is used and not the buyer's.</param>
public sealed record PriceLine(decimal Amount, string Currency, Basis Basis, Period Period, Vat Vat, decimal? VatPercent, decimal? RowQuantity = null);

/// <summary>Makes the prices of different offers comparable: everything the buyer pays over the term, for the quantity, without VAT, in one currency. Every step is shown.</summary>
public static partial class Prices
{
    // The last guard only: every pattern here runs on quoted words, which Prover.LongestQuote bounds
    private const int PatternTime = 2000;
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // "Per year", "a year", "/year": said of the amount itself. These count before a word that says how it is billed
    [GeneratedRegex(@"\b(?:per|a|each|every)\s+(?:calendar\s+)?(?:year|annum)\b|\bper\s+12\s+months\b|\bp\.\s?a\.|/\s?(?:year|yr|annum|a)\b", Loose, PatternTime)]
    private static partial Regex PerYear { get; }

    [GeneratedRegex(@"\b(?:per|a|each|every)\s+(?:half[\s-]year|six\s+months|6\s+months)\b|\bhalf[\s-]yearly\b|\bsemi[\s-]?annual(?:ly)?\b|\btwice\s+(?:a|per)\s+year\b", Loose, PatternTime)]
    private static partial Regex HalfYearly { get; }

    [GeneratedRegex(@"\b(?:per|a|each|every)\s+(?:calendar\s+)?quarter\b|/\s?quarter\b", Loose, PatternTime)]
    private static partial Regex PerQuarter { get; }

    [GeneratedRegex(@"\b(?:per|a|each|every)\s+(?:calendar\s+)?month\b|\bp\.\s?m\.|/\s?(?:month|mo|mth)\b", Loose, PatternTime)]
    private static partial Regex PerMonth { get; }

    [GeneratedRegex(@"\b(?:per|a|each|every)\s+(?:calendar\s+)?week\b|/\s?(?:week|wk)\b", Loose, PatternTime)]
    private static partial Regex PerWeek { get; }

    // How an amount is billed: "billed annually", "monthly fee"
    [GeneratedRegex(@"\bannual(?:ly)?\b|\byearly\b", Loose, PatternTime)]
    private static partial Regex Yearly { get; }

    [GeneratedRegex(@"\bquarterly\b", Loose, PatternTime)]
    private static partial Regex Quarterly { get; }

    [GeneratedRegex(@"\bmonthly\b", Loose, PatternTime)]
    private static partial Regex Monthly { get; }

    [GeneratedRegex(@"\bweekly\b", Loose, PatternTime)]
    private static partial Regex Weekly { get; }

    // Periods that the code does not count in: "bi-weekly" is twice a week to one reader and every two weeks to another
    [GeneratedRegex(@"\b(?:bi|semi|half)[\s-]?(?:week|month|year|annual|quarter)\w*|\bbiennial\w*|\bfortnight\w*|\bevery\s+(?:\d+|two|three|four|five|other|second|third)\s+(?:weeks?|months?|years?|quarters?)\b", Loose, PatternTime)]
    private static partial Regex OtherPeriod { get; }

    [GeneratedRegex(@"(?<as>\bas\s+)?\bper\s+(?<word>\p{L}+)", Loose, PatternTime)]
    private static partial Regex Per { get; }

    // "Each", "unit price", "/pc". A day or an hour is a unit that is bought: with a day rate, the buyer's quantity is the number of days
    [GeneratedRegex(@"\beach\b(?!\s+(?:calendar\s+)?(?:year|month|week|quarter|half))|\bunit\s+prices?\b|\bapiece\b|\bea\.|\b(?:day|daily|hourly)\s+rates?\b|/\s?(?:unit|pc|pcs|piece|device|seat|user|licen[cs]e|item|day|hour|hr)\b", Loose, PatternTime)]
    private static partial Regex PerUnit { get; }

    // What a "per" says how often and not for how many
    private static readonly HashSet<string> PeriodWords = new(StringComparer.Ordinal) { "year", "annum", "month", "week", "quarter", "calendar", "half", "six", "cent" };

    // What is bought by the piece. The nouns of the requirement's own text count too
    private static readonly HashSet<string> UnitNouns = new(new[]
    {
        "unit", "device", "user", "seat", "laptop", "piece", "pc", "item", "licence", "license", "head", "person", "employee", "machine", "computer", "workstation", "phone", "vehicle", "day", "hour", "copy", "set", "kit",
        "endpoint", "node", "server", "mailbox", "account", "member", "participant", "kg", "km", "metre", "meter", "litre", "liter", "tonne", "ton", "page", "line", "connection", "desk", "monitor", "screen", "printer", "tablet",
        "handset",
    }.Select(Search.Stem), StringComparer.Ordinal);

    // What is paid once however many units are bought
    private static readonly HashSet<string> OnceNouns = new(new[] { "order", "shipment", "delivery", "invoice", "site", "project", "contract", "consignment", "location", "customer" }.Select(Search.Stem), StringComparer.Ordinal);

    private const string Tax = @"(?:VAT|V\.A\.T\.|value[\s-]added\s+tax|sales\s+tax|GST|tax(?:es)?)";
    private const string Some = @"(?:of\s+)?(?:any\s+|all\s+|applicable\s+|the\s+)*(?:[0-9]{1,2}(?:[.,][0-9]{1,2})?\s?%\s+)?";

    // Said of the amount itself, these settle it whatever a heading says: "paid once" is no yearly fee, and "in total" no price for one unit
    [GeneratedRegex(@"\bpaid\s+once\b|\bone[\s-]off\b|\bone[\s-]time\b|\bonce\s+only\b|\bsingle\s+payment\b", Loose, PatternTime)]
    private static partial Regex PaidOnce { get; }

    [GeneratedRegex(@"\bin\s+total\b|\btotal\s+(?:price|cost|amount)\b|\bfor\s+(?:the\s+whole|everything)\b|\blump\s+sum\b|\bfixed\s+price\b", Loose, PatternTime)]
    private static partial Regex InTotal { get; }
    private const string Not = @"(?:do(?:es)?\s+not|don['\u2019]t|doesn['\u2019]t|not|never)";

    // "Excluding VAT" in every usual wording, and a denial of "including": "do not include VAT", "not inclusive of VAT"
    [GeneratedRegex(@"\b(?:excl(?:\.|uding|usive\s+of|ude[sd]?|usive)?|ex\.?|exc\.?|without|before|plus|net\s+of|subject\s+to|" + Not + @"\s+(?:includ\w+|inclusive(?:\s+of)?))[\s-]+" + Some + Tax + @"\b|\+\s?(?:[0-9]{1,2}(?:[.,][0-9]{1,2})?\s?%\s+)?" + Tax + @"\b|\b" + Tax
                    + @"\s+(?:is\s+|are\s+)?(?:not\s+included|excluded|exclusive|excl\b\.?|extra|is\s+added|will\s+be\s+added|to\s+be\s+added)|\b" + Tax + @"\s+0\s?%", Loose, PatternTime)]
    private static partial Regex WithoutVat { get; }

    [GeneratedRegex(@"\b(?:incl(?:\.|uding|usive\s+of|ude[sd]?|usive)?|inc\.?|with)\s+" + Some + Tax + @"\b|\b" + Tax + @"\s+(?:is\s+|are\s+)?(?:included|inclusive|incl\b\.?)", Loose, PatternTime)]
    private static partial Regex WithVat { get; }

    // "VAT at 20%", "VAT (24%)", "VAT: 25,5 %", "24% VAT"
    [GeneratedRegex(Tax + @"\s*[(:,]?\s*(?:of|at|@|(?:at\s+)?(?:the\s+|a\s+)?rate\s+of|rate)?\s*:?\s*([0-9]{1,2}(?:[.,][0-9]{1,2})?)\s?%|([0-9]{1,2}(?:[.,][0-9]{1,2})?)\s?%\s*\)?\s*" + Tax, Loose, PatternTime)]
    private static partial Regex VatRate { get; }

    [GeneratedRegex(Tax + @"[^.;\n%]{0,24}%|%[^.;\n%]{0,12}" + Tax, Loose, PatternTime)]
    private static partial Regex VatNearPercent { get; }

    // "From the second year", "first year free": a fee that is not paid in every period of the term
    [GeneratedRegex(@"\b(?:first|second|third|1st|2nd|3rd)\s+(?:year|month|quarter)\b|\bfrom\s+(?:year|month)\b|\bthereafter\b|\bafter\s+(?:the|that)\b|\buntil\b|\bfor\s+the\s+first\b|\bfree\b|\bwaived\b", Loose, PatternTime)]
    private static partial Regex PartOfTerm { get; }

    [GeneratedRegex(@"\b(?:discount(?:ed|s)?|rebate|deduction|deducted|price\s+reduction|credit\s+note)\b", Loose, PatternTime)]
    private static partial Regex Discount { get; }

    /// <summary>Whether the words speak of a discount, so that an amount in them may be taken off and not added.</summary>
    public static bool SpeaksOfDiscount(string words) => Discount.IsMatch(words);

    /// <summary>Whether the words say that a fee is not paid in every period of the term ("from the second year", "first year free").</summary>
    public static bool IsForPartOfTerm(string words) => PartOfTerm.IsMatch(words);

    private static (Period Period, string? Why) PeriodOf(string words)
    {
        const string Two = "The quoted words name two different periods, and the code can't tell how often the amount is paid.";

        if (PaidOnce.IsMatch(words))
        {
            return (Period.Once, null);
        }

        if (OtherPeriod.IsMatch(HalfYearly.Replace(words, " ")))
        {
            return (Period.Once, "The quoted words name a period that the code does not count in. It knows a week, a month, a quarter, half a year and a year.");
        }

        // Said of the amount ("per month") counts before how it is billed ("billed annually")
        var rest = HalfYearly.Replace(words, " ");
        List<Period> said = [.. new[] { (PerYear, Period.Year), (PerQuarter, Period.Quarter), (PerMonth, Period.Month), (PerWeek, Period.Week) }.Where(p => p.Item1.IsMatch(rest)).Select(p => p.Item2)];

        if (said.Count == 0)
        {
            said = [.. new[] { (HalfYearly, Period.HalfYear), (Yearly, Period.Year), (Quarterly, Period.Quarter), (Monthly, Period.Month), (Weekly, Period.Week) }.Where(p => p.Item1.IsMatch(p.Item2 == Period.HalfYear ? words : rest))
                .Select(p => p.Item2)];
        }

        return said.Count > 1 ? (Period.Once, Two) : (said.Count == 1 ? said[0] : Period.Once, null);
    }

    private static (Basis Basis, string? Why) BasisOf(string words, IReadOnlySet<string> nouns)
    {
        var basis = PerUnit.IsMatch(words) ? Basis.Unit : Basis.Total;

        foreach (Match per in Per.Matches(words))
        {
            var word = Search.Stem(per.Groups["word"].Value.ToLowerInvariant());

            // "As per our agreement" says nothing about units
            if (per.Groups["as"].Success || PeriodWords.Contains(per.Groups["word"].Value.ToLowerInvariant()) || OnceNouns.Contains(word))
            {
                continue;
            }

            if (!UnitNouns.Contains(word) && !nouns.Contains(word))
            {
                return (basis, $"The quoted words say \u201Cper {Stored.Cut(per.Groups["word"].Value, 24)}\u201D, and the code does not know whether that is once for each unit you buy.");
            }

            basis = Basis.Unit;
        }

        return (basis, null);
    }

    /// <summary>What the words say. Words about VAT, and the words "unit price" of a column's heading, may stand in a second quote beside the amount's own.</summary>
    /// <param name="words">The quote with the amount in it.</param>
    /// <param name="beside">A second quote from the same offer that says how its prices are to be read, or nothing.</param>
    /// <param name="requirement">The buyer's own words for what is bought. A "per" before one of its nouns is a price for one unit.</param>
    public static Reading Read(string words, string beside = "", string requirement = "")
    {
        var nouns = Search.Terms(requirement).ToHashSet(StringComparer.Ordinal);
        var (period, whyPeriod) = PeriodOf(words);

        // The amount's own words count before the second quote's, also when they say "paid once" or "in total"
        if (period == Period.Once && whyPeriod == null && beside.Length > 0 && !PaidOnce.IsMatch(words))
        {
            (period, whyPeriod) = PeriodOf(beside);
        }

        var (basis, whyBasis) = BasisOf(words, nouns);

        if (basis == Basis.Total && whyBasis == null && beside.Length > 0 && !InTotal.IsMatch(words))
        {
            (basis, whyBasis) = BasisOf(beside, nouns);
        }

        // The amount's own words count before the second quote's. Words that say both say nothing
        var vat = VatOf(words);
        var from = words;

        if (vat == Vat.NotStated && beside.Length > 0)
        {
            (vat, from) = (VatOf(beside), beside);
        }

        decimal? rate = null;
        string? whyVat = null;

        if (vat == Vat.Included)
        {
            if (VatRate.Match(from) is { Success: true } named)
            {
                var written = named.Groups[1].Success ? named.Groups[1].Value : named.Groups[2].Value;
                rate = decimal.TryParse(written.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent) && percent is > 0m and <= 50m ? percent : null;
            }

            // A rate that stands there and was not read is never replaced by the buyer's own
            if (rate == null && VatNearPercent.IsMatch(from))
            {
                whyVat = "The quoted words name a VAT rate, and the code could not read it.";
            }
        }

        return new Reading(basis, period, vat, rate, whyPeriod ?? whyBasis ?? whyVat);
    }

    private static Vat VatOf(string words)
    {
        // A denial is looked for first and taken out: "do not include VAT" has the words "include VAT" in it
        var (without, with) = (WithoutVat.IsMatch(words), WithVat.IsMatch(WithoutVat.Replace(words, " ")));
        return without == with ? Vat.NotStated : without ? Vat.Excluded : Vat.Included;
    }

    private static (string Name, decimal Times, string Shown) Paid(Period period, int months)
    {
        static string Over(int months, int by) => months % by == 0 ? (months / by).ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{months} ÷ {by}");

        return period switch
        {
            Period.Year => ("years", months / 12m, Over(months, 12)),
            Period.HalfYear => ("half-years", months / 6m, Over(months, 6)),
            Period.Quarter => ("quarters", months / 3m, Over(months, 3)),
            Period.Month => ("months", months, months.ToString(CultureInfo.InvariantCulture)),
            Period.Week => ("weeks", months * 52m / 12m, string.Create(CultureInfo.InvariantCulture, $"{months} × 52 ÷ 12")),
            _ => ("", 1m, ""),
        };
    }

    /// <summary>How many times an amount is paid in the term.</summary>
    public static decimal Times(Period period, int months) => Paid(period, months).Times;

    /// <summary>What one price line costs over the term, without VAT, in the buyer's currency, and the arithmetic that gives it. The amount is shown as it is written and the periods as they are counted
    /// ("14 ÷ 12 years"), and each step is rounded half up to the cent, so the steps shown give the result shown.</summary>
    /// <returns>Null with the reason when it can't be worked out: a currency without a rate, or VAT included at a rate that nobody has named.</returns>
    public static (decimal? Cost, string Sum) Cost(PriceLine line, Terms terms)
    {
        var sum = new StringBuilder(Rates.Written(line.Amount, line.Currency));
        var amount = line.Amount;

        if (line.Basis == Basis.Unit)
        {
            amount = Rates.Round(amount * (line.RowQuantity ?? terms.Quantity));

            if (line.RowQuantity is { } own)
            {
                sum.Append(CultureInfo.InvariantCulture, $" × {own:0.####} (the row's own quantity)");
            }
            else
            {
                sum.Append(CultureInfo.InvariantCulture, $" × {terms.Quantity} units");
            }
        }

        if (line.Period != Period.Once)
        {
            var (name, times, shown) = Paid(line.Period, terms.Months);
            amount = Rates.Round(amount * times);
            sum.Append(CultureInfo.InvariantCulture, $" × {shown} {name}");
        }

        if (line.Vat == Vat.Included)
        {
            if ((line.VatPercent ?? terms.VatPercent) is not { } percent)
            {
                return (null, "The price includes VAT, and neither the offer nor you name the rate. Set your VAT rate.");
            }

            amount = Rates.Round(amount / (1m + percent / 100m));
            sum.Append(CultureInfo.InvariantCulture, $" ÷ {1m + percent / 100m:0.####} ({(line.VatPercent == null ? "your VAT rate" : "VAT")} {percent:0.##}%)");
        }

        if (Rates.Convert(amount, line.Currency, terms.Currency) is not { } converted)
        {
            return (null, $"There is no exchange rate for {line.Currency} in the table.");
        }

        if (line.Currency != terms.Currency)
        {
            sum.Append(CultureInfo.InvariantCulture, $"{Rates.Steps(line.Currency, terms.Currency)} ({Rates.Named})");
        }

        var isPlain = line.Basis == Basis.Total && line.Period == Period.Once && line.Vat != Vat.Included && line.Currency == terms.Currency;
        return (converted, isPlain ? Rates.Money(converted, terms.Currency) : $"{sum} = {Rates.Money(converted, terms.Currency)}");
    }
}

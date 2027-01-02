/// <summary>One receipt with everything the code found about it.</summary>
/// <param name="InEuros">Its total in euros at the table's rate, or null without a total or a rate.</param>
/// <param name="Ran">Which sums could be done (<see cref="Audited.Ran"/>).</param>
public sealed record Checked(Receipt Receipt, Figures Figures, IReadOnlyList<Finding> Findings, IReadOnlyList<Breach> Breaches, decimal? InEuros, IReadOnlyList<string> Ran)
{
    public int Flags => Findings.Count + Breaches.Count;

    /// <summary>No sum could be done: the receipt has, say, a total and nothing to compare it with. Such a receipt is not said to add up.</summary>
    public bool IsBare => Ran.Count == 0;

    /// <summary>What is taxed: the subtotal, or the total less its VAT.</summary>
    public decimal? Net => Figures.IsGross || Figures.Subtotal == null ? Figures.Total - Figures.VatTotal : Figures.Subtotal;
}

public sealed record CategoryTotal(string Category, int Count, decimal InEuros);

/// <param name="Rate">The VAT rate in percent.</param>
/// <param name="BaseInEuros">The sum of the bases that are known, or null when none is.</param>
/// <param name="WithoutBase">How many VAT rows at this rate print no base and give no other way to know it. They are in the VAT and not in the base.</param>
public sealed record RateTotal(decimal Rate, decimal? BaseInEuros, int WithoutBase, decimal VatInEuros);

/// <summary>A report's numbers. Every one of them is worked out here from the receipts; none comes from a model. Only a report that was sent has its numbers stored, as they were then.</summary>
/// <param name="Total">The sum of the receipts that could be converted, in euros.</param>
/// <param name="Unconverted">How many receipts have no total or no rate, and so are not in any sum.</param>
/// <param name="VatWithoutRate">The VAT of rows whose rate could not be read, in euros. It is in no row of <paramref name="ByRate"/>.</param>
public sealed record Summary(IReadOnlyList<Checked> Receipts, IReadOnlyList<CategoryTotal> ByCategory, IReadOnlyList<RateTotal> ByRate, decimal Total, int Unconverted, decimal VatWithoutRate)
{
    public int Flags => Receipts.Sum(r => r.Flags);
}

public static class Report
{
    /// <summary>Checks every receipt of a report and adds the report up.</summary>
    /// <param name="receipts">The report's receipts in the order they were added. A receipt is compared for duplicates with those before it.</param>
    /// <param name="earlier">The prints (<see cref="Policy.Print"/>) of the person's receipts in earlier reports.</param>
    public static Summary Build(IReadOnlyList<Receipt> receipts, DateOnly today, IReadOnlyCollection<string> earlier)
    {
        var all = new List<Checked>();
        var before = earlier.Select(print => new Earlier(print, IsEarlierReport: true)).ToList();

        foreach (var receipt in receipts)
        {
            var figures = receipt.Figures();
            var audited = Audit.Run(figures, today);
            all.Add(new Checked(receipt, figures, audited.Findings, Policy.Check(figures, today, before), figures.Total is { } total ? Rates.ToEuro(total, figures.Currency) : null, audited.Ran));

            if (Policy.Print(figures) is { } print)
            {
                before.Add(new Earlier(print, IsEarlierReport: false));
            }
        }

        // Each receipt is converted once and the results are added, so the categories always add up to the total, to the cent
        var byCategory = Categories.All
            .Select(category => (category, of: all.Where(c => c.Figures.Category == category && c.InEuros != null).ToList()))
            .Where(g => g.of.Count > 0)
            .Select(g => new CategoryTotal(g.category, g.of.Count, g.of.Sum(c => c.InEuros!.Value)))
            .ToList();

        // A row whose amount could not be read is in no sum: its receipt is marked for it
        var taxed = all
            .SelectMany(c => c.Figures.Vat.Select(row => (c, row)))
            .Where(x => x.row.Amount != null && Rates.PerEuro.ContainsKey(x.c.Figures.Currency))
            .Select(x => (x.row.Rate, Base: BaseOf(x.c, x.row) is { } taken ? Rates.ToEuro(taken, x.c.Figures.Currency) : null, Vat: Rates.ToEuro(x.row.Amount!.Value, x.c.Figures.Currency)!.Value))
            .ToList();

        var byRate = taxed
            .Where(x => x.Rate != null)
            .GroupBy(x => x.Rate!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new RateTotal(g.Key, g.Any(x => x.Base != null) ? g.Sum(x => x.Base ?? 0m) : null, g.Count(x => x.Base == null), g.Sum(x => x.Vat)))
            .ToList();

        return new Summary(all, byCategory, byRate, byCategory.Sum(c => c.InEuros), all.Count(c => c.InEuros == null), taxed.Where(x => x.Rate == null).Sum(x => x.Vat));
    }

    /// <summary>What a VAT row's tax is taken from: the printed base, or for a receipt with one rate what is left of the total. Null when the receipt has several rates and prints no base for this one.</summary>
    private static decimal? BaseOf(Checked c, VatRow row) => row.Base ?? (c.Figures.Vat.Count == 1 ? c.Net : null);

    /// <summary>
    /// A fingerprint of everything an approver approves: each receipt's figures in force, in order, and which of them the person corrected.
    /// An approval names the fingerprint it was given for, so a report that changes afterwards is no longer approved.
    /// </summary>
    public static string Digest(IReadOnlyList<Receipt> receipts)
    {
        var text = new StringBuilder();

        foreach (var receipt in receipts)
        {
            var f = receipt.Figures();
            text.Append(CultureInfo.InvariantCulture, $"{f.Merchant}|{f.VatNumber}|{(f.Date is { } date ? Dates.Plain(date) : "")}|{f.Currency}|{f.IsGross}|{f.Category}|{f.Subtotal}|{f.Total}");

            foreach (var line in f.Lines)
            {
                text.Append(CultureInfo.InvariantCulture, $"|{line.Text};{line.Quantity};{line.UnitPrice};{line.Amount};{line.VatRate};{line.IsAlcohol}");
            }

            foreach (var row in f.Vat)
            {
                text.Append(CultureInfo.InvariantCulture, $"|{row.Rate};{row.Base};{row.Amount}");
            }

            // An approver is shown each correction, so a correction is part of what was approved
            foreach (var (key, value) in receipt.Fixes.OrderBy(fix => fix.Key, StringComparer.Ordinal))
            {
                text.Append(CultureInfo.InvariantCulture, $"|{key}>{value}");
            }

            text.Append('\n');
        }

        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
    }

    /// <summary>What a report says of a receipt on which no sum could be done.</summary>
    public const string NothingToAddUp = "Nothing on this receipt could be added up: it has no lines or VAT to compare the total with.";

    public static readonly IReadOnlyList<string> CsvColumns = ["Date", "Merchant", "VAT number", "Category", "Currency", "Net", "VAT", "Total", "Rate per EUR", "Rate date", "Total EUR", "Flags", "Notes", "Corrections"];

    /// <summary>
    /// The report as a CSV file: one row for each receipt, amounts with a dot, dates as year-month-day, the same on every machine.
    /// A name or a note that a spreadsheet would run as a formula (one that begins with =, +, - or @) gets an apostrophe in front, because a merchant's name comes from a picture anybody can make.
    /// The last column says which figures the person corrected, with what was read.
    /// </summary>
    public static string Csv(Summary summary)
    {
        var csv = new StringBuilder();
        csv.AppendJoin(',', CsvColumns).Append("\r\n");

        foreach (var c in summary.Receipts)
        {
            var f = c.Figures;
            var hasRate = Rates.PerEuro.TryGetValue(f.Currency, out var rate);
            string Amount(decimal? amount) => amount is { } value ? Money.Plain(value, hasRate ? f.Currency : "EUR") : "";

            string[] cells =
            [
                f.Date is { } date ? Dates.Plain(date) : "",
                Text(f.Merchant),
                Text(f.VatNumber),
                f.Category,
                f.Currency,
                Amount(c.Net),
                Amount(f.VatTotal),
                Amount(f.Total),
                hasRate ? rate.ToString("0.0000", CultureInfo.InvariantCulture) : "",
                hasRate ? Dates.Plain(Rates.Day) : "",
                c.InEuros is { } euros ? Money.Plain(euros) : "",
                c.Flags.ToString(CultureInfo.InvariantCulture),
                Text(string.Join(" ", c.Findings.Select(x => x.Says).Concat(c.Breaches.Select(x => x.Says)).Concat(c.IsBare ? [NothingToAddUp] : []))),
                Text(string.Join("; ", c.Receipt.Corrections().Select(x => $"{x.Name}: read {x.Read}, corrected to {x.Now}"))),
            ];

            csv.AppendJoin(',', cells.Select(Quote)).Append("\r\n");
        }

        return csv.ToString();
    }

    private static string Text(string cell) => cell.Length > 0 && cell[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + cell : cell;

    private static string Quote(string cell) => cell.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : cell;
}

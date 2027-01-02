/// <summary>Something on a receipt that does not add up, at the figure where the receipt prints it.</summary>
/// <param name="Key">The figure the mark goes on (<see cref="Keys"/>).</param>
/// <param name="Rule">Which check found it: "line", "sum", "vat", "rate", "total", "date", "missing", "currency" or "unsure" (a figure that can be read in two ways).</param>
/// <param name="Computed">What the code worked out, as text, or empty when there is nothing to work out.</param>
/// <param name="Printed">What the receipt says, or empty when it says nothing.</param>
/// <param name="Says">The finding in one plain line.</param>
public sealed record Finding(string Key, string Rule, string Computed, string Printed, string Says)
{
    /// <summary>For "unsure": the readings the person chooses between.</summary>
    public IReadOnlyList<Choice> Choices { get; init; } = [];
}

/// <param name="Label">The reading as a person reads it: "1.899".</param>
/// <param name="Value">The same reading as a correction that can be read in one way only: "1.8990".</param>
public sealed record Choice(string Label, string Value);

/// <param name="Ran">Which sums could be done at all (<see cref="Audit.Lines"/>, <see cref="Audit.Sum"/>, <see cref="Audit.Vat"/>, <see cref="Audit.Total"/>). A receipt that prints only a total has none, and "no findings" then does not mean that it adds up.</param>
public sealed record Audited(IReadOnlyList<Finding> Findings, IReadOnlyList<string> Ran);

/// <summary>
/// The arithmetic of one receipt, done again in code. Nothing here asks a model, and nothing here changes a figure:
/// a sum that does not match is reported with both numbers, and only the person can correct one.
/// </summary>
public static class Audit
{
    /// <summary>A line's quantity times its unit price was compared with its amount, for at least one line.</summary>
    public const string Lines = "lines";

    /// <summary>The lines were added and compared with the total or the subtotal.</summary>
    public const string Sum = "sum";

    /// <summary>A VAT amount was compared with its rate of its base.</summary>
    public const string Vat = "vat";

    /// <summary>The total was compared with what is taxed plus the tax.</summary>
    public const string Total = "total";

    /// <summary>The highest VAT rate the app accepts. The highest standard rate in Europe is 27 %.</summary>
    public const decimal HighestRate = 27m;

    /// <summary>A receipt may round its VAT for each line or once for the total, so a VAT amount, a VAT row's base and the sum of the VAT table may be two of the smallest coin off. The lines must add up exactly.</summary>
    private const int VatSlack = 2;

    /// <summary>A shop may cut a weighed line's amount short instead of rounding it, so quantity times price may be one coin off.</summary>
    public const int LineSlack = 1;

    /// <param name="today">Today, for telling a date that has not come yet.</param>
    public static IReadOnlyList<Finding> Check(Figures f, DateOnly today) => Run(f, today).Findings;

    /// <summary>The findings, and which sums could be done.</summary>
    public static Audited Run(Figures f, DateOnly today)
    {
        var found = new List<Finding>();
        var ran = new HashSet<string>(StringComparer.Ordinal);
        var currency = Rates.PerEuro.ContainsKey(f.Currency) ? f.Currency : "EUR";
        var unit = Money.Unit(currency);
        string Show(decimal amount) => Money.Plain(amount, currency);
        bool IsOff(decimal computed, decimal printed, int slack = 0) => Math.Abs(computed - printed) > unit * slack;

        if (!Rates.PerEuro.ContainsKey(f.Currency))
        {
            found.Add(new Finding(Keys.Currency, "currency", "", f.Currency, f.Currency.Length == 0 ? "No currency could be read." : $"There is no rate for {f.Currency} in the app's table."));
        }

        if (f.Date is not { } date)
        {
            found.Add(new Finding(Keys.Date, "date", "", "", "No real date could be read."));
        }
        else if (date > today.AddDays(1))
        {
            found.Add(new Finding(Keys.Date, "date", "", Dates.Plain(date), "The date has not come yet."));
        }
        else if (date.Year < 2000)
        {
            found.Add(new Finding(Keys.Date, "date", "", Dates.Plain(date), "The date is before the year 2000."));
        }

        // Each line: quantity times unit price is the line's amount
        for (var i = 0; i < f.Lines.Count; i++)
        {
            var line = f.Lines[i];
            var number = (i + 1).ToString(CultureInfo.InvariantCulture);

            foreach (var doubt in line.Doubts)
            {
                var what = doubt.Key == Keys.LineQuantity(i) ? "quantity" : "price";
                string Write(decimal reading) => what == "quantity" ? Money.Bare(reading) : Money.Price(reading);
                found.Add(new Finding(doubt.Key, "unsure", "", "", $"Line {number}'s {what} can be read as {Write(doubt.Readings[0])} or as {Write(doubt.Readings[1])}, and the line's amount does not say which. Choose one.")
                {
                    Choices = [.. doubt.Readings.Select(reading => new Choice(Write(reading), Money.Certain(reading)))],
                });
            }

            if (line.Amount == null)
            {
                found.Add(new Finding(Keys.LineAmount(i), "missing", "", "", $"Line {number}'s amount could not be read."));
            }
            else if (line is { Quantity: { } quantity, UnitPrice: { } price })
            {
                ran.Add(Lines);

                if (IsOff(Money.Round(quantity * price, currency), line.Amount.Value, LineSlack))
                {
                    found.Add(new Finding(Keys.LineAmount(i), "line", Show(quantity * price), Show(line.Amount.Value), $"Line {number}: {Money.Bare(quantity)} × {Money.Price(price)} is {Show(quantity * price)}, the receipt says {Show(line.Amount.Value)}."));
                }
            }

            if (line.VatRate is { } rate && f.Vat.Count > 0 && f.Vat.All(v => v.Rate != null) && f.Vat.All(v => v.Rate != rate))
            {
                found.Add(new Finding(Keys.LineRate(i), "rate", "", Money.Bare(rate), $"Line {number} is taxed at {Money.Bare(rate)} %, and the VAT table has no such rate."));
            }
        }

        var lines = f.Lines.Count > 0 && f.Lines.All(l => l.Amount != null) ? f.Lines.Sum(l => l.Amount!.Value) : (decimal?)null;

        if (f.Total is not { } total)
        {
            found.Add(new Finding(Keys.Total, "missing", lines is { } sum && f.IsGross ? Show(sum) : "", "", "The total could not be read."));
            total = 0m;
        }

        var hasTotal = f.Total != null;

        // The lines add up: to the total when prices include VAT, else to the subtotal, else to the total less the VAT
        if (lines is { } added)
        {
            if (f.IsGross ? hasTotal : f.Subtotal != null || (hasTotal && f.VatTotal != null))
            {
                ran.Add(Sum);
            }

            if (f.IsGross)
            {
                if (hasTotal && IsOff(added, total))
                {
                    found.Add(new Finding(Keys.Total, "sum", Show(added), Show(total), $"The lines add up to {Show(added)}, the receipt says {Show(total)}."));
                }
            }
            else if (f.Subtotal is { } subtotal)
            {
                if (IsOff(added, subtotal))
                {
                    found.Add(new Finding(Keys.Subtotal, "sum", Show(added), Show(subtotal), $"The lines add up to {Show(added)}, the receipt says {Show(subtotal)}."));
                }
            }
            else if (hasTotal && f.VatTotal is { } vat && IsOff(added + vat, total))
            {
                found.Add(new Finding(Keys.Total, "sum", Show(added + vat), Show(total), $"The lines and the VAT add up to {Show(added + vat)}, the receipt says {Show(total)}."));
            }
        }

        // Each row of the VAT table: the rate of its base is its amount
        for (var i = 0; i < f.Vat.Count; i++)
        {
            var row = f.Vat[i];

            if (row.Rate is { } rate && (rate < 0 || rate > HighestRate))
            {
                found.Add(new Finding(Keys.VatRate(i), "rate", "", Money.Bare(rate), $"{Money.Bare(rate)} % is not a VAT rate the app accepts. The highest is {Money.Bare(HighestRate)} %."));
                continue;
            }

            if (row.Amount is not { } amount)
            {
                found.Add(new Finding(Keys.VatAmount(i), "missing", "", "", string.Create(CultureInfo.InvariantCulture, $"The VAT amount in row {i + 1} could not be read.")));
                continue;
            }

            if (row.Rate is not { } percent)
            {
                continue;
            }

            // Without a printed base, a receipt with one rate still says what the VAT is taken from
            var taxed = row.Base ?? (f.Vat.Count != 1 ? null : f.IsGross ? (hasTotal ? total * 100m / (100m + percent) : null) : f.Subtotal ?? (decimal?)null);

            if (taxed != null)
            {
                ran.Add(Vat);
            }

            if (taxed is { } on && IsOff(Money.Round(on * percent / 100m, currency), amount, VatSlack))
            {
                var computed = Money.Round(on * percent / 100m, currency);
                found.Add(new Finding(Keys.VatAmount(i), "vat", Show(computed), Show(amount), $"{Money.Bare(percent)} % of {Show(on)} is {Show(computed)}, the receipt says {Show(amount)}."));
            }

            // When every line names its rate, the lines at this rate add up to this row's base
            if (row.Base is { } printedBase && lines != null && f.Lines.All(l => l.VatRate != null))
            {
                var atRate = f.Lines.Where(l => l.VatRate == percent).Sum(l => l.Amount!.Value);
                var expected = f.IsGross ? atRate - amount : atRate;

                if (IsOff(expected, printedBase, VatSlack))
                {
                    found.Add(new Finding(Keys.VatBase(i), "vat", Show(expected), Show(printedBase), $"The lines at {Money.Bare(percent)} % come to {Show(expected)} before VAT, the receipt says {Show(printedBase)}."));
                }
            }
        }

        // The total: what is taxed plus the tax
        if (hasTotal && f.VatTotal is { } tax)
        {
            if (f.IsGross ? f.Vat.Count > 0 && f.Vat.All(v => v.Base != null) : f.Subtotal != null)
            {
                ran.Add(Total);
            }

            if (!f.IsGross && f.Subtotal is { } net && IsOff(net + tax, total))
            {
                found.Add(new Finding(Keys.Total, "total", Show(net + tax), Show(total), $"{Show(net)} and {Show(tax)} VAT is {Show(net + tax)}, the receipt says {Show(total)}."));
            }
            else if (f.IsGross && f.Vat.Count > 0 && f.Vat.All(v => v.Base != null) && IsOff(f.Vat.Sum(v => v.Base!.Value) + tax, total, VatSlack))
            {
                var parts = f.Vat.Sum(v => v.Base!.Value) + tax;
                found.Add(new Finding(Keys.Total, "total", Show(parts), Show(total), $"The VAT table adds up to {Show(parts)}, the receipt says {Show(total)}."));
            }
        }

        return new Audited(found, [.. new[] { Lines, Sum, Vat, Total }.Where(ran.Contains)]);
    }
}

/// <summary>Where a figure is on the picture, as fractions of its width and height from the top-left corner.</summary>
public sealed record Box(double X, double Y, double W, double H)
{
    /// <summary>A box from a model's four numbers (left, top, right, bottom, each from 0 to 1000), or null when they are not a box inside the picture.</summary>
    public static Box? From(IReadOnlyList<int>? corners)
    {
        if (corners is not { Count: 4 } || corners.Any(c => c < 0 || c > 1000) || corners[2] <= corners[0] || corners[3] <= corners[1])
        {
            return null;
        }

        return new Box(corners[0] / 1000.0, corners[1] / 1000.0, (corners[2] - corners[0]) / 1000.0, (corners[3] - corners[1]) / 1000.0);
    }

    /// <summary>How far outside the picture a corner may be and still be taken, in thousandths. A model often overshoots an edge a little.</summary>
    private const int Overshoot = 30;

    /// <summary>
    /// A box to paint over, read as kindly as can be done safely: a corner a little outside the picture is moved to its edge, and corners given in the other order are the same box.
    /// </summary>
    /// <returns>Null when the numbers are not four, are far outside the picture or enclose nothing.</returns>
    public static Box? Around(IReadOnlyList<int>? corners)
    {
        if (corners is not { Count: 4 } || corners.Any(c => c < -Overshoot || c > 1000 + Overshoot))
        {
            return null;
        }

        var (left, right) = (Math.Clamp(Math.Min(corners[0], corners[2]), 0, 1000), Math.Clamp(Math.Max(corners[0], corners[2]), 0, 1000));
        var (top, bottom) = (Math.Clamp(Math.Min(corners[1], corners[3]), 0, 1000), Math.Clamp(Math.Max(corners[1], corners[3]), 0, 1000));
        return right > left && bottom > top ? new Box(left / 1000.0, top / 1000.0, (right - left) / 1000.0, (bottom - top) / 1000.0) : null;
    }
}

/// <summary>One line of a receipt as it is printed. Every figure is the printed text: nothing here has been calculated.</summary>
public sealed record ReadLine(string Text, string Quantity, string UnitPrice, string Amount, string VatRate, bool IsAlcohol, Box? Box = null);

/// <summary>One row of a receipt's VAT table as it is printed.</summary>
public sealed record ReadVat(string Rate, string Base, string Amount, Box? Box = null);

/// <summary>
/// A receipt as a model read it, or as a sample was written: printed text only. It is never changed after it is read.
/// What a person corrects is kept beside it (<see cref="Receipt.Fixes"/>), so the page can always show both.
/// </summary>
public sealed record Reading(
    string Merchant,
    string VatNumber,
    string Date,
    string Currency,
    bool IsGross,
    string Category,
    IReadOnlyList<ReadLine> Lines,
    string Subtotal,
    IReadOnlyList<ReadVat> Vat,
    string Total,
    Box? DateBox = null,
    Box? SubtotalBox = null,
    Box? TotalBox = null)
{
    public const int MostLines = 40;
    public const int MostVatRows = 6;
    public const int LongestText = 60;
    private const int LongestFigure = 24;

    /// <summary>
    /// Makes a model's answer fit the page: text is masked and held to its length, a category outside the list is "Other", and a currency that is not three letters is none.
    /// No figure is changed, with two exceptions: a card number in a figure is masked, and a figure too long to be one is emptied. The checks then report a total, a line's amount or a VAT amount as missing.
    /// </summary>
    /// <returns>The reading, or null when it has more lines than a receipt may have here.</returns>
    public static Reading? Fit(Reading read)
    {
        if (read.Lines.Count > MostLines || read.Vat.Count > MostVatRows)
        {
            return null;
        }

        return read with
        {
            Merchant = Label(read.Merchant),
            VatNumber = Label(read.VatNumber, 24, isSellerNumber: true),
            Date = Figure(read.Date),
            Currency = read.Currency.Trim().ToUpperInvariant() is { Length: 3 } code && code.All(c => c is >= 'A' and <= 'Z') ? code : "",
            Category = Categories.All.Contains(read.Category, StringComparer.Ordinal) ? read.Category : Categories.Other,
            Lines = [.. read.Lines.Select(l => l with { Text = Label(l.Text), Quantity = Figure(l.Quantity), UnitPrice = Figure(l.UnitPrice), Amount = Figure(l.Amount), VatRate = Figure(l.VatRate) })],
            Subtotal = Figure(read.Subtotal),
            Vat = [.. read.Vat.Select(v => v with { Rate = Figure(v.Rate), Base = Figure(v.Base), Amount = Figure(v.Amount) })],
            Total = Figure(read.Total),
        };
    }

    private static string Figure(string? printed) => Masking.Mask((printed ?? "").Trim()) is { Length: <= LongestFigure } text ? text : "";

    /// <summary>A name or a description: one line, card numbers masked, held to a length that fits a table.</summary>
    private static string Label(string? printed, int longest = LongestText, bool isSellerNumber = false)
    {
        var line = Masking.Mask(string.Join(' ', (printed ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), isSellerNumber);
        return line.Length <= longest ? line : line[..longest].TrimEnd();
    }

    /// <summary>Whether a model copied a card number into any word or figure, although it is told not to. Asked of the answer as it came, before <see cref="Fit"/> masks it.</summary>
    public bool HoldsCardNumber =>
        Masking.Holds(Merchant) || Masking.Holds(VatNumber, isSellerNumber: true) || Masking.Holds(Date) || Masking.Holds(Subtotal) || Masking.Holds(Total)
        || Lines.Any(l => Masking.Holds(l.Text) || Masking.Holds(l.Quantity) || Masking.Holds(l.UnitPrice) || Masking.Holds(l.Amount) || Masking.Holds(l.VatRate))
        || Vat.Any(v => Masking.Holds(v.Rate) || Masking.Holds(v.Base) || Masking.Holds(v.Amount));
}

/// <summary>What an expense can be. A model picks one; a person can pick another.</summary>
public static class Categories
{
    public const string Meals = "Meals";
    public const string Lodging = "Lodging";
    public const string Transport = "Transport";
    public const string Fuel = "Fuel";
    public const string Office = "Office";
    public const string Other = "Other";

    public static readonly IReadOnlyList<string> All = [Meals, Lodging, Transport, Fuel, Office, Other];
}

/// <summary>The names of a receipt's figures: where a mark goes, and what a person corrects.</summary>
public static class Keys
{
    public const string Date = "date";
    public const string Currency = "currency";
    public const string Category = "category";
    public const string Gross = "gross";
    public const string Subtotal = "subtotal";
    public const string Total = "total";

    public static string LineQuantity(int line) => $"line:{line}:qty";

    public static string LineUnit(int line) => $"line:{line}:unit";

    public static string LineAmount(int line) => $"line:{line}:amount";

    public static string LineRate(int line) => $"line:{line}:rate";

    public static string VatRate(int row) => $"vat:{row}:rate";

    public static string VatBase(int row) => $"vat:{row}:base";

    public static string VatAmount(int row) => $"vat:{row}:amount";

    /// <summary>A figure's name in words: "Total", "Prices", "Line 2 amount", "VAT row 1 base".</summary>
    public static string Name(string key)
    {
        var parts = key.Split(':');

        if (parts.Length != 3 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var index))
        {
            return key switch { Date => "Date", Currency => "Currency", Category => "Category", Gross => "Prices", Subtotal => "Subtotal", Total => "Total", _ => "Figure" };
        }

        var part = parts[2] switch { "qty" => "quantity", "unit" => "price", "rate" => "VAT rate", "base" => "base", _ => "amount" };
        return string.Create(CultureInfo.InvariantCulture, $"{(parts[0] == "line" ? "Line" : "VAT row")} {index + 1} {part}");
    }
}

/// <summary>A quantity or a unit price that can be read as two numbers, where the line's amount does not say which. Nothing is worked out with it until a person chooses.</summary>
/// <param name="Readings">The two numbers: first the one with decimals, then the one with thousands.</param>
public sealed record Doubt(string Key, IReadOnlyList<decimal> Readings);

/// <summary>One line with its figures as numbers. A figure that is missing, cannot be read or can be read in two ways is null.</summary>
public sealed record Line(string Text, decimal? Quantity, decimal? UnitPrice, decimal? Amount, decimal? VatRate, bool IsAlcohol)
{
    public IReadOnlyList<Doubt> Doubts { get; init; } = [];
}

/// <summary>A figure that a person corrected, as an approver is shown it. Both values are written by code from the numbers, so no typed or copied text is in them.</summary>
/// <param name="Name">The figure in words (<see cref="Keys.Name"/>).</param>
/// <param name="Read">What was read.</param>
/// <param name="Now">What the person made it.</param>
public sealed record Correction(string Key, string Name, string Read, string Now);

/// <summary>One row of the VAT table as numbers.</summary>
public sealed record VatRow(decimal? Rate, decimal? Base, decimal? Amount);

/// <summary>A receipt's figures in force: what was read, with the person's corrections over it. The checks and the report work on these.</summary>
public sealed record Figures(string Merchant, string VatNumber, DateOnly? Date, string Currency, bool IsGross, string Category, IReadOnlyList<Line> Lines, decimal? Subtotal, IReadOnlyList<VatRow> Vat, decimal? Total)
{
    /// <summary>The VAT the receipt states, added up, or null when a row's amount is missing.</summary>
    public decimal? VatTotal => Vat.Any(v => v.Amount == null) ? null : Vat.Sum(v => v.Amount!.Value);
}

/// <summary>A receipt: what was read and what its person corrected.</summary>
/// <param name="Fixes">A corrected figure's name and its new text. Only a person's tap writes here.</param>
public sealed record Receipt(string Id, Reading Read, IReadOnlyDictionary<string, string> Fixes)
{
    /// <summary>The text in force for a figure: the person's correction, or else what was read.</summary>
    public string Text(string key, string read) => Fixes.TryGetValue(key, out var corrected) ? corrected : read;

    public Figures Figures()
    {
        var currency = Text(Keys.Currency, Read.Currency);

        return new Figures(
            Read.Merchant,
            Read.VatNumber,
            Dates.Parse(Text(Keys.Date, Read.Date)),
            currency,
            Fixes.TryGetValue(Keys.Gross, out var gross) ? gross == "yes" : Read.IsGross,
            Text(Keys.Category, Read.Category),
            [.. Read.Lines.Select((l, i) => LineOf(l, i, Rates.PerEuro.ContainsKey(currency) ? currency : Rates.ReportCurrency))],
            Money.Parse(Text(Keys.Subtotal, Read.Subtotal)),
            [.. Read.Vat.Select((v, i) => new VatRow(Money.ParseRate(Text(Keys.VatRate(i), v.Rate)), Money.Parse(Text(Keys.VatBase(i), v.Base)), Money.Parse(Text(Keys.VatAmount(i), v.Amount))))],
            Money.Parse(Text(Keys.Total, Read.Total)));
    }

    /// <summary>
    /// One line as numbers. A quantity or a unit price that can be read in two ways ("1,899" is 1.899 a litre or 1899) is settled by the line itself:
    /// the reading that multiplies to the printed amount is taken. When none or more than one does, neither is taken and the doubt is kept for the person to settle.
    /// </summary>
    private Line LineOf(ReadLine line, int index, string currency)
    {
        var amount = Money.Parse(Text(Keys.LineAmount(index), line.Amount));
        var quantities = Money.Readings(Text(Keys.LineQuantity(index), line.Quantity));
        var prices = Money.Readings(Text(Keys.LineUnit(index), line.UnitPrice));
        var doubts = new List<Doubt>();

        if ((quantities.Count == 2 || prices.Count == 2) && quantities.Count > 0 && prices.Count > 0)
        {
            var fits = amount is { } printed
                ? (from q in quantities from p in prices where Math.Abs(Money.Round(q * p, currency) - printed) <= Money.Unit(currency) * Audit.LineSlack select (q, p)).ToList()
                : [];

            if (fits.Count == 1)
            {
                (quantities, prices) = ([fits[0].q], [fits[0].p]);
            }
            else
            {
                doubts.AddRange(new[] { (Key: Keys.LineQuantity(index), Of: quantities), (Key: Keys.LineUnit(index), Of: prices) }.Where(d => d.Of.Count == 2).Select(d => new Doubt(d.Key, d.Of)));
            }
        }

        return new Line(line.Text, quantities is [var quantity] ? quantity : null, prices is [var price] ? price : null, amount, Money.ParseRate(Text(Keys.LineRate(index), line.VatRate)), line.IsAlcohol) { Doubts = doubts };
    }

    /// <summary>Every figure of the receipt with the text that was read for it, in the order of the receipt.</summary>
    private IEnumerable<(string Key, string Read)> Printed()
    {
        yield return (Keys.Date, Read.Date);
        yield return (Keys.Currency, Read.Currency);
        yield return (Keys.Category, Read.Category);
        yield return (Keys.Gross, Read.IsGross ? "yes" : "no");

        for (var i = 0; i < Read.Lines.Count; i++)
        {
            yield return (Keys.LineQuantity(i), Read.Lines[i].Quantity);
            yield return (Keys.LineUnit(i), Read.Lines[i].UnitPrice);
            yield return (Keys.LineRate(i), Read.Lines[i].VatRate);
            yield return (Keys.LineAmount(i), Read.Lines[i].Amount);
        }

        yield return (Keys.Subtotal, Read.Subtotal);

        for (var i = 0; i < Read.Vat.Count; i++)
        {
            yield return (Keys.VatRate(i), Read.Vat[i].Rate);
            yield return (Keys.VatBase(i), Read.Vat[i].Base);
            yield return (Keys.VatAmount(i), Read.Vat[i].Amount);
        }

        yield return (Keys.Total, Read.Total);
    }

    /// <summary>What the person corrected, for whoever approves the report: each figure with what was read and what it is now.</summary>
    public IReadOnlyList<Correction> Corrections() => [.. Printed().Where(f => Fixes.ContainsKey(f.Key)).Select(f => new Correction(f.Key, Keys.Name(f.Key), Said(f.Key, f.Read), Said(f.Key, Fixes[f.Key])))];

    /// <summary>A figure's value as code writes it from the number, the day or the choice. The text itself is never passed on.</summary>
    private static string Said(string key, string text) => key switch
    {
        Keys.Date => Dates.Parse(text) is { } day ? Dates.Plain(day) : "no date",
        Keys.Currency => Rates.PerEuro.ContainsKey(text) ? text : "none",
        Keys.Category => Categories.All.Contains(text, StringComparer.Ordinal) ? text : "none",
        Keys.Gross => text == "yes" ? "with VAT" : "before VAT",
        _ when key.EndsWith(":rate", StringComparison.Ordinal) => Money.ParseRate(text) is { } rate ? $"{Money.Bare(rate)} %" : "not read",
        _ when key.EndsWith(":qty", StringComparison.Ordinal) => Money.Readings(text) is var quantities && quantities is [var quantity] ? Money.Bare(quantity) : quantities.Count == 2 ? "not clear" : "not read",
        _ when key.EndsWith(":unit", StringComparison.Ordinal) => Money.Readings(text) is var prices && prices is [var price] ? Money.Price(price) : prices.Count == 2 ? "not clear" : "not read",
        _ => Money.Parse(text) is { } amount ? Money.Price(amount) : "not read",
    };

    /// <summary>Why a person's correction is not taken, or null. A correction names a figure the receipt has and gives it a value of its kind.</summary>
    public string? WhyNotFix(string key, string value)
    {
        var parts = key.Split(':');
        var isKnown = key is Keys.Date or Keys.Currency or Keys.Category or Keys.Gross or Keys.Subtotal or Keys.Total
            || (parts.Length == 3 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                && ((parts[0] == "line" && index < Read.Lines.Count && parts[2] is "qty" or "unit" or "amount" or "rate") || (parts[0] == "vat" && index < Read.Vat.Count && parts[2] is "rate" or "base" or "amount")));

        if (!isKnown)
        {
            return "That figure is not on this receipt.";
        }

        return key switch
        {
            Keys.Date => Dates.Parse(value) == null ? "That is not a date. Write it as 2026-12-31." : null,
            Keys.Currency => Rates.PerEuro.ContainsKey(value) ? null : "There is no rate for that currency.",
            Keys.Category => Categories.All.Contains(value, StringComparer.Ordinal) ? null : "There is no such category.",
            Keys.Gross => value is "yes" or "no" ? null : "Say yes or no.",
            _ when key.EndsWith(":rate", StringComparison.Ordinal) => Money.ParseRate(value) is >= 0 and <= 100 ? null : "That is not a VAT rate.",
            _ when key.EndsWith(":qty", StringComparison.Ordinal) => Money.Readings(value).Count > 0 ? null : "That is not a number.",
            _ when key.EndsWith(":unit", StringComparison.Ordinal) => Money.Readings(value).Count > 0 ? null : "That is not a price.",
            _ => Money.Parse(value) != null ? null : "That is not an amount.",
        };
    }
}

/// <summary>Dates as the app keeps them: year, month and day with dashes.</summary>
public static class Dates
{
    /// <returns>The day, or null when the text is not a real day of the calendar: "2026-02-30" is none.</returns>
    public static DateOnly? Parse(string? text) => DateOnly.TryParseExact((text ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    public static string Plain(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

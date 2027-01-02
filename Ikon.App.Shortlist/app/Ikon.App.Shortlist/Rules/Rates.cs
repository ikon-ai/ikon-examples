/// <summary>
/// The exchange rates that prices are converted with. They are example figures in this file, not the rates of any bank and not a live service:
/// the same offer converts to the same amount tomorrow, and every converted price says that example rates were used. Replace the table with the rates you buy at.
/// </summary>
public static class Rates
{
    /// <summary>The day this table was written. Every converted price names it.</summary>
    public static readonly DateOnly Day = new(2026, 12, 1);

    /// <summary>What the page calls these rates, wherever it converts with them.</summary>
    public static string Named { get; } = string.Create(CultureInfo.InvariantCulture, $"example rates of {Day:d MMM yyyy}");

    /// <summary>How much of each currency one euro buys. Example figures for a sample app, not the rates of any bank.</summary>
    public static readonly IReadOnlyDictionary<string, decimal> PerEuro = new Dictionary<string, decimal>(StringComparer.Ordinal)
    {
        ["EUR"] = 1m,
        ["USD"] = 1.0800m,
        ["GBP"] = 0.8500m,
        ["SEK"] = 11.2000m,
        ["NOK"] = 11.6000m,
        ["DKK"] = 7.4600m,
        ["CHF"] = 0.9500m,
        ["PLN"] = 4.3000m,
        ["CZK"] = 25.2000m,
        ["JPY"] = 162.0000m,
        ["CAD"] = 1.4800m,
        ["AUD"] = 1.6500m,
    };

    /// <summary>Half up to the cent, away from zero, as an invoice rounds. Never banker's rounding.</summary>
    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>Converts through the euro: divided by the rate of the currency it is in, times the rate of the one it goes to, then rounded to the cent.</summary>
    /// <returns>Null when the table has no rate for one of the two.</returns>
    public static decimal? Convert(decimal amount, string from, string to) =>
        from == to ? Round(amount) : PerEuro.TryGetValue(from, out var rate) && PerEuro.TryGetValue(to, out var target) ? Round(amount / rate * target) : null;

    /// <summary>The conversion as a price's arithmetic shows it, with the very rates it was worked out with: " ÷ 0.8500", " × 1.0800" or both.</summary>
    public static string Steps(string from, string to) => from == to || !PerEuro.ContainsKey(from) || !PerEuro.ContainsKey(to) ? ""
        : string.Create(CultureInfo.InvariantCulture, $"{(from == "EUR" ? "" : $" ÷ {PerEuro[from]:0.0000}")}{(to == "EUR" ? "" : $" × {PerEuro[to]:0.0000}")}");

    /// <summary>An amount as an offer writes it, with every decimal it has: a price for one unit may have three ("1.659").</summary>
    public static string Written(decimal amount, string currency) => string.Create(CultureInfo.InvariantCulture, $"{amount:#,##0.00##} {currency}");

    public static string Money(decimal amount, string currency) => string.Create(CultureInfo.InvariantCulture, $"{amount:#,##0.00} {currency}");
}

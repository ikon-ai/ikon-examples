/// <summary>
/// The exchange rates the app converts with. They are a table in this file, with its date, and not a live service:
/// the same receipt converts to the same amount tomorrow, and the page says which day's rates were used. Replace the table to use your own.
/// </summary>
public static class Rates
{
    /// <summary>The day these rates are of. The report prints it once, over the rates it used, and the CSV file has it in every row that has a rate.</summary>
    public static readonly DateOnly Day = new(2026, 12, 1);

    /// <summary>The currency a report is totalled in.</summary>
    public const string ReportCurrency = "EUR";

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

    /// <summary>
    /// Converts an amount to euros: divided by the rate, then rounded half up to the cent (<see cref="Money.Round"/>).
    /// A report converts each receipt once and adds the results, so the lines of a report always add up to its total.
    /// </summary>
    /// <returns>The amount in euros, or null when the table has no rate for the currency.</returns>
    public static decimal? ToEuro(decimal amount, string currency) => PerEuro.TryGetValue(currency, out var rate) ? Money.Round(amount / rate, ReportCurrency) : null;
}

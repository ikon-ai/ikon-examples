/// <summary>How a requirement is answered and scored (Scoring.cs).</summary>
public enum Kind
{
    /// <summary>What the offer costs over the term, worked out by code from the offer's own price lines. The lowest is best.</summary>
    Price,

    /// <summary>A number where less is better: days until delivery, hours until a reply.</summary>
    Lower,

    /// <summary>A number where more is better: months of warranty, gigabytes of memory.</summary>
    Higher,

    /// <summary>The offer says yes or no.</summary>
    YesNo,

    /// <summary>A date where earlier is better: the day of delivery.</summary>
    Date,
}

/// <summary>One thing the buyer needs.</summary>
/// <param name="Id">Changes when the text, the kind or the unit changes, so that what was found for the old wording is not shown under the new.</param>
/// <param name="Weight">0 to 10. A requirement of weight 0 is shown and not scored.</param>
/// <param name="IsMust">An offer that does not meet it is out, whatever its score.</param>
/// <param name="Unit">For a number: what it counts ("days", "months", "GB"). Empty when the number has no unit.</param>
/// <param name="Limit">For a must-have number: the most (Lower, Price) or the least (Higher) that is accepted. Null when only being stated is required.</param>
public sealed record Requirement(string Id, string Text, Kind Kind, int Weight, bool IsMust = false, string Unit = "", decimal? Limit = null);

/// <summary>What the buyer sets once for the whole comparison. Prices are made comparable with it (Prices.cs).</summary>
/// <param name="Quantity">How many units are bought. A price "per unit" is multiplied by it.</param>
/// <param name="Months">How long the buyer counts costs for. A price "per year" is multiplied by the years in it.</param>
/// <param name="Currency">The currency every price is converted to (Rates.cs).</param>
/// <param name="VatPercent">The VAT rate that is taken off a price quoted with VAT when the offer does not name the rate. Null when the buyer has not set one.</param>
public sealed record Terms(int Quantity = 1, int Months = 36, string Currency = "EUR", decimal? VatPercent = null)
{
    public const int MostQuantity = 1_000_000;
    public const int MostMonths = 120;

    public Terms Tidy() => new(Math.Clamp(Quantity, 1, MostQuantity), Math.Clamp(Months, 1, MostMonths), Rates.PerEuro.ContainsKey(Currency) ? Currency : "EUR",
        VatPercent is { } rate ? Math.Clamp(Math.Round(rate, 2), 0m, 50m) : null);
}

/// <summary>The list of requirements as the app keeps it: never more than fit a table, never a text that is not a line.</summary>
public static partial class Requirements
{
    public const int Most = 12;
    public const int LongestText = 90;
    public const int LongestUnit = 16;
    public const int MostWeight = 10;

    [GeneratedRegex(@"[\p{C}\s<>|]+", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Unprintable { get; }

    // A currency sign is a unit too: a requirement in "€" compares amounts
    [GeneratedRegex(@"[^\p{L}\p{N}%°/ \u20AC$\u00A3\u00A5-]+", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NoUnit { get; }

    public static string Text(string? text) => Stored.Cut(Unprintable.Replace(Stored.Cut(text ?? "", LongestText * 8), " ").Trim(), LongestText);

    public static string UnitOf(string? unit) => Stored.Cut(NoUnit.Replace(Stored.Cut(unit ?? "", LongestUnit * 8), " ").Trim(), LongestUnit);

    /// <summary>An id that is the same for the same wording, kind and unit, and another for any other. A weight, a must-have mark or a limit does not change it.</summary>
    public static string IdOf(string text, Kind kind, string unit) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}\n{unit.ToLowerInvariant()}\n{text}")))[..12].ToLowerInvariant();

    /// <summary>A requirement as it is kept, whoever wrote it: a person, or a model that drafted it from a request for quotation.</summary>
    /// <returns>Null when it has no text.</returns>
    public static Requirement? Tidy(string? text, Kind kind, int weight, bool isMust, string? unit, decimal? limit)
    {
        var tidy = Text(text);

        if (tidy.Count(char.IsLetterOrDigit) < 2)
        {
            return null;
        }

        var counted = kind is Kind.Lower or Kind.Higher ? UnitOf(unit) : "";
        var most = kind is Kind.Price or Kind.Lower or Kind.Higher && limit is >= 0m and <= 1_000_000_000m ? limit : null;
        return new Requirement(IdOf(tidy, kind, counted), tidy, kind, Math.Clamp(weight, 0, MostWeight), isMust, counted, isMust ? most : null);
    }

    /// <summary>The list without doubles, and no longer than the table takes.</summary>
    public static IReadOnlyList<Requirement> Tidy(IEnumerable<Requirement?> all) =>
        [.. all.Where(r => r != null).Select(r => Tidy(r!.Text, r.Kind, r.Weight, r.IsMust, r.Unit, r.Limit)).Where(r => r != null).Select(r => r!).DistinctBy(r => r.Id).Take(Most)];
}

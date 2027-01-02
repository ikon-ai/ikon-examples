/// <summary>A currency. Amounts are whole numbers of its smallest unit, so that sums always add up.</summary>
public sealed record Money(string Code, string Symbol, int Digits, bool IsBefore)
{
    private static readonly HashSet<string> NoCents = ["JPY", "KRW", "VND", "CLP", "ISK", "PYG", "UGX", "XAF", "XOF", "RWF"];

    private static readonly Dictionary<string, (string Symbol, bool IsBefore)> Symbols = new()
    {
        ["EUR"] = ("€", true), ["USD"] = ("$", true), ["GBP"] = ("£", true), ["JPY"] = ("¥", true), ["CNY"] = ("CN¥", true), ["INR"] = ("₹", true), ["KRW"] = ("₩", true),
        ["SEK"] = ("kr", false), ["NOK"] = ("kr", false), ["DKK"] = ("kr", false), ["ISK"] = ("kr", false), ["PLN"] = ("zł", false), ["CZK"] = ("Kč", false), ["HUF"] = ("Ft", false),
        ["CHF"] = ("CHF", true), ["AUD"] = ("A$", true), ["CAD"] = ("C$", true), ["NZD"] = ("NZ$", true), ["SGD"] = ("S$", true), ["HKD"] = ("HK$", true), ["BRL"] = ("R$", true), ["MXN"] = ("MX$", true),
        ["TRY"] = ("₺", true), ["THB"] = ("฿", true), ["VND"] = ("₫", false), ["ILS"] = ("₪", true), ["UAH"] = ("₴", false), ["ZAR"] = ("R", true), ["PHP"] = ("₱", true), ["NGN"] = ("₦", true),
    };

    public static Money Of(string code)
    {
        var known = code is { Length: 3 } && code.All(char.IsAsciiLetterUpper) ? code : "EUR";
        var (symbol, isBefore) = Symbols.GetValueOrDefault(known, (known, true));
        return new Money(known, symbol, NoCents.Contains(known) ? 0 : 2, isBefore);
    }

    [JsonIgnore]
    public long Unit => Digits == 0 ? 1 : 100;

    public long ToSmall(double amount) => (long)Math.Round(Math.Clamp(amount, -1e12, 1e12) * Unit, MidpointRounding.AwayFromZero);

    /// <summary>To the cent, with the cents left out when there are none.</summary>
    public string Exact(long small)
    {
        var isWhole = small % Unit == 0;
        return Dress(small < 0, (Math.Abs(small) / (decimal)Unit).ToString(isWhole ? "#,0" : "#,0.00", CultureInfo.InvariantCulture));
    }

    /// <summary>Without cents, for large sums.</summary>
    public string Round(long small)
    {
        var whole = Math.Round(Math.Abs(small) / (decimal)Unit, MidpointRounding.AwayFromZero);
        return Dress(small < 0 && whole > 0, whole.ToString("#,0", CultureInfo.InvariantCulture));
    }

    private string Dress(bool isMinus, string number)
    {
        var space = Symbol.Length > 2 || !IsBefore ? "\u00a0" : "";
        return $"{(isMinus ? "−" : "")}{(IsBefore ? $"{Symbol}{space}{number}" : $"{number}{space}{Symbol}")}";
    }
}

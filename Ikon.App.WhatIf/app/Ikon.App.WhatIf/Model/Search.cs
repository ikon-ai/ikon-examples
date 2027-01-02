/// <summary>What a business does, for a web search. The names are the words that are searched for.</summary>
public enum Trade
{
    Other,
    IceCreamKiosk,
    Cafe,
    Restaurant,
    FoodTruck,
    Bar,
    Bakery,
    Butcher,
    Grocery,
    Florist,
    ClothesShop,
    Bookshop,
    GiftShop,
    OnlineShop,
    Hairdresser,
    BeautySalon,
    MassageTherapist,
    YogaStudio,
    Gym,
    DanceSchool,
    LanguageSchool,
    TourGuide,
    Cinema,
    Museum,
    Hotel,
    Hostel,
    Campsite,
    HolidayRental,
    BicycleRepair,
    CarRepair,
    PhoneRepair,
    Tailor,
    Laundry,
    Cleaning,
    Carpenter,
    Pottery,
    Photographer,
    GraphicDesigner,
    SoftwareDeveloper,
    Consultant,
    Accountant,
    Translator,
    PetGrooming,
    Gardener,
    EquipmentRental,
}

/// <param name="Query">What is asked, to find the number in a public source.</param>
public sealed record Search(Dial Dial, string Query);

/// <summary>Writes the web searches for guessed numbers.</summary>
/// <remarks>
/// The search service keeps what it is asked. So the words come from here: the trade is one of <see cref="Trade"/> and the country one that .NET knows.
/// Nothing a person typed, and no text of an AI, can get into a query.
/// </remarks>
public static partial class Searches
{
    private const int Most = 3;

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex BetweenWords();

    /// <param name="country">ISO 3166, two letters. There are no searches without one.</param>
    public static IReadOnlyList<Search> For(Business business, Trade trade, string country, int year)
    {
        if (CountryOf(country) is not { } where)
        {
            return [];
        }

        var isTradeKnown = Enum.IsDefined(trade) && trade != Trade.Other;
        var what = isTradeKnown ? BetweenWords().Replace(trade.ToString(), " ").ToLowerInvariant() : "";
        var paysWages = business[Dial.Staff] + business[Dial.WeekendStaff] > business[Dial.Owners];
        var all = new List<(Dial Dial, bool IsUseful, string Query)>
        {
            (Dial.SalesTax, true, $"VAT or sales tax rate {what} {where} {year}"),
            (Dial.Wage, paysWages && isTradeKnown, $"average hourly wage {what} {where} {year}"),
            (Dial.Price, isTradeKnown, $"average price {what} {where} {year}"),
            (Dial.SideCosts, paysWages, $"employer social security contribution rate {where} {year}"),
            (Dial.IncomeTax, true, $"small business profit tax rate {where} {year}"),
        };
        return [.. all.Where(s => s.IsUseful && business.Dials.GetValueOrDefault(s.Dial)?.Basis == Basis.Guess).Take(Most).Select(s => new Search(s.Dial, s.Query.Replace("  ", " ", StringComparison.Ordinal)))];
    }

    private static string? CountryOf(string code)
    {
        if (code.Length != 2 || !code.All(char.IsAsciiLetter))
        {
            return null;
        }

        try
        {
            var region = new System.Globalization.RegionInfo(code.ToUpperInvariant());
            return region.EnglishName.Length > 2 && !region.EnglishName.Contains("Unknown", StringComparison.OrdinalIgnoreCase) ? region.EnglishName : null;
        }
        catch (ArgumentException)
        {
            // The AI made up a country, and then nothing is searched
            return null;
        }
    }
}

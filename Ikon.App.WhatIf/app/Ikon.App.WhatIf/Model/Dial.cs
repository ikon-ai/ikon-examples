/// <summary>The numbers a business is made of. Everything the simulation can be told is here, so this is the place to add a building block.</summary>
public enum Dial
{
    Visitors,
    RainKeeps,
    WarmBrings,
    WeekendBrings,
    Price,
    PriceSense,
    Items,
    ServeMinutes,
    Patience,
    Staff,
    WeekendStaff,
    Owners,
    Stations,
    Places,
    SitShare,
    StayLength,
    Sessions,
    GoodsCost,
    Stock,
    Wage,
    SideCosts,
    Rent,
    OtherCosts,
    StartCost,
    Life,
    SalesTax,
    IncomeTax,
    PartTime,
}

/// <summary>How a business serves people. Each has its own part in Simulator.</summary>
public enum Mode
{
    /// <summary>People come, wait in one line and are served: a kiosk, a cafe, a barber.</summary>
    Counter,

    /// <summary>A group comes at a fixed time and everybody needs a place: a class, a cruise, a tour, a show.</summary>
    Classes,

    /// <summary>People stay for nights: a campsite, a hotel.</summary>
    Stays,

    /// <summary>Work comes in at any hour and waits until somebody has done it: an online shop, a repair shop.</summary>
    Orders,
}

public enum Unit
{
    Count,
    Money,
    Percent,
    Minutes,
    Days,
    Nights,
    Years,
}

/// <param name="Least">Values outside Least to Most are refused, whoever gives them.</param>
/// <param name="Default">What is assumed when nobody says anything. Money has no default here, because it depends on the currency.</param>
/// <param name="IsYours">The owner decides it. The rest is how the world is.</param>
public sealed record DialInfo(Dial Dial, string Name, Unit Unit, double Least, double Most, double Step, double Default, bool IsYours)
{
    public bool IsWhole => Step >= 1 && Unit != Unit.Money;
}

public static class Dials
{
    private const double MostMoney = 1e9;

    public static readonly IReadOnlyList<DialInfo> All =
    [
        new(Dial.Visitors, "Customers who buy on an ordinary day", Unit.Count, 0, 3000, 1, 60, false),
        new(Dial.RainKeeps, "Stay away when it rains", Unit.Percent, 0, 100, 5, 20, false),
        new(Dial.WarmBrings, "More come when it is 5° warmer than usual", Unit.Percent, -80, 200, 5, 0, false),
        new(Dial.WeekendBrings, "More come at weekends", Unit.Percent, -100, 300, 5, 20, false),
        new(Dial.Price, "Price", Unit.Money, 0, MostMoney, 0, 0, true),
        new(Dial.PriceSense, "Fewer come when the price goes up by a tenth", Unit.Percent, 0, 60, 1, 8, false),
        new(Dial.Items, "Bought by one customer", Unit.Count, 1, 20, 0.1, 1, false),
        new(Dial.ServeMinutes, "Time to serve one customer", Unit.Minutes, 0.2, 2880, 0.5, 4, false),
        new(Dial.Patience, "How long people will wait", Unit.Minutes, 0.5, 600, 1, 10, false),
        new(Dial.Staff, "People working", Unit.Count, 1, 40, 1, 1, true),
        new(Dial.PartTime, "Part-timers among the people working, every other day", Unit.Count, 0, 20, 1, 0, true),
        new(Dial.WeekendStaff, "Extra people working at weekends", Unit.Count, 0, 20, 1, 0, true),
        new(Dial.Owners, "Owners among the people working, who take no wage", Unit.Count, 0, 20, 1, 1, true),
        new(Dial.Stations, "Can serve at the same time", Unit.Count, 1, 40, 1, 40, true),
        new(Dial.Places, "Seats", Unit.Count, 0, 400, 1, 0, true),
        new(Dial.SitShare, "Want to sit down", Unit.Percent, 0, 100, 5, 0, false),
        new(Dial.StayLength, "How long they stay", Unit.Minutes, 1, 600, 5, 30, false),
        new(Dial.Sessions, "Sessions a day", Unit.Count, 1, 16, 1, 3, true),
        new(Dial.GoodsCost, "Goods and supplies for one sale", Unit.Money, 0, MostMoney, 0, 0, false),
        new(Dial.Stock, "Ready to sell each day, 0 for as many as needed", Unit.Count, 0, 10000, 1, 0, true),
        new(Dial.Wage, "Wage for an hour", Unit.Money, 0, MostMoney, 0, 0, false),
        new(Dial.SideCosts, "Side costs on top of a wage", Unit.Percent, 0, 100, 1, 22, false),
        new(Dial.Rent, "Rent a month", Unit.Money, 0, MostMoney, 0, 0, false),
        new(Dial.OtherCosts, "Other bills a month", Unit.Money, 0, MostMoney, 0, 0, false),
        new(Dial.StartCost, "Paid once to get started", Unit.Money, 0, MostMoney, 0, 0, false),
        new(Dial.Life, "Years the starting cost is spread over", Unit.Years, 1, 30, 1, 5, false),
        new(Dial.SalesTax, "Sales tax inside the price", Unit.Percent, 0, 40, 0.5, 0, false),
        new(Dial.IncomeTax, "Tax on the profit", Unit.Percent, 0, 70, 1, 20, false),
    ];

    private static readonly Dictionary<Dial, DialInfo> ByDial = All.ToDictionary(d => d.Dial);

    private static readonly HashSet<Dial> OnlyClasses = [Dial.Sessions];
    private static readonly HashSet<Dial> NotInClasses = [Dial.ServeMinutes, Dial.Patience, Dial.Stations, Dial.SitShare, Dial.Stock, Dial.Items];
    private static readonly HashSet<Dial> NotInStays = [Dial.ServeMinutes, Dial.Patience, Dial.Stations, Dial.SitShare, Dial.Stock, Dial.Items];
    private static readonly HashSet<Dial> NotInOrders = [Dial.Places, Dial.SitShare, Dial.StayLength, Dial.Stock];

    /// <summary>What a dial is called and measured in for one kind of business.</summary>
    public static DialInfo Of(Dial dial, Mode mode)
    {
        var info = ByDial[dial];
        return (mode, dial) switch
        {
            (Mode.Classes, Dial.Visitors) => info with { Name = "People who want each session", Default = 10, Most = 400 },
            (Mode.Classes, Dial.Places) => info with { Name = "Places in each session", Least = 1, Default = 12 },
            (Mode.Classes, Dial.StayLength) => info with { Name = "Length of each session", Default = 60 },
            (Mode.Classes, Dial.Price) => info with { Name = "Price of each session" },
            (Mode.Classes, Dial.GoodsCost) => info with { Name = "Costs for each person who comes" },
            (Mode.Classes, Dial.Staff) => info with { Name = "People working in each session" },
            (Mode.Stays, Dial.Visitors) => info with { Name = "Ask for a place on an ordinary day", Default = 5, Step = 0.5, Most = 400 },
            (Mode.Stays, Dial.Places) => info with { Name = "Places to stay", Least = 1, Default = 10 },
            (Mode.Stays, Dial.StayLength) => info with { Name = "Nights in one stay", Unit = Unit.Nights, Least = 1, Most = 30, Step = 0.5, Default = 2 },
            (Mode.Stays, Dial.Price) => info with { Name = "Price of a night" },
            (Mode.Stays, Dial.GoodsCost) => info with { Name = "Costs of each night" },
            (Mode.Orders, Dial.Visitors) => info with { Name = "Orders on an ordinary day", Default = 12, Step = 0.5 },
            (Mode.Orders, Dial.ServeMinutes) => info with { Name = "Work on one order", Default = 20, Step = 1 },
            (Mode.Orders, Dial.Patience) => info with { Name = "Days until people cancel", Unit = Unit.Days, Least = 0.5, Most = 90, Step = 0.5, Default = 5 },
            (Mode.Orders, Dial.Items) => info with { Name = "Things in one order" },
            _ => info,
        };
    }

    /// <summary>The dials that matter to one kind of business.</summary>
    public static IEnumerable<Dial> For(Mode mode) => All.Select(d => d.Dial).Where(d => mode switch
    {
        Mode.Classes => !NotInClasses.Contains(d),
        Mode.Stays => !NotInStays.Contains(d) && !OnlyClasses.Contains(d),
        Mode.Orders => !NotInOrders.Contains(d) && !OnlyClasses.Contains(d),
        _ => !OnlyClasses.Contains(d),
    });

    /// <summary>The dials that have a card. How long something lasts says nothing when nothing was bought, nor part time when only owners work.</summary>
    public static IEnumerable<Dial> On(Business business) => For(business.Mode).Where(d => business.Dials.ContainsKey(d) && (d != Dial.Life || business[Dial.StartCost] > 0) && (d != Dial.PartTime || business[Dial.PartTime] > 0 || business[Dial.Staff] > business[Dial.Owners]));

    /// <summary>How many of its cards and kept changes are guesses.</summary>
    public static int Guessed(Business business) => On(business).Count(d => business.Dials[d].Basis == Basis.Guess) + business.Twists.Count(t => t.IsGuess);

    /// <summary>A value that the simulation can use, or null.</summary>
    public static double? Allowed(Dial dial, Mode mode, double value)
    {
        var info = Of(dial, mode);

        if (!double.IsFinite(value))
        {
            return null;
        }

        var kept = Math.Clamp(value, info.Least, info.Most);
        return info.IsWhole ? Math.Round(kept, MidpointRounding.AwayFromZero) : kept;
    }
}

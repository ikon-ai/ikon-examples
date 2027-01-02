/// <summary>The businesses that come with the app. The first one is on the page when it opens.</summary>
public static class Examples
{
    private const string WeatherNote = "NASA POWER, daily weather 2016 to 2025";

    public static readonly IReadOnlyList<(string Words, Business Business)> All =
    [
        ("An ice cream kiosk on the beach in Hanko, open June to August, two of us working", Kiosk()),
        ("A barber shop in Porto with two chairs. Haircuts are 16 euros", Barber()),
        ("A campsite in Lofoten with 14 pitches, open from June to the end of August", Camp()),
        ("An online tea shop in Utrecht. I pack the orders myself at one table", Tea()),
    ];

    private static Business Kiosk() => Make("Kesäkiska", Mode.Counter, new Look(Premises.Kiosk, Ground.Beach, Goods.IceCream, 0, 1), "Hanko", 59.82, 22.97, (6, 1), (8, 31), 11, 20, CrowdShape.Afternoon,
        new([.47, .4, .33, .29, .23, .28, .38, .42, .37, .49, .52, .51], [-.6, -.5, 1.8, 6.3, 12.4, 17.6, 20.3, 19.7, 15.7, 9.6, 4.8, 1.6], 3.3, .3, Basis.Public, WeatherNote, PowerLink(59.82, 22.97)),
        [
            (Dial.Visitors, Guess(170, 80, 270)), (Dial.RainKeeps, Guess(65, 45, 80)), (Dial.WarmBrings, Guess(35, 15, 60)), (Dial.WeekendBrings, Guess(40, 20, 70)),
            (Dial.Price, Guess(4, 3.5, 4.5)), (Dial.PriceSense, Guess(8, 4, 14)), (Dial.Items, Guess(1.3, 1.1, 1.6)), (Dial.ServeMinutes, Guess(4.2, 3, 5.5)), (Dial.Patience, Guess(9, 6, 13)),
            (Dial.Staff, Assumption.Said(2, "two of us working")), (Dial.Owners, Guess(2, 2, 2)), (Dial.GoodsCost, Guess(1.2, .9, 1.6)), (Dial.Wage, Guess(13, 12, 15)), (Dial.SideCosts, Guess(22, 20, 26)),
            (Dial.Rent, Guess(1900, 1200, 2900)), (Dial.OtherCosts, Guess(700, 450, 1100)), (Dial.StartCost, Guess(9000, 6000, 15000)), (Dial.Life, Guess(5, 3, 8)), (Dial.SalesTax, Guess(13.5, 13.5, 13.5)), (Dial.IncomeTax, Guess(20, 20, 20)),
        ], Said("open June to August"), 3);

    private static Business Barber() => Make("Dois Pentes", Mode.Counter, new Look(Premises.Salon, Ground.Street, Goods.Haircut, 3, 2), "Porto", 41.15, -8.61, (1, 1), (12, 31), 10, 19, CrowdShape.AfterWork,
        new([.42, .37, .45, .43, .34, .26, .09, .08, .23, .42, .51, .48], [13.7, 14.7, 15.4, 17.5, 20, 21.9, 24.7, 25.1, 23.6, 21.1, 16.7, 14.6], 2.8, .55, Basis.Public, WeatherNote, PowerLink(41.15, -8.61)),
        [
            (Dial.Visitors, Guess(20, 12, 28)), (Dial.RainKeeps, Guess(15, 5, 25)), (Dial.WarmBrings, Guess(0, 0, 0)), (Dial.WeekendBrings, Guess(60, 30, 90)),
            (Dial.Price, Assumption.Said(16, "Haircuts are 16 euros")), (Dial.PriceSense, Guess(9, 5, 15)), (Dial.Items, Guess(1, 1, 1)), (Dial.ServeMinutes, Guess(30, 25, 38)), (Dial.Patience, Guess(35, 20, 50)),
            (Dial.Staff, Guess(2, 2, 2)), (Dial.Owners, Guess(1, 1, 1)), (Dial.Stations, Assumption.Said(2, "two chairs")), (Dial.GoodsCost, Guess(.8, .5, 1.5)), (Dial.Wage, Guess(6.5, 5.5, 8)), (Dial.SideCosts, Guess(24, 23, 26)),
            (Dial.Rent, Guess(950, 650, 1400)), (Dial.OtherCosts, Guess(380, 250, 550)), (Dial.StartCost, Guess(0, 0, 0)), (Dial.Life, Guess(5, 5, 5)), (Dial.SalesTax, Guess(23, 23, 23)), (Dial.IncomeTax, Guess(20, 17, 25)),
        ], Guess(0, 0, 0), 3) with { OpenOn = [false, false, true, true, true, true, true] };

    private static Business Camp() => Make("Nordlys Camp", Mode.Stays, new Look(Premises.Camp, Ground.Mountain, Goods.Suitcase, 6, 1), "Lofoten", 68.15, 13.8, (6, 1), (8, 31), 8, 20, CrowdShape.Even,
        new([.64, .68, .66, .54, .52, .52, .44, .59, .6, .64, .68, .67], [2.3, 2.3, 2.2, 4, 7.2, 11.1, 14.3, 14.1, 11.9, 7.9, 5.3, 3.6], 2.6, .43, Basis.Public, WeatherNote, PowerLink(68.15, 13.8)),
        [
            (Dial.Visitors, Guess(4, 2, 5.5)), (Dial.RainKeeps, Guess(35, 20, 50)), (Dial.WarmBrings, Guess(20, 5, 35)), (Dial.WeekendBrings, Guess(25, 10, 40)),
            (Dial.Price, Guess(350, 280, 420)), (Dial.PriceSense, Guess(7, 3, 12)), (Dial.Places, Assumption.Said(14, "14 pitches")), (Dial.StayLength, Guess(1.8, 1.4, 2.4)),
            (Dial.Staff, Guess(1, 1, 1)), (Dial.Owners, Guess(1, 1, 1)), (Dial.GoodsCost, Guess(25, 15, 45)), (Dial.Wage, Guess(210, 195, 240)), (Dial.SideCosts, Guess(14, 14, 20)),
            (Dial.Rent, Guess(18000, 9000, 30000)), (Dial.OtherCosts, Guess(9000, 6000, 14000)), (Dial.StartCost, Guess(40000, 20000, 80000)), (Dial.Life, Guess(8, 5, 12)), (Dial.SalesTax, Guess(12, 12, 12)), (Dial.IncomeTax, Guess(22, 22, 22)),
        ], Said("open from June to the end of August"), 3) with { Currency = "NOK" };

    private static Business Tea() => Make("Theetafel", Mode.Orders, new Look(Premises.Workshop, Ground.Street, Goods.Parcel, 4, 6), "Utrecht", 52.09, 5.12, (1, 1), (12, 31), 9, 15, CrowdShape.Online,
        new([.49, .46, .38, .35, .37, .4, .43, .39, .42, .48, .51, .48], [6, 7.8, 10.9, 14.2, 18.5, 22.1, 23.1, 23.7, 20.9, 15.9, 9.9, 6.9], 3.5, .4, Basis.Public, WeatherNote, PowerLink(52.09, 5.12)),
        [
            (Dial.Visitors, Guess(12, 5, 16)), (Dial.RainKeeps, Guess(0, 0, 0)), (Dial.WarmBrings, Guess(-10, -20, 0)), (Dial.WeekendBrings, Guess(10, 0, 25)),
            (Dial.Price, Guess(14, 11, 18)), (Dial.PriceSense, Guess(12, 7, 20)), (Dial.Items, Guess(1.8, 1.4, 2.4)), (Dial.ServeMinutes, Guess(17, 12, 24)), (Dial.Patience, Guess(4, 3, 7)),
            (Dial.Staff, Assumption.Said(1, "I pack the orders myself")), (Dial.Owners, Guess(1, 1, 1)), (Dial.Stations, Assumption.Said(1, "one table")), (Dial.GoodsCost, Guess(5.5, 4, 7.5)), (Dial.Wage, Guess(16, 14.5, 19)), (Dial.SideCosts, Guess(28, 24, 32)),
            (Dial.Rent, Guess(450, 250, 800)), (Dial.OtherCosts, Guess(520, 300, 900)), (Dial.StartCost, Guess(2500, 1000, 5000)), (Dial.Life, Guess(5, 3, 8)), (Dial.SalesTax, Guess(9, 9, 9)), (Dial.IncomeTax, Guess(30, 25, 37)),
        ], Guess(0, 0, 0), 3) with { OpenOn = [false, true, true, true, true, true, false] };

    /// <summary>The records that a climate is counted from.</summary>
    public static string PowerLink(double latitude, double longitude) => string.Create(CultureInfo.InvariantCulture, $"https://power.larc.nasa.gov/api/temporal/daily/point?parameters=T2M_MAX,PRECTOTCORR&community=AG&latitude={latitude:0.##}&longitude={longitude:0.##}&start=20160101&end=20251231&format=JSON");

    private static Assumption Guess(double value, double low, double high) => Assumption.Guess(value, low, high);

    private static Assumption Said(string words) => Assumption.Said(0, words);

    private static Business Make(string name, Mode mode, Look look, string town, double latitude, double longitude, (int Month, int Day) from, (int Month, int Day) to, int opens, int closes, CrowdShape crowd, Climate climate, (Dial Dial, Assumption Value)[] dials, Assumption season, ulong seed)
    {
        var known = dials.ToDictionary(d => d.Dial, d => d.Value);
        return new Business
        {
            Name = name, Mode = mode, Look = look, Currency = "EUR", Town = town, From = new DateOnly(2027, from.Month, from.Day), To = new DateOnly(2027, to.Month, to.Day), Season = season,
            OpenOn = [true, true, true, true, true, true, true], Opens = opens * 60, Closes = closes * 60, Crowd = crowd, Dials = known, Anchor = new Anchor(known[Dial.Price].Value, opens * 60, closes * 60), Climate = climate, Seed = seed,
        };
    }
}

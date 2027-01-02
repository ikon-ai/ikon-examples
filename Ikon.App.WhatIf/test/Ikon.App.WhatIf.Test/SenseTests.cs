/// <summary>Numbers that the AI gave for real descriptions, and whether what comes out makes sense.</summary>
public class SenseTests
{
    private static readonly DateOnly Spring = new(2027, 1, 1), Winter = new(2027, 12, 31), June = new(2027, 6, 1), August = new(2027, 8, 31);

    private static Business SaunaBoat => Given.Make(Mode.Classes, June, August, 17 * 60, 22 * 60,
        (Dial.Visitors, 8), (Dial.RainKeeps, 10), (Dial.WarmBrings, 5), (Dial.WeekendBrings, 30), (Dial.Price, 30), (Dial.PriceSense, 20), (Dial.Staff, 1), (Dial.Owners, 1), (Dial.Places, 8), (Dial.StayLength, 120), (Dial.Sessions, 2),
        (Dial.GoodsCost, 4), (Dial.Wage, 18), (Dial.SideCosts, 20), (Dial.Rent, 300), (Dial.OtherCosts, 600), (Dial.StartCost, 90000), (Dial.SalesTax, 25.5), (Dial.IncomeTax, 20)) with { Session = "cruise", Bought = "the boat" };

    private static Business Counter(int opens, int closes, params (Dial, double)[] dials) => Given.Make(Mode.Counter, Spring, Winter, opens * 60, closes * 60, dials);

    private static Business Orders(int opens, int closes, params (Dial, double)[] dials) => Given.Make(Mode.Orders, Spring, Winter, opens * 60, closes * 60, dials);

    public static TheoryData<string> Names => [.. All.Keys];

    private static readonly Dictionary<string, Business> All = new()
    {
        ["sauna boat"] = SaunaBoat,
        ["ice cream kiosk"] = Given.Make(Mode.Counter, June, August, 660, 1200, (Dial.Visitors, 170), (Dial.RainKeeps, 65), (Dial.Price, 4), (Dial.Items, 1.3), (Dial.ServeMinutes, 4.2), (Dial.Patience, 9), (Dial.Staff, 2), (Dial.Owners, 2), (Dial.GoodsCost, 1.2), (Dial.Wage, 13), (Dial.Rent, 1900), (Dial.OtherCosts, 700), (Dial.StartCost, 9000), (Dial.SalesTax, 13.5), (Dial.IncomeTax, 20)),
        ["café"] = Counter(7, 18, (Dial.Visitors, 170), (Dial.Price, 3), (Dial.Items, 1.5), (Dial.ServeMinutes, 2), (Dial.Patience, 8), (Dial.Staff, 3), (Dial.Owners, 1), (Dial.Stations, 2), (Dial.Places, 20), (Dial.SitShare, 50), (Dial.StayLength, 30), (Dial.GoodsCost, 0.7), (Dial.Wage, 12.02), (Dial.SideCosts, 42), (Dial.Rent, 2200), (Dial.OtherCosts, 700), (Dial.StartCost, 40000), (Dial.SalesTax, 20)),
        ["falafel truck"] = Counter(11, 15, (Dial.Visitors, 70), (Dial.Price, 7), (Dial.Items, 1.2), (Dial.ServeMinutes, 2.5), (Dial.Patience, 8), (Dial.Staff, 2), (Dial.Owners, 2), (Dial.Stations, 2), (Dial.GoodsCost, 2.2), (Dial.Rent, 450), (Dial.OtherCosts, 500), (Dial.StartCost, 25000), (Dial.SalesTax, 7)),
        ["soup truck"] = Counter(11, 15, (Dial.Visitors, 70), (Dial.Price, 5), (Dial.ServeMinutes, 2), (Dial.Patience, 6), (Dial.Staff, 1), (Dial.Owners, 1), (Dial.GoodsCost, 1.5), (Dial.Rent, 600), (Dial.OtherCosts, 350), (Dial.StartCost, 25000), (Dial.SalesTax, 20)),
        ["barber"] = Counter(8, 20, (Dial.Visitors, 24), (Dial.Price, 500), (Dial.ServeMinutes, 30), (Dial.Patience, 30), (Dial.Staff, 3), (Dial.Owners, 1), (Dial.Stations, 3), (Dial.GoodsCost, 30), (Dial.Wage, 161.34), (Dial.SideCosts, 10), (Dial.Rent, 25000), (Dial.OtherCosts, 8000), (Dial.StartCost, 250000), (Dial.SalesTax, 16)),
        ["night stall"] = Counter(21, 27, (Dial.Visitors, 45), (Dial.Price, 8000), (Dial.Items, 1.2), (Dial.ServeMinutes, 3), (Dial.Patience, 10), (Dial.Staff, 2), (Dial.Owners, 1), (Dial.Stations, 2), (Dial.Places, 8), (Dial.SitShare, 85), (Dial.StayLength, 25), (Dial.GoodsCost, 2800), (Dial.Wage, 10700), (Dial.SideCosts, 10), (Dial.Rent, 600000), (Dial.OtherCosts, 300000), (Dial.StartCost, 15e6), (Dial.SalesTax, 10)),
        ["lighthouse"] = Given.Make(Mode.Stays, Spring, Winter, 480, 1200, (Dial.Visitors, 1), (Dial.Price, 240), (Dial.Places, 1), (Dial.StayLength, 2), (Dial.Staff, 1), (Dial.Owners, 1), (Dial.GoodsCost, 18), (Dial.Rent, 600), (Dial.OtherCosts, 450), (Dial.StartCost, 40000), (Dial.SalesTax, 10)),
        ["campsite"] = Given.Make(Mode.Stays, new DateOnly(2027, 5, 1), new DateOnly(2027, 9, 30), 480, 1200, (Dial.Visitors, 9), (Dial.Price, 45), (Dial.Places, 30), (Dial.StayLength, 3), (Dial.Staff, 2), (Dial.WeekendStaff, 1), (Dial.Owners, 1), (Dial.GoodsCost, 5), (Dial.Wage, 17.95), (Dial.SideCosts, 12), (Dial.Rent, 2000), (Dial.OtherCosts, 1500), (Dial.StartCost, 100000), (Dial.SalesTax, 13)),
        ["yoga studio"] = Given.Make(Mode.Classes, Spring, Winter, 540, 1200, (Dial.Visitors, 8), (Dial.Price, 15), (Dial.Places, 12), (Dial.Sessions, 3), (Dial.StayLength, 60), (Dial.Staff, 1), (Dial.Owners, 1), (Dial.GoodsCost, 0.3), (Dial.Rent, 320), (Dial.OtherCosts, 150), (Dial.SalesTax, 25.5)),
        ["bicycle repair"] = Orders(10, 19, (Dial.Visitors, 5), (Dial.Price, 3000), (Dial.ServeMinutes, 50), (Dial.Patience, 4), (Dial.Staff, 1), (Dial.Owners, 1), (Dial.Stations, 1), (Dial.GoodsCost, 600), (Dial.Rent, 100000), (Dial.OtherCosts, 30000), (Dial.StartCost, 1.5e6), (Dial.SalesTax, 10)),
        ["candles"] = Orders(18, 21, (Dial.Visitors, 5), (Dial.Price, 18), (Dial.Items, 1.5), (Dial.ServeMinutes, 12), (Dial.Patience, 5), (Dial.Staff, 1), (Dial.Owners, 1), (Dial.Stations, 1), (Dial.GoodsCost, 6), (Dial.OtherCosts, 120), (Dial.StartCost, 1500), (Dial.SalesTax, 20)),
        ["tuba tours"] = Orders(8, 17, (Dial.Visitors, 4), (Dial.Price, 90), (Dial.ServeMinutes, 60), (Dial.Patience, 14), (Dial.Staff, 2), (Dial.Owners, 2), (Dial.Stations, 2), (Dial.GoodsCost, 15), (Dial.Rent, 500), (Dial.OtherCosts, 700), (Dial.StartCost, 50000), (Dial.SalesTax, 8.1)),
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void Nobody_loses_more_than_everything_they_took_in(string name)
    {
        var business = All[name];
        var ledger = Simulator.Run(business, 5).Ledger;
        Assert.True(ledger.Till > 0);
        Assert.True(-ledger.Result < ledger.Till, $"{name} takes in {business.Money.Round(ledger.Till)} and is left with {business.Money.Round(ledger.Result)}");
    }

    /// <summary>What the AI made of "A second-hand bookshop with a small cafe corner in Turku, open all year, me and one part-timer".</summary>
    private static Draft Bookshop(params DraftNumber[] numbers) => new(true, false, "", Income.EachCustomer, Reached.AtAPlace, 70, 2, "", "", "Page & Pulla", Mode.Counter, "", "shelves", Premises.Shop, Ground.Street, Goods.Bag, CrowdShape.Even, 7, 4, "EUR", Trade.Bookshop, "FI", "Turku", 60.45, 22.27, 1, 1, 12, 31, "open all year",
        true, true, true, true, true, true, false, 10, 18, "",
        [
            .. numbers, new(Dial.Visitors, 70, 35, 130, ""), new(Dial.Price, 9, 5, 15, ""), new(Dial.Items, 1.5, 1, 3, ""), new(Dial.RainKeeps, 15, 5, 30, ""), new(Dial.WeekendBrings, 30, 0, 60, ""), new(Dial.ServeMinutes, 3, 2, 6, ""), new(Dial.Patience, 8, 4, 15, ""),
            new(Dial.Staff, 1, 1, 2, ""), new(Dial.PartTime, 1, 1, 1, "one part-timer"), new(Dial.WeekendStaff, 1, 0, 1, ""), new(Dial.Owners, 1, 1, 1, "me"), new(Dial.GoodsCost, 3.5, 2, 5, ""), new(Dial.Wage, 14, 12, 17, ""), new(Dial.SideCosts, 30, 25, 35, ""),
            new(Dial.Rent, 1600, 900, 2500, ""), new(Dial.OtherCosts, 500, 250, 900, ""), new(Dial.StartCost, 12000, 5000, 25000, ""), new(Dial.Life, 8, 4, 12, ""), new(Dial.SalesTax, 14, 10, 25.5, ""), new(Dial.IncomeTax, 20, 15, 30, ""),
        ]);

    private const string BookshopWords = "A second-hand bookshop with a small cafe corner in Turku, open all year, me and one part-timer";

    [Fact]
    public void A_second_hand_bookshop_is_no_goldmine()
    {
        var shop = Drafting.Make(Bookshop(), BookshopWords, new DateOnly(2026, 12, 25));
        var ledger = Simulator.Run(shop, 5).Ledger;
        Assert.InRange(ledger.Till, 40_000_00, 130_000_00);
        Assert.InRange(ledger.Result, -40_000_00, 25_000_00);
    }

    [Fact]
    public void Two_people_work_and_one_of_them_part_time()
    {
        var shop = Drafting.Make(Bookshop(), BookshopWords, new DateOnly(2026, 12, 25));
        Assert.Equal((2, 1, 1, 0), (shop[Dial.Staff], shop[Dial.Owners], shop[Dial.PartTime], shop[Dial.WeekendStaff]));
        Assert.Equal((Basis.Said, Basis.Said), (shop.Dials[Dial.Staff].Basis, shop.Dials[Dial.PartTime].Basis));

        // The part-timer is paid for about half of what a full-timer is, and the owner for nothing
        var part = Simulator.Run(shop, 5).Ledger.Wages;
        var full = Simulator.Run(shop.With(Dial.PartTime, Assumption.Said(0)), 5).Ledger.Wages;
        Assert.InRange((double)part / full, 0.45, 0.55);
        Assert.Equal([1, 2], new[] { 0, 1 }.Select(d => Simulator.StaffOn(shop, shop.From.AddDays(d))).Order());
    }

    [Fact]
    public void What_the_person_said_is_not_lowered()
    {
        var shop = Drafting.Make(Bookshop(new DraftNumber(Dial.Visitors, 70, 70, 70, "70 customers a day")), $"{BookshopWords}, 70 customers a day", new DateOnly(2026, 12, 25));
        Assert.Equal((70, Basis.Said), (shop[Dial.Visitors], shop.Dials[Dial.Visitors].Basis));
    }

    [Theory]
    [InlineData(Mode.Classes, 10, 0, 60, 5)]
    [InlineData(Mode.Stays, 10, 0, 2, 2.5)]
    public void A_guess_never_fills_every_place(Mode mode, double places, double least, double stay, double most)
    {
        var dials = Dials.For(mode).ToDictionary(d => d, d => Assumption.Guess(Dials.Of(d, mode).Default, 0, 0));
        (dials[Dial.Places], dials[Dial.StayLength], dials[Dial.Visitors]) = (Assumption.Said(places), Assumption.Said(stay), Assumption.Guess(200, 100, 400));
        Caution.Apply(dials, mode, Trade.Other);
        Assert.InRange(dials[Dial.Visitors].Value, least + 0.1, most);
        Assert.True(dials[Dial.Visitors].Low <= dials[Dial.Visitors].Value && dials[Dial.Visitors].High <= dials[Dial.Visitors].Value * 1.4 + 1e-9);
    }

    [Fact]
    public void The_ready_businesses_are_as_careful_as_a_guess()
    {
        Trade[] trades = [Trade.IceCreamKiosk, Trade.Hairdresser, Trade.Campsite, Trade.OnlineShop];
        Assert.Equal(Examples.All.Count, trades.Length);
        Assert.All(Examples.All.Zip(trades), e =>
        {
            var dials = e.First.Business.Dials.ToDictionary();
            dials.TryAdd(Dial.PartTime, Assumption.Said(0));
            Caution.Apply(dials, e.First.Business.Mode, e.Second);
            Assert.Equal(dials[Dial.Visitors].Value, e.First.Business[Dial.Visitors]);
        });
    }

    [Fact]
    public void What_was_bought_is_spread_over_the_years_it_lasts()
    {
        var boat = SaunaBoat;
        Assert.Equal(18000_00, Simulator.Run(boat, 1).Ledger.Start);
        Assert.Equal(9000_00, Simulator.Run(boat.With(Dial.Life, Assumption.Said(10)), 1).Ledger.Start);
    }

    [Fact]
    public void How_long_something_lasts_has_a_card_only_when_something_was_bought()
    {
        var boat = SaunaBoat.With(Dial.Life, Assumption.Said(5));
        Assert.Contains(Dial.Life, Dials.On(boat));
        Assert.DoesNotContain(Dial.Life, Dials.On(boat.With(Dial.StartCost, Assumption.Said(0))));
    }

    [Fact]
    public void A_loss_names_what_costs_most()
    {
        // Half empty, so that the boat can't be paid
        var boat = SaunaBoat.With(Dial.Visitors, Assumption.Said(3));
        var result = Simulator.Run(boat, 1);
        Assert.True(result.Ledger.Result < 0);
        Assert.Contains("€18,000", Telling.Plain(boat, result, null), StringComparison.Ordinal);
        Assert.Contains(Facts.Of(boat, result), f => f.Name.EndsWith("biggest_cost", StringComparison.Ordinal) && f.Text == "€18,000");

        var hired = boat.With(Dial.Owners, Assumption.Said(0)).With(Dial.StartCost, Assumption.Said(100));
        var paid = Simulator.Run(hired, 1);
        Assert.Contains(hired.Money.Round(paid.Ledger.Wages), Telling.Plain(hired, paid, null), StringComparison.Ordinal);
        Assert.DoesNotContain(Facts.Of(Given.Kiosk(), Simulator.Run(Given.Kiosk(), 1)), f => f.Name.EndsWith("biggest_cost", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Cruise", "cruise", "Cruises a day")]
    [InlineData("class", "class", "Classes a day")]
    [InlineData("party", "party", "Parties a day")]
    [InlineData("two hour trip", "session", "Sessions a day")]
    [InlineData("<b>", "session", "Sessions a day")]
    [InlineData("", "session", "Sessions a day")]
    [InlineData(null, "session", "Sessions a day")]
    public void A_group_comes_for_what_the_business_calls_it(string? given, string word, string label)
    {
        var business = SaunaBoat with { Session = Nouns.Session(given) };
        Assert.Equal((word, label, $"Places in each {word}"), (business.Session, Words.ShortName(Dial.Sessions, business), Words.Name(Dial.Places, business)));
    }

    [Fact]
    public void A_cruise_is_never_called_a_class_or_a_session()
    {
        var boat = SaunaBoat;
        Assert.All(Dials.For(boat.Mode).SelectMany(d => new[] { Words.Name(d, boat), Words.ShortName(d, boat) }), n => Assert.DoesNotMatch("(?i)class|session|mat\\b", n));
        Assert.Equal("Cruises a day 2 → 3", new Change.OfDial(Dial.Sessions, How.Add, 1, Basis.Said).Say(boat));
    }

    [Theory]
    [InlineData("the boat", "the boat")]
    [InlineData("Coffee machine", "the coffee machine")]
    [InlineData("the boat, 90000", "")]
    [InlineData("", "")]
    public void What_was_bought_has_a_plain_name_or_none(string given, string name) => Assert.Equal(name, Nouns.Start(given));

    [Theory]
    [InlineData(1, -8, true, "Snow all January", "No snow all January")]
    [InlineData(1, 4, false, "Rain all January", "No rain all January")]
    public void What_falls_on_freezing_days_is_snow(int month, double warmth, bool isSnowy, string wet, string dry)
    {
        var cabins = Given.Make(Mode.Stays, new DateOnly(2027, 12, 1), new DateOnly(2028, 3, 31), 540, 1020);
        cabins = cabins with { Climate = cabins.Climate with { Warmth = [.. Enumerable.Repeat(warmth, 12)] } };
        var (from, to) = (new DateOnly(2028, month, 1), new DateOnly(2028, month, 31));
        Assert.Equal(isSnowy, cabins.Climate.IsSnowy(from, to));
        Assert.Equal((wet, dry), (Say(TwistKind.Rain), Say(TwistKind.Dry)));
        Assert.Equal(isSnowy, Words.Name(Dial.RainKeeps, cabins).Contains("snow", StringComparison.Ordinal));

        string Say(TwistKind kind) => new Change.OfDays(new Twist(kind, from, to), Basis.Said).Say(cabins);
    }

    [Fact]
    public void Props_belong_to_their_trade_and_a_boat_is_on_the_water()
    {
        var mats = new Look(Premises.Studio, Ground.Park, Goods.Mat, 0, 0);
        Assert.Equal(Goods.Mat, mats.Fit(Mode.Classes, Trade.YogaStudio).Goods);
        Assert.NotEqual(Goods.Mat, mats.Fit(Mode.Classes).Goods);
        Assert.NotEqual(Goods.Mat, (mats with { Premises = Premises.Boat }).Fit(Mode.Classes, Trade.YogaStudio).Goods);
        var chairs = new Look(Premises.Salon, Ground.Street, Goods.Haircut, 0, 0);
        Assert.Equal(Goods.Haircut, chairs.Fit(Mode.Counter, Trade.Hairdresser).Goods);
        Assert.NotEqual(Goods.Haircut, chairs.Fit(Mode.Counter, Trade.PetGrooming).Goods);
        Assert.Equal(Ground.Water, (mats with { Premises = Premises.Boat }).Fit(Mode.Classes).Ground);
        Assert.NotEqual(Ground.Water, (mats with { Ground = Ground.Water }).Fit(Mode.Classes).Ground);
    }
}

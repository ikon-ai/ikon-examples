public class SeasonTests
{
    private static readonly Business Shop = Given.Make(Mode.Orders, new DateOnly(2027, 1, 1), new DateOnly(2027, 6, 30), 9 * 60, 16 * 60, (Dial.Visitors, 14), (Dial.ServeMinutes, 25), (Dial.Patience, 4), (Dial.Staff, 1), (Dial.Owners, 0), (Dial.Price, 39.9), (Dial.GoodsCost, 17.33), (Dial.Wage, 21.7), (Dial.Rent, 333.33), (Dial.SalesTax, 25.5), (Dial.IncomeTax, 20)) with { OpenOn = [false, true, true, true, true, true, false] };
    private static readonly Business Yoga = Given.Make(Mode.Classes, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 8 * 60, 20 * 60, (Dial.Visitors, 11), (Dial.Places, 12), (Dial.StayLength, 60), (Dial.Sessions, 4), (Dial.Price, 15), (Dial.Owners, 0), (Dial.Wage, 30), (Dial.Rent, 1200), (Dial.SalesTax, 10));
    private static readonly Business Camp = Given.Make(Mode.Stays, new DateOnly(2027, 5, 15), new DateOnly(2027, 9, 15), 8 * 60, 20 * 60, (Dial.Visitors, 9), (Dial.Places, 20), (Dial.StayLength, 2.5), (Dial.Price, 28), (Dial.GoodsCost, 2.5), (Dial.Rent, 1500), (Dial.SalesTax, 14));

    public static TheoryData<string> All => ["kiosk", "stock", "seats", "orders", "classes", "stays"];

    private static Business Of(string name) => name switch
    {
        "kiosk" => Given.Kiosk((Dial.StartCost, 1234.56), (Dial.Owners, 1)),
        "stock" => Given.Kiosk((Dial.Stock, 120), (Dial.Items, 1.4)),
        "seats" => Given.Kiosk((Dial.Places, 6), (Dial.SitShare, 60), (Dial.StayLength, 25)),
        "orders" => Shop,
        "classes" => Yoga,
        _ => Camp,
    };

    [Theory]
    [MemberData(nameof(All))]
    public void The_money_adds_up_to_the_cent_and_nobody_goes_missing(string name)
    {
        var business = Of(name);
        var result = Simulator.Run(business, 5);
        var ledger = result.Ledger;
        Assert.Equal(ledger.Till, result.Days.Sum(d => d.Till));
        Assert.Equal(ledger.BeforeTax, result.Days.Sum(d => d.Result));
        Assert.Equal(ledger.Till, ledger.SalesTax + ledger.Goods + ledger.Wages + ledger.Rent + ledger.Other + ledger.Start + ledger.IncomeTax + ledger.Result);
        Assert.Equal(result.Came, result.Served + result.Lost + result.Unfinished);
        Assert.True(result.Served > 0);
        Assert.True(name == "orders" || result.Unfinished == 0);
    }

    [Theory]
    [InlineData(Mode.Counter)]
    [InlineData(Mode.Orders)]
    [InlineData(Mode.Stays)]
    public void As_many_come_in_a_day_as_the_card_says(Mode mode)
    {
        var business = Given.Make(mode, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 9 * 60, 15 * 60, (Dial.Visitors, 40), (Dial.ServeMinutes, 2), (Dial.Patience, 9), (Dial.Staff, 2), (Dial.Places, 200), (Dial.StayLength, 2), (Dial.Price, 10));
        var aDay = Enumerable.Range(1, 10).Average(seed => Simulator.Run(business, (ulong)seed).Came / 365.0);
        Assert.InRange(aDay, 39, 41);
    }

    [Theory]
    [MemberData(nameof(All))]
    public void The_same_seed_gives_the_same_season_and_the_watched_day_is_that_day(string name)
    {
        var business = Of(name);
        var first = Simulator.Run(business, 11);

        for (var day = 20; day < 27; day++)
        {
            var again = Simulator.Run(business, 11, watch: day);
            Assert.Equal(first.Days, again.Days);
            Assert.Equal(first.Ledger, again.Ledger);
            var shown = again.Days[day];
            var arrived = again.Watched.Where(v => v.Arrives is >= 0 and < 1440).ToList();
            Assert.Equal(shown.Came, arrived.Count);
            Assert.Equal(shown.Till, again.Watched.Sum(v => v.Paid));
            Assert.Equal(shown.Lost, again.Watched.Count(v => v.Fate is not (Fate.Served or Fate.Unfinished)));
        }

        Assert.NotEqual(first.Ledger.Till, Simulator.Run(business, 12).Ledger.Till);
    }

    [Fact]
    public void A_change_meets_the_same_people_under_the_same_sky()
    {
        var now = Simulator.Run(Given.Kiosk(), 3, watch: 40);
        var more = Simulator.Run(Given.Kiosk((Dial.Staff, 3), (Dial.Owners, 2)), 3, watch: 40);
        var dearer = Simulator.Run(Given.Kiosk() with { Dials = new Dictionary<Dial, Assumption>(Given.Kiosk().Dials) { [Dial.Price] = Assumption.Said(5) } }, 3, watch: 40);
        Assert.Equal(now.Days.Select(d => d.Weather), more.Days.Select(d => d.Weather));
        Assert.Equal(now.Watched.Select(v => (v.Who, v.Arrives)).Order(), more.Watched.Select(v => (v.Who, v.Arrives)).Order());

        // A higher price keeps some of them away and brings nobody new
        var people = now.Watched.Select(v => (v.Who, v.Arrives)).ToHashSet();
        Assert.True(dearer.Watched.Count < now.Watched.Count);
        Assert.All(dearer.Watched, v => Assert.Contains((v.Who, v.Arrives), people));
    }

    [Fact]
    public void Opening_earlier_leaves_the_later_days_as_they_were()
    {
        var june = Given.Kiosk();
        var may = june with { From = new DateOnly(2027, 5, 1) };
        var late = Simulator.Run(may, 9).Days.Skip(31).ToList();
        Assert.Equal(Simulator.Run(june, 9).Days.Select(d => (d.Date, d.Weather.IsRainy)), late.Select(d => (d.Date, d.Weather.IsRainy)));
    }

    [Fact]
    public void A_price_rise_of_a_tenth_keeps_away_as_many_as_the_dial_says()
    {
        var before = Given.Kiosk((Dial.Visitors, 1000), (Dial.PriceSense, 12), (Dial.Patience, 600));
        var after = before with { Dials = new Dictionary<Dial, Assumption>(before.Dials) { [Dial.Price] = Assumption.Said(3.85) } };
        Assert.Equal(0.88, Simulator.Run(after, 2).Came / (double)Simulator.Run(before, 2).Came, 0.01);
    }

    [Fact]
    public void Two_servers_with_one_chair_serve_no_more_than_one()
    {
        var one = Simulator.Run(Given.Kiosk((Dial.Staff, 1)), 4);
        var twoAndOneChair = Simulator.Run(Given.Kiosk((Dial.Staff, 2), (Dial.Stations, 1)), 4);
        Assert.Equal(one.Served, twoAndOneChair.Served);
    }

    [Fact]
    public void What_is_made_and_not_sold_is_paid_for()
    {
        var result = Simulator.Run(Given.Kiosk((Dial.Stock, 400)), 6);
        Assert.Equal(400L * 110 * result.Days.Count, result.Ledger.Goods);
        Assert.Contains(Simulator.Run(Given.Kiosk((Dial.Stock, 60)), 6).Days, d => d.SoldOut > 0);
    }

    [Fact]
    public void Rain_all_July_is_rain_on_every_day_of_July_and_on_no_other_new_one()
    {
        var july = new Twist(TwistKind.Rain, new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 31));
        var dry = Simulator.Run(Given.Kiosk(), 8);
        var wet = Simulator.Run(Given.Kiosk() with { Twists = [july] }, 8);
        Assert.All(wet.Days.Where(d => d.Date.Month == 7), d => Assert.True(d.Weather.IsRainy));
        Assert.Equal(dry.Days.Where(d => d.Date.Month == 6), wet.Days.Where(d => d.Date.Month == 6));
        Assert.True(wet.Came < dry.Came);
    }

    [Fact]
    public void A_wage_is_paid_for_everybody_but_the_owners()
    {
        var owners = Simulator.Run(Given.Kiosk(), 1);
        var hired = Simulator.Run(Given.Kiosk((Dial.Staff, 3), (Dial.Owners, 2)), 1);
        Assert.Equal(0, owners.Ledger.Wages);

        // Nine hours a day for 92 days, and a little after closing, at 16 euros and 22% of side costs
        Assert.InRange(hired.Ledger.Wages, 9 * 92 * 1952, 9 * 92 * 1952 * 1.03);
        Assert.InRange(owners.OwnerHours, 2 * 9 * 92, 2 * 9 * 92 * 1.03);
    }
}

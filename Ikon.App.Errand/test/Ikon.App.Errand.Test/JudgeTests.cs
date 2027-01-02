using static Trial;

public class JudgeTests
{
    [Theory]
    [InlineData(400, "", false, Met.Yes)]
    [InlineData(401, "", false, Met.No)]
    [InlineData(200, "Night", false, Met.Yes)]
    [InlineData(201, "Night", false, Met.No)]
    [InlineData(190, "Day", false, Met.Yes)]
    [InlineData(70, "Person", false, Met.No)]
    [InlineData(100, "Week", false, Met.CantTell)] // Nobody said what a week has to do with a weekend
    [InlineData(150, "Night", true, Met.CantTell)] // "From 150" can be more on the day
    [InlineData(250, "Night", true, Met.No)]
    public void A_price_is_counted_for_the_whole_errand(double number, string per, bool isFrom, Met met) =>
        Assert.Equal(met, Judge.Look(Price, Option(1, Fact("c2", "x", number, "€", per) with { IsFrom = isFrom })).Met);

    [Theory]
    [InlineData("1 to 8 guests", Met.Yes)]
    [InlineData("1 to 4 guests", Met.No)]
    public void Of_a_range_the_most_counts_for_room_enough(string value, Met met) =>
        Assert.Equal(met, Judge.Look(Beds, Option(1, Fact("c3", value, 1, "people"))).Met);

    [Theory]
    [InlineData("300 – 390 €", Met.Yes)]
    [InlineData("300 – 450 €", Met.CantTell)]
    public void A_range_of_prices_is_met_when_its_highest_is(string value, Met met) =>
        Assert.Equal(met, Judge.Look(Price, Option(1, Fact("c2", value, 300, "€"))).Met);

    [Fact]
    public void A_limit_for_one_night_is_compared_with_a_price_for_one_night()
    {
        var limit = Price with { Number = 100, Times = [new Times("Night", 1)] };
        Assert.Equal(new Verdict(Met.Yes, Fact("c2", "x", 88, "€", "Night"), ""), Judge.Look(limit, Option(1, Fact("c2", "x", 88, "€", "Night"))));
    }

    [Fact]
    public void Another_currency_isnt_compared() => Assert.Equal(Met.CantTell, Judge.Look(Price, Option(1, Fact("c2", "x", 100, "SEK"))).Met);

    [Fact]
    public void A_guess_decides_nothing() => Assert.Equal(Met.CantTell, Judge.Look(Dog, Option(1, Fact("c1", "Dogs", answer: Answer.Yes, trust: Trust.Guess))).Met);

    [Fact]
    public void Two_pages_that_disagree_leave_it_open() =>
        Assert.Equal(Met.CantTell, Judge.Look(Dog, Option(1, Fact("c1", "Yes", answer: Answer.Yes), Fact("c1", "No", answer: Answer.No, page: 2, id: 2))).Met);

    [Theory]
    [InlineData(61.34, 22.91, Met.Yes)] // Sastamala
    [InlineData(60.98, 25.66, Met.CantTell)] // Lahti, just within by the estimate
    [InlineData(60.17, 24.94, Met.CantTell)] // Helsinki, about two hours
    [InlineData(65.01, 25.47, Met.No)] // Oulu
    public void A_way_is_estimated_and_stays_open_near_the_limit(double lat, double lon, Met met) =>
        Assert.Equal(met, Judge.Look(Close, Option(1, Fact("c4", "x") with { Place = new Spot("x", lat, lon) })).Met);

    [Fact]
    public void A_choice_that_breaks_a_must_comes_after_one_that_is_open()
    {
        var broken = Option(1, Fact("c1", "No dogs", answer: Answer.No), Fact("c3", "6", 6, "people"), Fact("c2", "100", 100, "EUR"));
        var open = Option(2, Fact("c3", "6", 6, "people"));
        var dropped = Option(3, Fact("c1", "Dogs", answer: Answer.Yes)) with { Dropped = "a hotel" };
        var errand = Errand(Dog, Price, Beds) with { Options = [broken, open, dropped] };
        Assert.Equal([2, 1], Judge.Pick(errand).Select(o => o.Id));
    }
}

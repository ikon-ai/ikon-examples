public class RulesTests
{
    [Fact]
    public void A_walk_is_its_owners_alone_until_it_is_shared()
    {
        Assert.Equal(Part.Nobody, Access.Of("kim", "sam", [], isShared: false));
        Assert.Equal(Part.Watcher, Access.Of("kim", "sam", [], isShared: true));
        Assert.Equal(Part.Owner, Access.Of("sam", "sam", [], isShared: false));
    }

    [Fact]
    public void A_second_device_of_the_owner_films_without_being_the_owner()
    {
        Assert.Equal(Part.Helper, Access.Of("phone", "sam", ["phone"], isShared: false));
        Assert.True(Part.Helper < Part.Owner);
    }

    [Fact]
    public void Somebody_without_a_user_id_is_never_the_owner()
    {
        Assert.Equal(Part.Nobody, Access.Of("", "", [""], isShared: false));
        Assert.Equal(Part.Watcher, Access.Of("", "", [""], isShared: true));
    }

    [Theory]
    [InlineData("abc", "abc", 0, true)]
    [InlineData("abd", "abc", 0, false)]
    [InlineData(null, "abc", 0, false)]
    [InlineData("", "", 0, false)]
    [InlineData("abc", "abc", Access.MostHelpers, false)]
    public void The_code_lets_a_device_film_only_when_it_is_the_one_on_the_owners_screen(string? shown, string key, int helpers, bool lets) =>
        Assert.Equal(lets, Access.LetsIn(shown, key, helpers));

    [Theory]
    [InlineData(Use.Walk)]
    [InlineData(Use.Sample)]
    [InlineData(Use.Minute)]
    [InlineData(Use.Look)]
    [InlineData(Use.Line)]
    [InlineData(Use.Note)]
    [InlineData(Use.Check)]
    public void A_day_has_room_up_to_the_limit_and_not_past_it(Use use)
    {
        Assert.True(Limits.ADay(use) > 0);
        Assert.True(Limits.Allows(use, Limits.ADay(use)));
        Assert.False(Limits.Allows(use, Limits.ADay(use) + 1));
        Assert.NotEmpty(Limits.Enough(use));
    }

    // The worst day of one person, from the prices in data/pricing/usage_prices.json: a look is about 0.0045 USD, a spoken line at most 0.005,
    // a checked close-up 0.0002, a minute of listening 0.0007
    [Fact]
    public void The_worst_day_of_one_person_costs_a_few_dollars()
    {
        var worst = Limits.ADay(Use.Look) * 0.0045 + (Limits.ADay(Use.Line) + Limits.ADay(Use.Note)) * 0.005 + Limits.ADay(Use.Check) * 0.0002 + Limits.ADay(Use.Minute) * 0.0007;

        Assert.InRange(worst, 0.5, 3.5);
    }

    // "About Snag" and the spec say "90 days" in words, so the number here has to be the one they name
    [Fact]
    public void Walks_are_kept_ninety_days_unused() => Assert.Equal(90, Limits.KeptUnused.TotalDays);
}

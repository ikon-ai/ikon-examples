public class AllowanceTests
{
    private static readonly DateOnly Today = new(2026, 1, 5);

    [Fact]
    public void A_day_has_so_many_errands_and_the_next_day_begins_anew()
    {
        var used = new Allowance(Today, Limits.ErrandsPerDay, 0);
        Assert.NotNull(used.On(Today).WhyNotSend);
        Assert.Null((used with { Errands = Limits.ErrandsPerDay - 1 }).WhyNotSend);
        Assert.Null(used.On(Today.AddDays(1)).WhyNotSend);
    }

    [Fact]
    public void What_is_said_and_checked_has_a_limit_too_and_the_next_day_begins_anew()
    {
        var used = new Allowance(Today, 0, 0, Limits.SaysPerDay);
        Assert.NotNull(used.On(Today).WhyNotSay);
        Assert.Null((used with { Says = Limits.SaysPerDay - 1 }).WhyNotSay);
        Assert.Null(used.On(Today.AddDays(1)).WhyNotSay);
    }
}

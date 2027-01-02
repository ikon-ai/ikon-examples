/// <summary>Words about days, turned into dates by C#. The kiosk is open from Tuesday 1 June to Tuesday 31 August 2027.</summary>
public class DaysTests
{
    private static readonly AskedDays All = new(0, 0, 0, 0, Part.Whole, 0, Length.Days, [], 1);

    public static TheoryData<string, AskedDays, string, int, string, string> Said => new()
    {
        { "every weekend", All with { Weekdays = [6, 0] }, "Rain every weekend", 26, "2027-06-05", "2027-08-29" },
        { "every Monday", All with { Weekdays = [1] }, "Rain every Monday", 13, "2027-06-07", "2027-08-30" },
        { "every other weekend", All with { Weekdays = [0, 6], Every = 2 }, "Rain every other weekend", 14, "2027-06-05", "2027-08-29" },
        { "every other day", All with { Every = 2 }, "Rain every other day", 46, "2027-06-01", "2027-08-30" },
        { "every weekday", All with { Weekdays = [1, 2, 3, 4, 5] }, "Rain every weekday", 66, "2027-06-01", "2027-08-31" },
        { "all of June and July", All with { FromMonth = 6, ToMonth = 7 }, "Rain all June and July", 61, "2027-06-01", "2027-07-31" },
        { "all July", All with { FromMonth = 7 }, "Rain all July", 31, "2027-07-01", "2027-07-31" },
        { "every weekend in July", All with { FromMonth = 7, ToMonth = 7, Weekdays = [6, 0] }, "Rain every weekend in July", 9, "2027-07-03", "2027-07-31" },
        { "the first two weeks", All with { Part = Part.First, Count = 2, Length = Length.Weeks }, "Rain from 1 June to 14 June", 14, "2027-06-01", "2027-06-14" },
        { "the last ten days", All with { Part = Part.Last, Count = 10 }, "Rain from 22 August to 31 August", 10, "2027-08-22", "2027-08-31" },
        { "the last month", All with { Part = Part.Last, Count = 1, Length = Length.Months }, "Rain all August", 31, "2027-08-01", "2027-08-31" },
        { "the last weekend of July", All with { FromMonth = 7, Part = Part.Last, Count = 1, Length = Length.Weeks, Weekdays = [6, 0] }, "Rain from 24 July to 25 July", 2, "2027-07-24", "2027-07-25" },
        { "on 24 June", All with { FromMonth = 6, FromDay = 24 }, "Rain on 24 June", 1, "2027-06-24", "2027-06-24" },
        { "all season", All, "Rain all season", 92, "2027-06-01", "2027-08-31" },
    };

    [Theory]
    [MemberData(nameof(Said))]
    public void Words_about_days_become_dates(string words, AskedDays days, string says, int count, string first, string last)
    {
        var kiosk = Given.Kiosk();
        var change = Assert.Single(Make(words, days));
        var twist = Assert.IsType<Change.OfDays>(change).Twist;
        var covered = Enumerable.Range(0, kiosk.DaysLong).Select(i => kiosk.From.AddDays(i)).Where(twist.Covers).ToList();
        Assert.Equal((says, count, DateOnly.Parse(first, CultureInfo.InvariantCulture), DateOnly.Parse(last, CultureInfo.InvariantCulture)), (change.Say(kiosk), covered.Count, covered[0], covered[^1]));

        // The sky is really so on those days, and on the others it is as it was
        var now = Simulator.Run(kiosk, 3).Days;
        Assert.All(Simulator.Run(change.Apply(kiosk), 3).Days, (d, i) => Assert.Equal(twist.Covers(d.Date) || now[i].Weather.IsRainy, d.Weather.IsRainy));
    }

    [Fact]
    public void Days_outside_the_season_change_nothing() => Assert.Empty(Make("in October", All with { FromMonth = 10 }));

    [Theory]
    [InlineData(Goes.Up, 3, false)]
    [InlineData(Goes.Down, 3, true)]
    [InlineData(Goes.Up, 4, true)]
    [InlineData(Goes.Down, 4, false)]
    [InlineData(Goes.Unsaid, 3, true)]
    public void A_raise_never_lowers_a_number(Goes goes, double price, bool isMade) =>
        Assert.Equal(isMade, Asking.Make(new Asked(false, false, false, false, "", [new AskedChange(AskedKind.Dial, Dial.Price, How.Set, price, goes, "", All, 0, 0)]), Given.Kiosk(), "What if I raise it").Count == 1);

    [Fact]
    public void Opening_on_a_day_closes_no_other()
    {
        var shut = Given.Kiosk() with { OpenOn = [false, false, true, true, true, true, true] };
        var ask = new Asked(false, false, false, false, "", [new AskedChange(AskedKind.AlsoOpen, Dial.Staff, How.Set, 0, Goes.Unsaid, "", All with { Weekdays = [1] }, 0, 0)]);
        Assert.Equal([false, true, true, true, true, true, true], Assert.Single(Asking.Make(ask, shut, "What if I open on Mondays")).Apply(shut).OpenOn);
        Assert.Empty(Asking.Make(ask, Given.Kiosk(), "What if I close on Mondays"));
    }

    private static IReadOnlyList<Change> Make(string words, AskedDays days) =>
        Asking.Make(new Asked(false, false, false, false, "", [new AskedChange(AskedKind.Rain, Dial.Staff, How.Set, 0, Goes.Unsaid, "", days, 0, 0)]), Given.Kiosk(), $"What if it rains {words}");
}

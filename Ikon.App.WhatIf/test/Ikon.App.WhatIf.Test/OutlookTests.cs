public class OutlookTests
{
    private static Business KioskFor(int days)
    {
        var kiosk = Given.Kiosk();
        return kiosk with { To = kiosk.From.AddDays(days - 1) };
    }

    [Fact]
    public void A_change_that_only_costs_money_is_better_in_no_season()
    {
        var rent = new WhatIf([new Change.OfDial(Dial.Rent, How.Add, 500, Basis.Said)]);
        var outlook = Outlook.Of(KioskFor(7), rent, TimeSpan.Zero, CancellationToken.None);
        Assert.Equal(0, outlook.Better);
        Assert.Equal(outlook.Now.Seasons, outlook.Then!.Seasons);
        Assert.Equal(outlook.Now.Results.Order(), outlook.Now.Results);
        Assert.True(outlook.Now.Low <= outlook.Now.Middle && outlook.Now.Middle <= outlook.Now.High);
    }

    [Fact]
    public void A_wide_guess_makes_a_wide_range_and_weighs_most()
    {
        // In a shorter season the luck of single days hides the guess
        var sure = KioskFor(21);
        var unsure = sure.With(Dial.Visitors, Assumption.Guess(220, 60, 380)).With(Dial.OtherCosts, Assumption.Guess(250, 240, 260));
        var (narrow, wide) = (Outlook.Of(sure, null, TimeSpan.Zero, CancellationToken.None), Outlook.Of(unsure, null, TimeSpan.Zero, CancellationToken.None));
        Assert.True(wide.Now.High - wide.Now.Low > 2 * (narrow.Now.High - narrow.Now.Low));
        Assert.Equal([Dial.Visitors, Dial.OtherCosts], wide.Weights.Select(w => w.Dial));
        Assert.All(Enumerable.Range(0, 200), i => Assert.InRange(Outlook.Vary(unsure, (ulong)i)[Dial.Visitors], 60, 380));
    }

    [Fact]
    public void Somebody_who_is_hired_gets_a_wage_and_an_owner_who_leaves_is_no_longer_one()
    {
        var kiosk = Given.Kiosk();
        var hired = new Change.OfDial(Dial.Staff, How.Add, 1, Basis.Said).Apply(kiosk);
        var alone = new Change.OfDial(Dial.Staff, How.Set, 1, Basis.Said).Apply(kiosk);
        Assert.Equal((3, 2), (hired[Dial.Staff], hired[Dial.Owners]));
        Assert.Equal((1, 1), (alone[Dial.Staff], alone[Dial.Owners]));
    }

    [Fact]
    public void Nonsense_stays_within_what_can_be_simulated()
    {
        var far = new WhatIf([new Change.OfDial(Dial.Staff, How.Set, -5, Basis.Said), new Change.OfDial(Dial.Price, How.Times, double.PositiveInfinity, Basis.Said), new Change.OfDial(Dial.RainKeeps, How.Set, 900, Basis.Said)]).Apply(Given.Kiosk());
        Assert.Equal((1, 3.5, 100), (far[Dial.Staff], far[Dial.Price], far[Dial.RainKeeps]));
        Assert.True(Simulator.Run(far, 1).Came > 0);
    }

    [Fact]
    public void Undo_takes_back_a_whole_drag_and_survives_being_kept_in_a_file()
    {
        var first = Board.Of(Given.Kiosk());
        var drag = first with { WhatIf = new WhatIf([new Change.OfDays(new Twist(TwistKind.Rain, new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 31)), Basis.Said)]) };
        var history = History.Of(first).Add(drag, "Rain");

        for (var staff = 3; staff <= 5; staff++)
        {
            history = history.Add(drag with { WhatIf = drag.WhatIf.Turn(Dial.Staff, staff) }, "People working", isSameStep: staff > 3);
        }

        Assert.Equal(3, history.Steps.Count);
        var read = JsonSerializer.Deserialize<History>(JsonSerializer.Serialize(history))!;
        Assert.Equal(5, read.Now.Then![Dial.Staff]);
        Assert.Equal("People working", read.CanUndo);
        Assert.Equal(TwistKind.Rain, read.Undo().Now.Then!.Twists.Single().Kind);
        Assert.Equal(Simulator.Run(first.Business, 3).Ledger, Simulator.Run(read.Undo().Undo().Now.Business, 3).Ledger);
        Assert.Null(read.Undo().Undo().CanUndo);
    }

    public static TheoryData<int> Ready => [.. Enumerable.Range(0, Examples.All.Count)];

    [Theory]
    [MemberData(nameof(Ready))]
    public void Each_ready_business_lives_and_every_button_changes_something(int example)
    {
        var business = Examples.All[example].Business;
        var now = Simulator.Run(business, business.Seed);
        Assert.True(now.Served > 100);
        Assert.All(Ideas.For(business), idea => Assert.NotEqual(now.Days, Simulator.Run(idea.Change.Apply(business), business.Seed).Days));
    }

    [Fact]
    public void A_guess_is_as_often_too_low_as_too_high()
    {
        var business = Given.Kiosk().With(Dial.Rent, Assumption.Guess(1000, 900, 4000));
        var rents = Enumerable.Range(1, 4000).Select(seed => Outlook.Vary(business, (ulong)seed)[Dial.Rent]).ToList();
        Assert.InRange(rents.Count(r => r < 1000) / 4000.0, 0.47, 0.53);
        Assert.InRange(rents.Min(), 900, 920);
        Assert.InRange(rents.Max(), 3700, 4000);
    }
}

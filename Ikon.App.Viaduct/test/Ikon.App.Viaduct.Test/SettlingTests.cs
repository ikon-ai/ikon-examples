public class SettlingTests
{
    // Each look at the clock is one step of the search, so a test tries the same lines on every machine
    private sealed class StepClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => Interlocked.Increment(ref _now);
    }

    [Fact]
    public void A_line_slips_past_a_house_and_no_bend_goes_far()
    {
        var bend = FlatLand.Middle;
        var site = new FlatLand().Building(bend, 30, 12).Build();
        var plan = new Plan { Bends = [bend] };

        var settled = Settling.Settle(site, plan, 90, TimeSpan.FromMilliseconds(120), new StepClock());

        Assert.NotEmpty(new Viaduct(site, plan).InTheWay);
        Assert.Empty(settled.InTheWay);
        Assert.InRange(settled.Plan.Bends[0].To(bend), 1, 90);
    }

    [Fact]
    public void A_straight_line_has_nothing_to_move()
    {
        var plan = new Plan();

        Assert.Same(plan, Settling.Settle(new FlatLand().Build(), plan, 90, TimeSpan.FromSeconds(1), new StepClock()).Plan);
    }
}

namespace Ikon.App.Gridlock.Test;

public class LimitsTest
{
    [Fact]
    public void The_ai_stops_when_its_person_or_the_city_has_used_the_day()
    {
        Assert.Null(AiAllowance.WhyNot(0, 0));
        Assert.Null(AiAllowance.WhyNot(AiAllowance.PersonSecondsADay - 1, AiAllowance.CitySecondsADay - 1));
        Assert.NotNull(AiAllowance.WhyNot(AiAllowance.PersonSecondsADay, 0));
        Assert.NotNull(AiAllowance.WhyNot(0, AiAllowance.CitySecondsADay));
    }

    [Fact]
    public void A_run_asks_before_its_first_call_and_then_counts_its_seconds_in_slices()
    {
        var run = new AiRun("sam");

        Assert.Equal(0, run.Due());

        run.Spend(AiAllowance.SliceSeconds - 1);
        Assert.Null(run.Due());

        run.Spend(1.5);
        Assert.Equal(AiAllowance.SliceSeconds, run.Due());
        Assert.Null(run.Due());
    }

    [Fact]
    public void Switching_the_ai_off_early_still_counts_what_it_used()
    {
        var run = new AiRun("sam");
        run.Due();
        run.Spend(9.4);

        Assert.Equal(9, run.Due(isEnding: true));
        Assert.Null(run.Due(isEnding: true));
    }

    [Fact]
    public void A_run_that_called_the_model_counts_at_least_a_second_and_every_begun_one()
    {
        var brief = new AiRun("sam");
        brief.Due();
        brief.Call();
        brief.Spend(0.3);
        Assert.Equal(1, brief.Due(isEnding: true));
        Assert.Null(brief.Due(isEnding: true));

        var longer = new AiRun("sam");
        longer.Due();
        longer.Call();
        longer.Spend(AiAllowance.SliceSeconds + 0.2);
        Assert.Equal(AiAllowance.SliceSeconds, longer.Due());
        Assert.Equal(1, longer.Due(isEnding: true));

        // A run that was switched off before it called the model cost nothing
        var unused = new AiRun("sam");
        unused.Due();
        unused.Spend(0.3);
        Assert.Null(unused.Due(isEnding: true));
    }

    [Fact]
    public void A_run_ends_by_itself()
    {
        var run = new AiRun("sam");
        run.Spend(AiAllowance.RunSeconds - 1);
        Assert.False(run.IsOver);

        run.Spend(1);
        Assert.True(run.IsOver);
    }

    [Fact]
    public void Only_the_size_asked_for_last_is_built_and_not_more_often_than_the_gap()
    {
        var rebuilds = new Rebuilds(gapSeconds: 4);

        Assert.Equal(4, rebuilds.Next(4, now: 0));

        Assert.Null(rebuilds.Next(7, now: 1));
        Assert.Null(rebuilds.Next(8, now: 2));
        Assert.Null(rebuilds.Next(5, now: 3.9));
        Assert.Equal(5, rebuilds.Next(5, now: 4));

        // The same size is never built again, and after a quiet while a new one is built at once
        Assert.Null(rebuilds.Next(5, now: 200));
        Assert.Equal(6, rebuilds.Next(6, now: 200));
    }
}

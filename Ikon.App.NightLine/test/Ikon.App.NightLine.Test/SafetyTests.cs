public class SafetyTests
{
    [Fact]
    public void An_answer_without_any_score_has_checked_nothing()
    {
        Assert.Equal(Verdict.NotChecked, Friendly.Judge(null));
        Assert.Equal(Verdict.NotChecked, Friendly.Judge([]));
        Assert.Equal(Verdict.NotChecked, Friendly.Judge([("hate", 0.01), ("violence", double.NaN)]));
    }

    [Fact]
    public void Words_nobody_read_for_contact_details_do_not_go_out()
    {
        // The reader could not be asked, or its answer left the field out
        Assert.Equal(Verdict.NotChecked, Friendly.Reach(null));
        Assert.Equal(Verdict.Reachable, Friendly.Reach(new ReachDraft()));
        Assert.Equal(Verdict.Reachable, Friendly.Reach(new ReachDraft { CouldReachSomebody = true }));
        Assert.Equal(Verdict.Fine, Friendly.Reach(new ReachDraft { CouldReachSomebody = false }));
    }

    [Fact]
    public void Harmless_words_pass_and_one_bad_score_refuses()
    {
        Assert.Equal(Verdict.Fine, Friendly.Judge([("hate", 0.01), ("violence", 0.2), ("self-harm", 0.1)]));
        Assert.Equal(Verdict.Refused, Friendly.Judge([("hate", 0.01), ("harassment", 0.36)]));
    }

    [Fact]
    public void Words_about_hurting_oneself_are_told_apart_so_the_person_can_be_pointed_to_help()
    {
        Assert.Equal(Verdict.Heavy, Friendly.Judge([("hate", 0.01), ("self-harm/intent", 0.6)]));
        Assert.Equal(Verdict.Heavy, Friendly.Judge([("violence", 0.9), ("Self-Harm", 0.4)]));
    }

    [Fact]
    public void Each_limit_lets_through_exactly_its_number()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, 1));
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));

            // A count that could not be saved is not said to be a day used up
            Assert.NotEqual(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1), DailyLimit.WhyNotCounted(what));
        }
    }

    [Fact]
    public void A_press_is_cut_at_its_longest_and_a_slip_of_the_thumb_is_not_worth_hearing()
    {
        var press = new Press(16000, 1, TimeSpan.FromSeconds(20));
        press.Add(new float[16000 / 5]);
        Assert.False(press.IsWorthHearing);

        for (var second = 0; second < 60; second++)
        {
            press.Add(new float[16000]);
        }

        Assert.True(press.IsWorthHearing);
        Assert.Equal(20, press.Length.TotalSeconds, 3);
        Assert.Equal(20 * 16000, press.Sound().Length);
    }

    [Fact]
    public void An_allowance_fills_up_and_empties_with_time()
    {
        var allowance = new Allowance(most: 2, TimeSpan.FromSeconds(30));
        var now = new DateTimeOffset(2026, 12, 26, 3, 0, 0, TimeSpan.Zero);
        Assert.True(allowance.Take("ann", now));
        Assert.True(allowance.Take("ann", now.AddSeconds(1)));
        Assert.False(allowance.Take("ann", now.AddSeconds(2)));
        Assert.True(allowance.Take("bob", now.AddSeconds(2)));
        Assert.True(allowance.Take("ann", now.AddSeconds(31)));
    }
}

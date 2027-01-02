public class LimitsTest
{
    [Theory]
    [InlineData(Costly.Desk)]
    [InlineData(Costly.Plan)]
    public void A_day_gives_exactly_as_many_as_it_says(Costly what)
    {
        Assert.Null(Limits.WhyNot(what, Limits.Most(what)));
        Assert.NotNull(Limits.WhyNot(what, Limits.Most(what) + 1));
    }

    [Fact]
    public void The_bar_goes_with_the_last_request_of_the_day()
    {
        Assert.False(Limits.IsLast(Costly.Desk, Limits.Most(Costly.Desk) - 1));
        Assert.True(Limits.IsLast(Costly.Desk, Limits.Most(Costly.Desk)));
        Assert.True(Limits.IsLast(Costly.Desk, Limits.Most(Costly.Desk) + 1));
    }

    [Fact]
    public void A_moderation_answer_that_says_nothing_is_not_a_pass()
    {
        Assert.True(Rules.IsFit([(false, 0.01), (false, 0.2)]));
        Assert.False(Rules.IsFit([(false, 0.01), (true, 0.9)]));
        Assert.Null(Rules.IsFit([]));
        Assert.Null(Rules.IsFit([(false, 0.01), (false, double.NaN)]));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, null, false)]
    [InlineData(null, false, false)]
    [InlineData(true, null, null)]
    [InlineData(null, true, null)]
    public void A_name_is_shown_only_when_both_checks_passed_it(bool? moderation, bool? model, bool? both) => Assert.Equal(both, Rules.Both(moderation, model));

    [Fact]
    public void A_workshop_is_left_ninety_days_after_it_was_last_saved()
    {
        var now = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.True(now.AddDays(-91) < Limits.LeftBefore(now));
        Assert.False(now.AddDays(-89) < Limits.LeftBefore(now));
    }

    // The room is all it takes to open and change a workshop, so the log must not hold it or anything it can be read from
    [Fact]
    public void The_name_of_a_workshop_in_the_log_does_not_give_its_room_away()
    {
        var tag = Limits.Tag("k7mq2xw9ab");

        Assert.Equal(8, tag.Length);
        Assert.DoesNotContain("k7mq", tag, StringComparison.Ordinal);
        Assert.Equal(tag, Limits.Tag("k7mq2xw9ab"));
        Assert.NotEqual(tag, Limits.Tag("k7mq2xw9ac"));
    }

    [Fact]
    public void A_name_goes_on_the_books_only_when_its_check_passed()
    {
        Assert.Null(Rules.WhyNotName(true));
        Assert.NotNull(Rules.WhyNotName(false));
        Assert.NotNull(Rules.WhyNotName(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void A_sentence_that_a_model_wrote_is_not_shown_when_its_check_refused_it_or_did_not_work(bool? isFit)
    {
        var shown = Rules.Sentence("Something a model made up", isFit, Rules.Opening, [104, 101], []);

        Assert.DoesNotContain("made up", shown, StringComparison.Ordinal);
        Assert.Equal("Make the orders for Bar Tuuli, Café Linden first", shown);
    }

    [Fact]
    public void A_sentence_that_passed_its_check_is_shown_and_never_longer_than_the_screens_have_room_for()
    {
        Assert.Equal("Red goes with red", Rules.Sentence("  Red goes\nwith red ", true, Rules.Opening, [104], []));
        Assert.Equal(Rules.LongestSentence, Rules.Sentence(new string('a', 500), true, Rules.Opening, [104], []).Length);
    }

    [Fact]
    public void A_plan_that_only_buys_says_what_it_buys()
    {
        Assert.Equal("Buy 12 l of red paint", Rules.Sentence("", null, Rules.Opening, [], ["12 l of red paint"]));
    }

    // A new workshop shows this plan at once, with no model asked, so it has to be one that the simulation says helps
    [Fact]
    public void The_plan_that_a_new_workshop_opens_with_makes_its_orders_less_late()
    {
        var planned = Rules.OpeningPurchases.Aggregate(Rules.Opening, (f, p) => Rules.Buy(f, p.Material, p.Amount));
        planned = Rules.OpeningSequence.Count > 0 ? Rules.Sequence(planned, Rules.OpeningSequence) : planned;

        Assert.True(Rules.Lateness(Rules.Opening) > 0);
        Assert.True(Rules.Lateness(planned) < Rules.Lateness(Rules.Opening));
    }
}

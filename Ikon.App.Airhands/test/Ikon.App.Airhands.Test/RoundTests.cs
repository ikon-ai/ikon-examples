public class RoundTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_challenge_lasts_a_minute_and_is_for_those_who_were_there_at_the_start()
    {
        var round = RoundRules.Start([0, 2, 2], pick: 1, Noon);

        Assert.Equal(RoundRules.Subjects[1], round.Subject);
        Assert.Equal([0, 2], round.Entries.Select(e => e.Seat));
        Assert.False(round.Has(1));
        Assert.False(RoundRules.IsTimeUp(round, Noon.AddSeconds(59)));
        Assert.True(RoundRules.IsTimeUp(round, Noon.AddSeconds(60)));
        Assert.NotNull(RoundRules.WhyNotStart(round));
        Assert.Null(RoundRules.WhyNotStart(Round.None));
    }

    [Fact]
    public void The_funniest_is_the_one_the_AI_chose_among_those_with_a_guess()
    {
        var round = RoundRules.Guess(RoundRules.Start([0, 1, 2], 0, Noon));
        var guesses = new Dictionary<int, string> { [1] = "a duck that sat down too fast", [2] = "a potato" };

        Assert.Equal([2], RoundRules.Show(round, guesses, funniest: 2).Entries.Where(e => e.IsFunniest).Select(e => e.Seat));
        // Seat 0 has no guess, and seat 7 is nobody: the first with a guess wins then
        Assert.Equal([1], RoundRules.Show(round, guesses, funniest: 0).Entries.Where(e => e.IsFunniest).Select(e => e.Seat));
        Assert.Equal([1], RoundRules.Show(round, guesses, funniest: 7).Entries.Where(e => e.IsFunniest).Select(e => e.Seat));
        Assert.Equal(RoundStage.Shown, RoundRules.Show(round, guesses, 2).Stage);
    }

    [Fact]
    public void Nobody_wins_alone_or_without_guesses()
    {
        var alone = RoundRules.Guess(RoundRules.Start([4], 0, Noon));
        var three = RoundRules.Guess(RoundRules.Start([0, 1, 2], 0, Noon));

        Assert.DoesNotContain(RoundRules.Show(alone, new Dictionary<int, string> { [4] = "a duck" }, 4).Entries, e => e.IsFunniest);
        Assert.DoesNotContain(RoundRules.Show(three, new Dictionary<int, string>(), 1).Entries, e => e.IsFunniest);
    }

    [Fact]
    public void Guesses_are_only_shown_once_the_time_is_up()
    {
        var shaping = RoundRules.Start([0, 1], 0, Noon);

        Assert.Equal(shaping, RoundRules.Show(shaping, new Dictionary<int, string> { [0] = "a duck" }, 0));
    }

    [Fact]
    public void A_challenge_that_everybody_left_is_over()
    {
        var round = RoundRules.Start([0, 1], 0, Noon);

        var one = RoundRules.Leave(round, 0);

        Assert.Equal([1], one.Entries.Select(e => e.Seat));
        Assert.Equal(Round.None, RoundRules.Leave(one, 1));
    }
}

public class AllowanceTests
{
    [Theory]
    [InlineData(Costly.Glaze)]
    [InlineData(Costly.Guess)]
    [InlineData(Costly.Talk)]
    public void The_last_one_of_the_day_is_given_and_the_next_is_not(Costly what)
    {
        var most = Allowance.Most(what);

        Assert.Null(Allowance.WhyNot(what, most));
        Assert.NotNull(Allowance.WhyNot(what, most + 1));
    }
}

public class WordsTests
{
    [Theory]
    [InlineData("  Little   Teapot ", "Little Teapot")]
    [InlineData("<script>x</script>", "scriptxscript")]
    [InlineData("12345", null)]
    [InlineData("", null)]
    public void A_name_is_only_letters_digits_and_spaces(string name, string? clean) => Assert.Equal(clean, Words.CleanName(name));

    [Fact]
    public void A_line_is_short_and_has_no_links_or_markup()
    {
        Assert.Equal("A bit chubby for tea.", Words.CleanLine(" A bit  chubby\nfor tea. "));
        Assert.Null(Words.CleanLine(new string('a', Words.LongestLine + 1)));
        Assert.Null(Words.CleanLine("See http://example.com"));
        Assert.Null(Words.CleanLine("<b>Hello</b>"));
        Assert.Null(Words.CleanLine(" "));
    }

    [Fact]
    public void What_is_sexual_or_hateful_counts_sooner_than_rough_words()
    {
        Assert.True(Words.IsForAllAges([("violence", 0.6), ("sexual", 0.1)]));
        Assert.False(Words.IsForAllAges([("sexual/minors", 0.3)]));
        Assert.False(Words.IsForAllAges([("violence", 0.8)]));
    }
}

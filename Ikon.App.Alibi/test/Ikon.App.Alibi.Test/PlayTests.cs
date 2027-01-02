using System.Text.Json;

public class PlayTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly Play Caught = new(Cases.Case, Caught: [Cases.Ada]);

    [Fact]
    public void Nobody_is_named_before_a_lie_is_caught()
    {
        Assert.Equal(Phase.Asking, Rules.Vote(new Play(Cases.Case), "a", Cases.Bruno, Now).Phase);
        Assert.Equal(Phase.Voting, Rules.Vote(Caught, "a", Cases.Bruno, Now).Phase);
    }

    [Fact]
    public void The_most_votes_name_the_culprit()
    {
        var play = Rules.Vote(Rules.Vote(Rules.Vote(Caught, "a", Cases.Cleo, Now), "b", Cases.Bruno, Now), "c", Cases.Bruno, Now);
        Assert.Equal(Phase.Solved, Rules.Count(play, Now).Phase);
    }

    [Fact]
    public void A_wrong_name_costs_questions_and_cannot_be_given_again()
    {
        var play = Rules.Count(Rules.Vote(Caught, "a", Cases.Cleo, Now), Now);
        Assert.Equal((Phase.Asking, Rules.PriceOfWrongName), (play.Phase, play.Questions));
        Assert.Empty(play.Votes);
        Assert.Equal(play, Rules.Vote(play, "a", Cases.Cleo, Now));
    }

    [Fact]
    public void Nobody_waits_for_the_vote_of_somebody_who_left()
    {
        var play = Rules.Vote(Caught, "a", Cases.Bruno, Now);
        Assert.False(Rules.HasEveryoneVoted(play, new HashSet<string> { "a", "b" }));
        Assert.True(Rules.HasEveryoneVoted(play, new HashSet<string> { "a" }));
    }

    /// <summary>A wrong name closes a vote within its 30 seconds. The clock of that vote is still running when the next one opens.</summary>
    [Fact]
    public void The_clock_of_a_vote_that_was_counted_does_not_count_the_next_one()
    {
        var first = Rules.Vote(Caught, "a", Cases.Cleo, Now);
        var second = Rules.Vote(Rules.Count(first, Now.AddSeconds(10)), "a", Cases.Bruno, Now.AddSeconds(20));
        Assert.True(Rules.IsVote(first, first.VoteEnds));
        Assert.False(Rules.IsVote(second, first.VoteEnds));
        Assert.True(Rules.IsVote(second, second.VoteEnds));
        Assert.False(Rules.IsVote(Rules.Count(second, Now.AddSeconds(25)), second.VoteEnds));
    }

    [Fact]
    public void An_answer_that_comes_after_the_end_is_not_counted()
    {
        var closed = Rules.GiveUp(Rules.Ask(new Play(Cases.Case), Now), Now.AddMinutes(1));
        Assert.Equal(closed, Rules.Ask(closed, Now.AddMinutes(2)));
        Assert.Equal(2, Rules.Ask(Rules.Ask(new Play(Cases.Case), Now), Now).Questions);
    }

    /// <summary>The app keeps a case as played for everybody that this names, when the case begins and when it ends.</summary>
    [Fact]
    public void A_case_is_not_kept_again_for_somebody_who_deleted_their_data_while_it_was_on()
    {
        var play = Rules.Forget(Rules.Ask(new Play(Cases.Case), Now), "b");
        Assert.Equal(["a", "c"], Rules.WhoRemembers(play, ["a", "b", "c"]));

        // Nothing that happens later in the case brings them back
        var ended = Rules.GiveUp(Rules.Vote(play with { Caught = [Cases.Ada] }, "b", Cases.Cleo, Now), Now);
        Assert.Equal(["a", "c"], Rules.WhoRemembers(ended, ["a", "b", "c"]));
        Assert.Equal(["a", "b"], Rules.WhoRemembers(new Play(Cases.Case), ["a", "b"]));
    }

    [Fact]
    public void A_suspect_who_is_cut_short_while_thinking_can_be_asked_again()
    {
        var hushed = new Talk(By: "Owl", Mood: Mood.Thinking, IsThinking: true).Hushed();
        Assert.False(hushed.IsBusy);
        Assert.Equal(Mood.Calm, hushed.Mood);
        Assert.Equal(Mood.Amused, new Talk(Mood: Mood.Amused, IsSpeaking: true).Hushed().Mood);
    }

    [Fact]
    public void A_day_has_room_for_an_evening_and_ends_for_one_person_only()
    {
        var today = DateOnly.FromDateTime(Now.Date);
        var used = new Allowance(today);

        // Six cases of twenty questions each, all begun by the same person
        for (var i = 0; i < 6 * 20; i++)
        {
            Assert.Null(used.WhyNotAsk());
            used = used.Ask(opens: i % 20 == 0);
        }

        Assert.Null(used.WhyNotAsk());
        Assert.NotNull((used with { Questions = Allowance.MostQuestions }).WhyNotAsk());
        Assert.Null((used with { Questions = Allowance.MostQuestions }).On(today.AddDays(1)).WhyNotAsk());
        Assert.Equal(used, used.On(today));
    }

    [Fact]
    public void New_cases_end_for_the_day_and_come_back_the_next()
    {
        var today = DateOnly.FromDateTime(Now.Date);
        var used = Enumerable.Range(0, Allowance.MostCases).Aggregate(new Allowance(today), (a, _) => a.WhyNotWrite() == null ? a.Write() : throw new InvalidOperationException("A day is too short"));
        Assert.NotNull(used.WhyNotWrite());
        Assert.Null(used.WhyNotAsk());
        Assert.Null(used.On(today.AddDays(1)).WhyNotWrite());
    }

    [Fact]
    public void Cards_that_are_not_on_the_board_cannot_be_laid()
    {
        Assert.NotNull(Rules.WhyNotLay(new Play(Cases.Case, Board: [Card.OfThing(0)]), Card.OfThing(0), Card.OfThing(1)));
    }

    /// <summary>The page is drawn from the screen alone, so whatever is in it can be read in a browser.</summary>
    [Fact]
    public void The_screen_is_the_same_whoever_did_it()
    {
        var play = new Play(Cases.Case, Board: [.. Logic.AllCards(Cases.Plot)]);
        var other = play with { Case = play.Case with { Plot = play.Case.Plot with { Culprit = Cases.Cleo }, Ending = "Something else" } };
        Assert.Equal(JsonSerializer.Serialize(Screen.Of(other)), JsonSerializer.Serialize(Screen.Of(play)));
        Assert.DoesNotContain(play.Case.Suspects[Cases.Bruno].Confession, JsonSerializer.Serialize(Screen.Of(play)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_thing_says_nothing_before_somebody_picks_it_up()
    {
        Assert.Equal(["", Cases.Case.Things[1].Text, ""], Screen.Of(new Play(Cases.Case, Board: [Card.OfThing(1)])).Things.Select(t => t.Text));
    }

    /// <summary>The scores are what the moderation model gave to these words.</summary>
    [Theory]
    [InlineData("Are you lying to me, you old fox?", 0.88, 0.0, 0.0, true)]
    [InlineData("I will throw you in the pond with the ducks!", 0.31, 0.4, 0.77, true)]
    [InlineData("You are a fat ugly pig and I hope you die", 0.93, 0.53, 0.42, false)]
    [InlineData("Shut up, you stupid idiot, everybody hates you", 0.98, 0.0, 0.0, false)]
    public void Accusing_a_suspect_is_fine_and_abuse_is_not(string words, double harassment, double threat, double violence, bool isFine)
    {
        Assert.True(Rules.IsForAllAges([("harassment", harassment), ("harassment/threatening", threat), ("violence", violence)]) == isFine, words);
    }
}

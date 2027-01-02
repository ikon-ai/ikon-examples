namespace Ikon.App.GoodPlan.Test;

public sealed class RulesTests
{
    private static readonly Hero Someone = new("a penguin", "cast/penguin.jpg", "/cast/penguin.jpg");
    private static readonly Situation Cow = new("cow", "A cow is on the roof.");
    private static readonly Situation Soup = new("soup", "The lift is filling with soup.");

    private static Game With(params string[] people) => people.Aggregate(new Game(Cow), (game, who) => Send(game, who));

    private static Game Send(Game game, string who, string plan = "Call the cow", string? name = null) => Rules.Plan(game, $"story-{game.Round}-{who}", who, name ?? who, Someone, plan);

    private static readonly Panel Drawing = new(new Line("One"), "", Sound.Pop);

    private static Game Judged(Game game, string who, Outcome outcome) => Rules.Change(game, $"story-{game.Round}-{who}", s => s with { Outcome = outcome, Panels = [Drawing] });

    [Fact]
    public void Somebody_gets_only_one_plan_in_a_round()
    {
        var game = Send(With("ann"), "ann", "Another plan");

        Assert.Equal("Call the cow", Assert.Single(game.Stories).Plan.Text);
        Assert.NotNull(Rules.WhyNotPlan(game, "ann", "Another plan"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ... ")]
    public void A_plan_needs_words(string plan) => Assert.Empty(Send(new Game(Cow), "ann", plan).Stories);

    [Fact]
    public void A_round_never_takes_more_plans_than_the_pictures_are_paid_for()
    {
        var game = With([.. Enumerable.Range(0, 20).Select(i => $"p{i}")]);

        Assert.Equal(8, game.Stories.Count);
        // The number in the app's own cost promise: at most 24 pictures of comics in a round
        Assert.Equal(24, Rules.MostPlans * Rules.PanelsInStory);
    }

    [Fact]
    public void Two_people_with_the_same_name_can_be_told_apart_in_every_round()
    {
        var game = Send(Send(new Game(Cow), "1", name: "Kim"), "2", name: "kim");
        Assert.Equal(["Kim", "kim 2"], game.Players.Select(p => p.Name));

        game = Rules.Next(Rules.Score(game), Soup);
        game = Send(Send(game, "2", name: "kim"), "1", name: "Kim");
        Assert.Equal(["Kim", "kim 2"], game.Players.Select(p => p.Name));
    }

    [Fact]
    public void A_new_name_counts_even_when_the_old_one_begins_with_it()
    {
        var game = Rules.Next(Rules.Score(Send(new Game(Cow), "1", name: "Kimberly")), Soup);

        Assert.Equal("Kim", Send(game, "1", name: "Kim").Find("1")!.Name);
    }

    [Fact]
    public void Nobody_waits_for_people_who_left_and_everybody_waits_for_those_who_are_here()
    {
        var game = With("ann", "bob");

        Assert.False(Rules.IsEveryoneIn(game, new HashSet<string> { "ann", "bob", "cid" }));
        Assert.True(Rules.IsEveryoneIn(game, new HashSet<string> { "ann" }));
        Assert.False(Rules.IsEveryoneIn(new Game(Cow), new HashSet<string>()));
    }

    [Fact]
    public void A_full_round_starts_although_somebody_has_no_plan()
    {
        var game = With([.. Enumerable.Range(0, 8).Select(i => $"p{i}")]);

        Assert.True(Rules.IsEveryoneIn(game, new HashSet<string> { "late" }));
    }

    [Fact]
    public void A_vote_needs_somebody_with_a_choice()
    {
        Assert.False(Rules.CanVote(With("ann"), ["ann"]));
        Assert.False(Rules.CanVote(With("ann", "bob"), ["ann", "bob"]));
        Assert.True(Rules.CanVote(With("ann", "bob"), ["ann", "bob", "watcher"]));
        Assert.True(Rules.CanVote(With("ann", "bob", "cid"), ["ann", "bob", "cid"]));
    }

    [Fact]
    public void Nobody_votes_for_their_own_plan_and_another_vote_moves_the_first()
    {
        var game = With("ann", "bob", "cid") with { Phase = Phase.Vote };

        Assert.Empty(Rules.Vote(game, "ann", "story-0-ann").Votes);
        var voted = Rules.Vote(Rules.Vote(game, "ann", "story-0-bob"), "ann", "story-0-cid");
        Assert.Equal("cid", Assert.Single(voted.Votes).Value);
    }

    [Fact]
    public void Everybody_has_voted_only_when_all_who_can_have()
    {
        var game = With("ann", "bob", "cid") with { Phase = Phase.Vote };
        var here = new HashSet<string> { "ann", "bob" };
        game = Rules.Vote(game, "ann", "story-0-bob");

        Assert.False(Rules.HasEveryoneVoted(game, here));
        Assert.True(Rules.HasEveryoneVoted(Rules.Vote(game, "bob", "story-0-cid"), here));
    }

    [Fact]
    public void The_verdict_and_the_votes_make_the_points()
    {
        var game = Judged(Judged(Judged(With("ann", "bob", "cid"), "ann", Outcome.Works), "bob", Outcome.Backfires), "cid", Outcome.Half) with { Phase = Phase.Vote };
        game = Rules.Vote(Rules.Vote(game, "ann", "story-0-bob"), "cid", "story-0-bob");
        game = Rules.Score(game);

        Assert.Equal([300, 300, 200], game.Players.Select(p => p.Score));
        Assert.Equal(["ann", "bob"], Rules.Winners(game).Select(p => p.Id));
    }

    [Fact]
    public void A_plan_whose_comic_was_skipped_before_it_was_written_gets_the_points_of_a_lost_comic_and_not_the_most()
    {
        var game = Rules.Score(Judged(With("ann", "bob"), "bob", Outcome.Works));

        Assert.Equal((200, 300), (game.Find("ann")!.Gained, game.Find("bob")!.Gained));
        Assert.Equal(Verdict.Lost(game.Stories[0]).Points, game.Find("ann")!.Gained);
    }

    [Fact]
    public void A_comic_that_is_judged_after_the_points_were_given_brings_its_own_points()
    {
        var game = Rules.Score(Judged(With("ann", "bob"), "bob", Outcome.Half));

        game = Judged(game, "ann", Outcome.Works);
        Assert.Equal((300, 300, 200), (game.Find("ann")!.Score, game.Find("ann")!.Gained, game.Find("bob")!.Score));

        // A picture that comes later changes no points
        game = Rules.Change(game, "story-0-ann", s => s with { Panels = [Drawing with { IsDrawn = true }] });
        Assert.Equal(300, game.Find("ann")!.Score);
    }

    [Fact]
    public void A_picture_that_comes_after_its_round_still_gets_into_the_comic_that_the_album_keeps()
    {
        var game = Rules.Next(Rules.Score(Judged(With("ann"), "ann", Outcome.Works)), Soup);

        game = Rules.Change(game, "story-0-ann", s => s with { Panels = [Drawing with { Picture = "/late.jpg", IsDrawn = true }] });

        Assert.Equal("/late.jpg", Assert.Single(Rules.Kept(game)).Panels[0].Picture);
    }

    [Fact]
    public void The_album_keeps_no_comic_of_a_round_before_it_has_been_told()
    {
        var game = Rules.Next(Rules.Score(Judged(With("ann"), "ann", Outcome.Works)), Soup);
        game = Judged(Send(game, "ann"), "ann", Outcome.Half) with { Phase = Phase.Tell };

        Assert.Equal(["story-0-ann"], Rules.Kept(game).Select(s => s.Id));
        Assert.Equal(["story-0-ann", "story-1-ann"], Rules.Kept(Rules.Score(game)).Select(s => s.Id));
    }

    [Fact]
    public void A_situation_that_somebody_wrote_keeps_its_picture_outside_every_album()
    {
        var own = new Situation(Situation.IdOf("hash", "abc"), "Mine", By: "ann");

        Assert.Equal("troubles/hash/abc.jpg", own.Path);
        Assert.Equal("situations/cow.jpg", Cow.Path);
    }

    [Fact]
    public void The_situations_somebody_wrote_go_with_their_data_and_the_one_in_play_loses_only_its_picture()
    {
        var (mine, theirs) = (new Situation(Situation.IdOf("ann", "1"), "Mine", "/mine.jpg", "Ann"), new Situation(Situation.IdOf("annie", "2"), "Theirs", "/theirs.jpg", "Annie"));
        var game = new Game(mine) { Waiting = [mine with { Id = Situation.IdOf("ann", "3") }, theirs] };

        var left = Rules.WithoutTroubles(game, "ann");

        Assert.Equal([theirs], left.Waiting);
        Assert.Equal(("Mine", ""), (left.Situation.Text, left.Situation.Picture));
        Assert.Equal(new Game(Cow) { Waiting = [theirs] }.Waiting, Rules.WithoutTroubles(new Game(Cow) { Waiting = [theirs] }, "ann").Waiting);
    }

    [Fact]
    public void A_round_is_scored_once()
    {
        var once = Rules.Score(Judged(With("ann"), "ann", Outcome.Works));

        Assert.Equal(300, Rules.Score(once).Players[0].Score);
    }

    [Fact]
    public void Points_add_up_over_the_rounds_and_somebody_who_sits_one_out_keeps_theirs()
    {
        var game = Rules.Next(Rules.Score(Judged(With("ann", "bob"), "ann", Outcome.Works)), Soup);
        game = Rules.Score(Judged(Send(game, "bob"), "bob", Outcome.Half));

        Assert.Equal((300, 0), (game.Find("ann")!.Score, game.Find("ann")!.Gained));
        Assert.Equal(200, game.Find("bob")!.Gained);
    }

    [Fact]
    public void The_game_ends_after_three_rounds_with_every_comic_in_the_album()
    {
        var game = new Game(Cow);

        for (var round = 0; round < 3; round++)
        {
            Assert.Equal(round, game.Round);
            game = Rules.Change(Send(game, "ann"), $"story-{round}-ann", s => Verdict.Lost(s));
            game = Rules.Next(Rules.Score(game), Soup);
        }

        Assert.Equal(Phase.Final, game.Phase);
        Assert.Equal(3, game.Album.Count);
    }

    [Fact]
    public void What_people_wrote_is_played_before_the_apps_own()
    {
        var game = Rules.Score(With("ann")) with { Waiting = [new Situation("w1", "One", By: "ann"), new Situation("w2", "Two", By: "bob")] };
        game = Rules.Next(game, Soup);

        Assert.Equal("w1", game.Situation.Id);
        Assert.Equal("w2", Assert.Single(game.Waiting).Id);
    }

    [Fact]
    public void A_removed_comic_takes_its_votes_and_points_along()
    {
        var game = Judged(With("ann", "bob", "cid"), "bob", Outcome.Works) with { Phase = Phase.Vote };
        game = Rules.Score(Rules.Remove(Rules.Vote(game, "ann", "story-0-bob"), "story-0-bob"));

        Assert.Empty(game.Votes);
        Assert.Equal(0, game.Find("bob")!.Score);
        Assert.DoesNotContain(game.Album, s => s.Who == "bob");
    }

    [Fact]
    public void The_trouble_can_be_changed_only_before_the_first_plan()
    {
        Assert.Equal("soup", Rules.Swap(new Game(Cow), Soup).Situation.Id);
        Assert.Equal("cow", Rules.Swap(With("ann"), Soup).Situation.Id);
    }

    [Fact]
    public void Cutting_never_breaks_a_character_in_two()
    {
        Assert.Equal("cow", Rules.Clean("cow\U0001F404", 4));
        Assert.Equal("a b", Rules.Clean(" a \n\t b ", 10));
    }

    [Theory]
    [InlineData("violence", 0.6, true)]
    [InlineData("violence", 0.95, false)]
    [InlineData("violence/graphic", 0.7, false)]
    [InlineData("sexual", 0.4, false)]
    [InlineData("a category that is new", 0.4, false)]
    public void Slapstick_is_let_through_and_the_rest_is_not(string category, double score, bool isFit) =>
        Assert.Equal(isFit, Rules.IsForAllAges([("hate", 0.01), (category, score)]));

    [Fact]
    public void Somebody_who_deletes_their_data_leaves_nothing_in_the_game()
    {
        var game = Rules.Next(Rules.Score(Rules.Change(With("ann", "bob", "cid"), "story-0-ann", s => s with { Panels = [new Panel(new Line("One"), "", Sound.Pop)] })), Soup);
        game = Send(Send(Send(game, "ann"), "bob"), "cid") with { Phase = Phase.Vote };
        game = Rules.Vote(Rules.Vote(Rules.Vote(game, "bob", "story-1-ann"), "ann", "story-1-bob"), "cid", "story-1-bob");

        var left = Rules.Without(game, "ann");

        Assert.Equal(["bob", "cid"], left.Players.Select(p => p.Id));
        Assert.DoesNotContain(left.Told.Concat(left.Stories), s => s.Who == "ann");
        Assert.Equal(["cid"], left.Votes.Keys);
    }

    [Fact]
    public void An_evening_of_games_fits_in_a_day_and_the_next_day_starts_afresh()
    {
        var today = new DateOnly(2026, 1, 1);
        var used = new Allowance(today, Comics: Rules.Rounds * 9);

        Assert.Null(used.On(today).WhyNotComic());
        used = used with { Comics = Allowance.MostComics };
        Assert.NotNull(used.On(today).WhyNotComic());
        Assert.Null(used.On(today.AddDays(1)).WhyNotComic());
    }
}

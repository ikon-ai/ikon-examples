public class RulesTest
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly int[][] Ring = [[100, 100, 200, 100, 200, 200, 100, 200]];

    private static Player Person(string id, bool isMadeUp = false, bool hasFace = false) => new(id, id, 0, hasFace ? Ring : [], isMadeUp) { Samples = [new Sample(Kind.Write, "", Answer.Of($"hello from {id}"))] };

    private static Game Writing(params Player[] players) => new()
    {
        Phase = Phase.Write,
        Players = players,
        Questions = [new Question("q", Kind.Write, "What?"), new Question("t", Kind.Table, "And?")],
    };

    private static Game Answered(params string[] ids) => ids.Aggregate(Writing([.. ids.Select(i => Person(i))]), (g, id) => Rules.Give(g, id, Answer.Of($"the real words of {id}")));

    private static Forgery Fake(string who, params string[] drafts) => new(who, [.. drafts.Select(Answer.Of)], 1);

    private static HashSet<string> Here(params string[] ids) => [.. ids];

    [Fact]
    public void AnImitationItsPersonHasNotSeenIsNeverShown()
    {
        var game = Rules.Forge(Answered("ann", "bob"), 0, Fake("ann", "something made up"));
        Assert.Empty(Rules.Ready(game, ["ann"], Now.AddHours(1)));
    }

    [Fact]
    public void AnImitationIsShownWhenItsPersonHasHadTimeToThrowItAway()
    {
        var game = Rules.See(Rules.Forge(Answered("ann", "bob"), 0, Fake("ann", "something made up")), "ann", Now);
        Assert.Empty(Rules.Ready(game, ["ann"], Now.AddSeconds(Rules.ReviewSeconds - 1)));
        Assert.Equal(["ann"], Rules.Ready(game, ["ann"], Now.AddSeconds(Rules.ReviewSeconds)));
    }

    [Fact]
    public void AnApprovedImitationIsShownAtOnce()
    {
        var game = Rules.Approve(Rules.Forge(Answered("ann", "bob"), 0, Fake("ann", "something made up")), "ann");
        Assert.Equal(["ann"], Rules.Ready(game, ["ann"], Now));
    }

    [Fact]
    public void NobodySeesTheImitationBeforeTheyHaveAnswered()
    {
        var game = Rules.Forge(Writing(Person("ann"), Person("bob")), 0, Fake("ann", "something made up"));
        Assert.Null(Rules.ReviewOf(game, "ann"));
        Assert.Null(Rules.See(game, "ann", Now).Forgeries["ann"].SeenAt);
    }

    [Fact]
    public void ThrowingAnImitationAwayBringsTheNextWithNewTimeAndThenNone()
    {
        var game = Rules.See(Rules.Forge(Answered("ann", "bob"), 0, Fake("ann", "first idea", "second idea")), "ann", Now);
        game = Rules.Throw(game, "ann", Now.AddSeconds(8));
        Assert.Equal("second idea", Assert.Single(game.Forgeries["ann"].Drafts).Text);
        Assert.Empty(Rules.Ready(game, ["ann"], Now.AddSeconds(10)));
        game = Rules.Throw(game, "ann", Now.AddSeconds(12));
        Assert.Empty(Rules.Ready(game, ["ann"], Now.AddHours(1)));
    }

    [Fact]
    public void AnImitationThatComesInALaterRoundIsDropped()
    {
        var game = Answered("ann", "bob") with { Round = 1 };
        Assert.Empty(Rules.Forge(game, 0, Fake("ann", "too late")).Forgeries);
    }

    [Fact]
    public void AnImitationThatSaysTheSameAsThePersonIsPassedOver()
    {
        var game = Rules.Approve(Rules.Forge(Answered("ann", "bob"), 0, Fake("ann", "The real words of Ann!", "a whole other thing")), "ann");
        Assert.Equal("a whole other thing", Assert.Single(Rules.Pair(game, ["ann"], () => true).Duels).Fake.Text);
        game = Rules.Approve(Rules.Forge(Answered("ann", "bob"), 0, Fake("ann", "The real words of Ann!")), "ann");
        Assert.Empty(Rules.Pair(game, ["ann"], () => true).Duels);
    }

    [Fact]
    public void TheDuelsWaitForAnImitationThatIsStillBeingMadeButNotForAnyoneWhoLeft()
    {
        var game = Answered("ann", "bob");
        Assert.False(Rules.IsDressed(game, ["ann"], Here("ann", "bob"), Here("ann"), Now));
        Assert.True(Rules.IsDressed(game, ["ann"], Here("ann", "bob"), Here(), Now));
        Assert.True(Rules.IsDressed(game, ["ann"], Here("bob"), Here("ann"), Now));
    }

    [Fact]
    public void ACharacterWhoIsReadySoonerDoesNotTakeAPersonsTurn()
    {
        var game = new[] { "ann", "bob", "cat", "dan" }.Aggregate(Writing(Person("ann"), Person("bob", isMadeUp: true), Person("cat", isMadeUp: true), Person("dan")), (g, id) => Rules.Give(g, id, Answer.Of($"words of {id}")));
        game = new[] { "ann", "bob", "cat" }.Aggregate(game, (g, id) => Rules.Forge(g, 0, Fake(id, "something made up")));
        Assert.False(Rules.IsDressed(game, ["ann", "bob", "cat"], Here("ann", "dan"), Here(), Now));
        Assert.True(Rules.IsDressed(Rules.Throw(game with { Forgeries = game.Forgeries }, "ann", Now), ["ann", "bob", "cat"], Here("ann", "dan"), Here(), Now));
    }

    [Fact]
    public void ThoseImitatedLeastComeFirstAndPeopleBeforeCharacters()
    {
        var past = new Duel("ann", new Question("p", Kind.Write, "?"), Answer.Of("a"), Answer.Of("b"), true, 1);
        var game = Writing(Person("ann"), Person("bob"), Person("cat", isMadeUp: true)) with { Past = [past] };
        Assert.Equal(["bob", "cat", "ann"], Rules.Targets(game, Here("ann", "bob"), new Random(1)));
    }

    [Fact]
    public void OnlySomebodyWhoHasDrawnIsImitatedInDrawing()
    {
        var game = Writing(Person("ann"), Person("bob", hasFace: true), Person("cat", isMadeUp: true, hasFace: true)) with { Questions = [new Question("d", Kind.Draw, "Draw!"), new Question("t", Kind.Table, "?")] };
        Assert.Equal(["bob"], Rules.Targets(game, Here("ann", "bob"), new Random(1)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutAFaceNobodyHasToDraw(bool hasFace)
    {
        Assert.Equal(hasFace, Rules.RoundsFor([Person("ann"), Person("bob", hasFace: hasFace)]).Contains(Kind.Draw));
        Assert.Equal(Kind.Table, Rules.RoundsFor([Person("ann")])[^1]);
    }

    [Theory]
    [InlineData(1, 1, 200, 100, 0, 0)]
    [InlineData(0, 0, 0, 0, 100, 100)]
    [InlineData(1, 0, 100, 50, 0, 100)]
    // The real answer is on side 0
    public void ADuelPaysTheRightGuessersTheBlufferAndTheRinger(int bob, int cat, int bluff, int ringer, int bobs, int cats)
    {
        var game = Answered("ann", "bob", "cat");
        game = Rules.ShowDuel(Rules.Pair(Rules.Approve(Rules.Forge(game, 0, Fake("ann", "something made up")), "ann"), ["ann"], () => true), 0, Now);
        game = Rules.Reveal(Rules.Guess(Rules.Guess(game, "bob", bob), "cat", cat));
        Assert.Equal((bluff, ringer, bobs, cats), (game.Find("ann")!.Score, game.RingerScore, game.Find("bob")!.Score, game.Find("cat")!.Score));
        Assert.Equal(game, Rules.Reveal(game));
    }

    [Fact]
    public void NobodyGuessesAboutThemselvesOrAfterTheTime()
    {
        var game = Rules.ShowDuel(Rules.Pair(Rules.Approve(Rules.Forge(Answered("ann", "bob"), 0, Fake("ann", "something made up")), "ann"), ["ann"], () => true), 0, Now);
        Assert.NotNull(Rules.WhyNotGuess(game, "ann", 0));
        Assert.NotNull(Rules.WhyNotGuess(game, "a stranger", 0));
        Assert.NotNull(Rules.WhyNotGuess(game with { Beat = Beat.Hush }, "bob", 0));
        Assert.Null(Rules.WhyNotGuess(game, "bob", 0));
    }

    [Fact]
    public void AtTheLastTableTheFinderAndTheOneTakenForTheMachineGetPoints()
    {
        var game = Rules.Seat(Answered("ann", "bob"), Answer.Of("beep"), new Random(3), Now);
        var (ringer, bob) = (game.Seats.ToList().FindIndex(s => s.Who == ""), game.Seats.ToList().FindIndex(s => s.Who == "bob"));
        Assert.Equal(3, game.Seats.Select(s => s.Alias).Distinct().Count());
        Assert.NotNull(Rules.WhyNotHunch(game, "bob", bob));
        game = Rules.RevealTable(Rules.Hunch(Rules.Hunch(game, "ann", bob), "bob", ringer));
        Assert.Equal((0, Rules.PointsForGuess + Rules.PointsForMistaken, Rules.PointsForRinger / 2), (game.Find("ann")!.Score, game.Find("bob")!.Score, game.RingerScore));
    }

    [Fact]
    public void AFriendWhoComesInTheLobbyTakesACharactersChairAndAGoneFriendIsNotWaitedFor()
    {
        var lobby = new Game { Phase = Phase.Lobby, Players = [Person("ann"), Person("cat", isMadeUp: true)] };
        Assert.Equal(["ann", "bob"], Rules.Sit(lobby, "bob", "Bob", []).Players.Select(p => p.Id));
        var game = Rules.Give(Writing(Person("ann"), Person("bob")), "ann", Answer.Of("yes"));
        Assert.False(Rules.IsEveryoneIn(game, Here("ann", "bob")));
        Assert.True(Rules.IsEveryoneIn(game, Here("ann")));
    }

    [Fact]
    public void TwoPeopleWithOneNameCanBeToldApart()
    {
        var game = Rules.Sit(Rules.Sit(new Game { Phase = Phase.Lobby }, "a", "Kim", []), "b", "kim", []);
        Assert.Equal(2, game.Players.Select(p => p.Name.ToLowerInvariant()).Distinct().Count());
        Assert.Equal(2, game.Players.Select(p => p.Color).Distinct().Count());
    }

    [Fact]
    public void AQuestionFromTheTableTakesTheNextRoundInWhichPeopleWrite()
    {
        var game = Rules.Ask(Answered("ann", "bob"), new Question("mine", Kind.Write, "What would a cow say?", "ann"));
        Assert.Equal(("mine", Kind.Table), (game.Questions[1].Id, game.Questions[1].Kind));
        game = Rules.Ask(game, new Question("other", Kind.Write, "And what would a hen say?", "bob"));
        Assert.Equal("other", Assert.Single(game.Waiting).Id);
        Assert.Equal("mine", game.Questions[1].Id);
    }

    [Fact]
    public void PlayingAgainKeepsWhatTheRingerHasReadAndForgetsThePoints()
    {
        var game = Rules.Again(Answered("ann", "bob") is var played ? played with { Phase = Phase.Final, RingerScore = 70, Players = [.. played.Players.Select(p => p with { Score = 50 })] } : played, Here("ann", "bob"));
        Assert.All(game.Players, p => Assert.Equal((2, 0), (p.Samples.Count, p.Score)));
        Assert.Equal(0, game.RingerScore);
        Assert.Empty(game.Answers);
    }

    [Fact]
    public void WhoeverHasLeftIsNotInTheNextGame() =>
        Assert.Equal(["ann"], Rules.Again(Answered("ann", "bob", "cat") with { Phase = Phase.Final }, Here("ann")).Players.Select(p => p.Id));

    [Fact]
    public void DeletingInAGameLeavesNothingOfThePersonAndTheOthersInTheLobby()
    {
        var asked = Writing(Person("ann"), Person("bob")) with { Questions = [new Question("mine", Kind.Write, "What would a cow say?", "ann"), new Question("t", Kind.Table, "And?")] };
        var game = Rules.Give(Rules.Give(asked, "ann", Answer.Of("moo from ann")), "bob", Answer.Of("moo"));
        game = game with { Waiting = [new Question("later", Kind.Write, "A second cow?", "ann"), new Question("his", Kind.Write, "A hen?", "bob")] };
        game = Rules.ShowDuel(Rules.Pair(Rules.Approve(Rules.Forge(game, 0, Fake("ann", "something made up")), "ann"), ["ann"], () => true), 0, Now);

        var left = Rules.Erase(game, "ann", Here("ann", "bob"));

        Assert.Equal((Phase.Lobby, "bob"), (left.Phase, Assert.Single(left.Players).Id));
        Assert.Equal("his", Assert.Single(left.Waiting).Id);
        var everything = System.Text.Json.JsonSerializer.Serialize(left);
        Assert.DoesNotContain("ann", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("cow", everything, StringComparison.Ordinal);
        Assert.Contains("moo", everything, StringComparison.Ordinal);
    }

    [Fact]
    public void DeletingInAGameOneOnlyWatchesDisturbsNobody()
    {
        var game = Answered("ann", "bob");
        Assert.Same(game, Rules.Erase(game, "cat", Here("ann", "bob", "cat")));
    }

    [Fact]
    public void ACardNeverHasAFriendsQuestion()
    {
        Duel About(string by, int side) => new("ann", new Question("q", Kind.Write, "What?", by), Answer.Of("real"), Answer.Of("fake"), true, 1) { Guesses = new Dictionary<string, int> { ["bob"] = side } };

        var ready = About("", 0);
        Assert.Same(ready, Rules.BestOf(new Game { Phase = Phase.Final, Past = [About("bob", 1), ready] }, "ann"));
        Assert.Null(Rules.BestOf(new Game { Phase = Phase.Final, Past = [About("bob", 1)] }, "ann"));
    }

    [Fact]
    public void ANameThatBeginsWithAnEmojiShowsAllOfIt()
    {
        Assert.Equal("👩‍🚀", Look.InitialOf("👩‍🚀 Ann"));
        Assert.Equal("Å", Look.InitialOf("åke"));
    }

    [Theory]
    [InlineData("it’s “fine”…", "it's \"fine\"...")]
    [InlineData("  two\n\nlines ", "two lines")]
    public void WhatAPhoneChangesInTheTextIsTakenBack(string typed, string clean) => Assert.Equal(clean, Rules.Clean(typed, 100));

    [Fact]
    public void CuttingALineNeverBreaksAnEmoji()
    {
        Assert.Equal("ab", Rules.Clean("ab😀", 2));
        Assert.Equal("ab", Rules.Clean("ab😀", 3));
        Assert.Equal("ab", Rules.Clean("ab👩‍🚀", 5));
    }

    [Fact]
    public void ADrawingFromAPageIsKeptWithinThePaperAndTheLimits()
    {
        IReadOnlyList<IReadOnlyList<int>> ink = [[-50, 2000, 7], [1], .. Enumerable.Range(0, 100).Select(_ => Enumerable.Repeat(5, 400).ToArray())];
        var clean = Rules.Clean(ink);
        Assert.Equal([0, 1000], clean[0]);
        Assert.True(clean.Count <= Rules.MostStrokes && clean.Sum(s => s.Count) <= Rules.MostPoints * 2);
    }
}

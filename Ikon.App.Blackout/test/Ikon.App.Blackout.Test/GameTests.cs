/// <summary>The clock, the locks and what counts as solved.</summary>
public class GameTests
{
    private static Game New(int seed = 5) => Stands.Game(Sample.Things, seed);

    [Fact]
    public void OpeningEveryLockWinsAndCostsNoTime()
    {
        var game = New();
        Assert.Equal(Outcome.Solved, Stands.Open(game));
        Assert.Equal(Outcome.Solved, Stands.Open(game));
        Assert.Equal(Outcome.Solved, Stands.Open(game));
        Assert.Equal(Phase.Play, game.Phase);
        Assert.Equal(Outcome.Won, Stands.Open(game));
        Assert.Equal(Phase.Won, game.Phase);
        Assert.Equal(4, game.At);
        Assert.Equal(Game.Feel.Seconds, game.Left);
        Assert.Equal(0, game.Mistakes);
        Assert.Null(game.Current);
    }

    [Fact]
    public void AWrongThingCostsTimeAndCountsAsAMistake()
    {
        var game = New();
        Assert.Equal(Outcome.Wrong, game.Scan(Stands.Wrong(game).Id));
        Assert.Equal(Game.Feel.Seconds - Game.Feel.WrongCost, game.Left);
        Assert.Equal(1, game.Mistakes);
        Assert.Equal(0, game.At);
    }

    [Fact]
    public void AThingThatIsNotInTheRoomDoesNothing()
    {
        var game = New();
        Assert.Equal(Outcome.Ignored, game.Scan(99));
        Assert.Equal(Game.Feel.Seconds, game.Left);
    }

    [Fact]
    public void TheKeypadOpensOnItsThingAndTakesOnlyItsCode()
    {
        var game = New();
        Stands.Open(game);
        var code = Assert.IsType<CodeLock>(game.Current);
        Assert.Equal(Outcome.Ignored, game.Enter(code.Code));
        Assert.Equal(Outcome.Wrong, game.Scan(Stands.Wrong(game).Id));
        Assert.Equal(Outcome.Opened, game.Scan(code.At.Id));
        Assert.True(game.IsKeypadOpen);
        Assert.Equal(Outcome.Ignored, game.Scan(code.At.Id));
        Assert.Equal(Outcome.Ignored, game.Enter([1, 2]));
        int[] wrong = [code.Code[0] % 9 + 1, code.Code[1], code.Code[2]];
        Assert.Equal(Outcome.Wrong, game.Enter(wrong));
        Assert.Equal(2, game.Mistakes);
        Assert.Equal(Outcome.Solved, game.Enter(code.Code));
        Assert.False(game.IsKeypadOpen);
    }

    [Fact]
    public void AWrongWireUndoesTheOnesBeforeIt()
    {
        var game = New();
        Stands.Open(game);
        Stands.Open(game);
        var wiring = Assert.IsType<OrderLock>(game.Current);
        Assert.Equal(Outcome.Right, game.Scan(wiring.Order[0].Id));
        Assert.Equal(Outcome.Ignored, game.Scan(wiring.Order[0].Id));
        Assert.Equal(Outcome.Right, game.Scan(wiring.Order[1].Id));
        Assert.Equal(2, game.Wired.Count);
        Assert.Equal(Outcome.Wrong, game.Scan(wiring.Order[3].Id));
        Assert.Empty(game.Wired);
        Assert.Equal(Outcome.Solved, Stands.Open(game));
    }

    [Fact]
    public void TheGameIsLostWhenTheClockRunsOut()
    {
        var game = New();
        Assert.False(game.Advance(Game.Feel.Seconds - Game.Feel.LowAt - 1));
        Assert.True(game.Advance(2));
        Assert.False(game.Advance(2));
        Assert.Equal(Phase.Play, game.Phase);
        game.Advance(Game.Feel.LowAt);
        Assert.Equal(Phase.Lost, game.Phase);
        Assert.Equal(0, game.Left);
        Assert.Equal(Outcome.Ignored, Stands.Open(game));
        Assert.Null(game.Hint());
    }

    [Fact]
    public void AMistakeCanBeTheLastSecond()
    {
        var game = New();
        game.Advance(Game.Feel.Seconds - Game.Feel.WrongCost);
        Assert.Equal(Outcome.Wrong, game.Scan(Stands.Wrong(game).Id));
        Assert.Equal(Phase.Lost, game.Phase);
    }

    [Fact]
    public void NothingCountsAfterAWin()
    {
        var game = New();

        for (var i = game.Chain.Locks.Count; i > 0; i--)
        {
            Stands.Open(game);
        }

        Assert.Equal(Phase.Won, game.Phase);
        Assert.Equal(Outcome.Ignored, game.Scan(0));
        Assert.False(game.Advance(1000));
        Assert.Equal(Phase.Won, game.Phase);
    }

    [Fact]
    public void AHintCostsTimeAndThereAreTwoForEachLock()
    {
        var game = New();
        var fuse = Assert.IsType<FindLock>(game.Current);
        var first = game.Hint();
        var second = game.Hint();
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.DoesNotContain(fuse.Target.Label, first + second, StringComparison.Ordinal);
        Assert.Equal(Game.Feel.Seconds - 2 * Game.Feel.HintCost, game.Left);
        Assert.NotNull(game.WhyNotHint);
        Assert.Null(game.Hint());
        Assert.Equal(2, game.Hints);

        Stands.Open(game);
        Assert.Equal(Game.Feel.HintsPerLock, game.HintsLeft);
        Assert.Empty(game.Told);
    }

    [Fact]
    public void HintsForTheKeypadAndTheWiringAreTrue()
    {
        var game = New();
        Stands.Open(game);
        var code = Assert.IsType<CodeLock>(game.Current);
        Assert.EndsWith($"{code.Code[0]}.", game.Hint(), StringComparison.Ordinal);
        Assert.EndsWith($"{code.Code[2]}.", game.Hint(), StringComparison.Ordinal);
        Stands.Open(game);
        var wiring = Assert.IsType<OrderLock>(game.Current);
        game.Scan(wiring.Order[0].Id);
        Assert.Contains(wiring.Order[1].Label, game.Hint(), StringComparison.Ordinal);
    }

    [Fact]
    public void NoHintWhenItWouldCostTheGame()
    {
        var game = New();
        game.Advance(Game.Feel.Seconds - Game.Feel.HintCost);
        Assert.Null(game.Hint());
        Assert.Equal(Phase.Play, game.Phase);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    public void EveryClueIsHeldByExactlyOnePerson(int people)
    {
        var game = New();
        var names = Enumerable.Range(0, people).Select(i => $"p{i}").ToList();

        for (var i = game.Chain.Locks.Count; i > 0; i--)
        {
            var hands = game.Deal(names);
            Assert.Equal(game.Current!.Texts.Order(StringComparer.Ordinal), hands.Values.SelectMany(h => h).Order(StringComparer.Ordinal));
            Assert.Equal(people, hands.Count);

            if (people >= 2 && people <= game.Current.Texts.Count)
            {
                Assert.All(hands.Values, h => Assert.NotEmpty(h));
            }

            Stands.Open(game);
        }

        Assert.Equal(Phase.Won, game.Phase);
    }

    [Fact]
    public void WhatAHintGaveAwayGoesToEverybody()
    {
        var game = New();
        var hint = game.Hint()!;
        Assert.All(game.Deal(["a", "b", "c"]).Values, h => Assert.Contains(hint, h));
    }

    [Fact]
    public void ThePersonWithTheMostCluesChangesFromLockToLock()
    {
        var game = New();
        var most = new HashSet<string>();

        for (var i = game.Chain.Locks.Count; i > 0; i--)
        {
            most.Add(game.Deal(["a", "b", "c", "d", "e", "f", "g", "h"]).First(h => h.Value.Count > 0).Key);
            Stands.Open(game);
        }

        Assert.Equal(Phase.Won, game.Phase);
        Assert.True(most.Count > 1);
    }

    [Fact]
    public void TheThingsWhoseLockIsOpenStayMarked()
    {
        var game = New();
        var fuse = ((FindLock)game.Current!).Target;
        Assert.Empty(game.Opened);
        Stands.Open(game);
        Assert.Equal([fuse], game.Opened);
        var keypad = ((CodeLock)game.Current!).At;
        game.Scan(keypad.Id);
        Assert.Equal([fuse, keypad], game.Opened);
        Stands.Open(game);
        Assert.Equal([fuse, keypad], game.Opened);
        Stands.Open(game);
        var breaker = ((FindLock)game.Current!).Target;
        Stands.Open(game);
        Assert.Equal([fuse, keypad, breaker], game.Opened);
    }
}

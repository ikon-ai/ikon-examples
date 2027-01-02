public class KeeperTests
{
    private const string Sam = "sam", Kim = "kim";

    private static readonly Kept Home = new(new Trip(60.2, 24.9, 9 * 3600, 45), [new Change(ChangeKind.Close, "Metro closed", [1], [])]);

    private readonly Clock _clock = new();
    private readonly Memory _memory = new();
    private readonly Keeper _keeper;

    public KeeperTests() => _keeper = new Keeper(_memory, _clock);

    [Fact]
    public async Task ADayHasSoManyQuestionsAndTheNextDayBeginsAnew()
    {
        for (var i = Allowance.QuestionsPerDay - 1; i >= 0; i--)
        {
            Assert.False(await _keeper.IsEnoughAsync(Sam));
            Assert.Equal(i, await _keeper.AskAsync(Sam));
        }

        Assert.True(await _keeper.IsEnoughAsync(Sam));
        Assert.Null(await _keeper.AskAsync(Sam));

        // Somebody else has a day of their own
        Assert.NotNull(await _keeper.AskAsync(Kim));

        _clock.Now = _clock.Now.AddDays(1);
        Assert.False(await _keeper.IsEnoughAsync(Sam));
        Assert.NotNull(await _keeper.AskAsync(Sam));
    }

    [Fact]
    public async Task DeletingYourDataDoesNotGiveANewDay()
    {
        for (var i = 0; i < Allowance.QuestionsPerDay; i++)
        {
            await _keeper.AskAsync(Sam);
        }

        await _keeper.ForgetAsync(Sam);

        Assert.True(await _keeper.IsEnoughAsync(Sam));
        Assert.Null(await _keeper.AskAsync(Sam));
    }

    [Fact]
    public async Task DeletingTakesOnlyYourOwn()
    {
        await _keeper.KeepAsync(Sam, Home, _clock.Now);
        await _keeper.KeepAsync(Kim, Home, _clock.Now);

        await _keeper.ForgetAsync(Sam);

        Assert.Null(await _keeper.ArriveAsync(Sam));
        Assert.Same(Home, await _keeper.ArriveAsync(Kim));
    }

    [Fact]
    public async Task WhatWasBegunBeforeADeletionIsNotKeptAfterIt()
    {
        var begun = _clock.Now;
        _clock.Now = begun.AddSeconds(30);
        await _keeper.ForgetAsync(Sam);
        _clock.Now = begun.AddSeconds(90);

        // The planner is done only now
        Assert.False(await _keeper.KeepAsync(Sam, Home, begun));
        Assert.Null(await _keeper.ArriveAsync(Sam));

        // What the person does after deleting is kept again
        Assert.True(await _keeper.KeepAsync(Sam, Home, _clock.Now));
        Assert.Same(Home, await _keeper.ArriveAsync(Sam));
    }

    [Fact]
    public async Task ADeletionThatRunsWhileSomethingIsSavedStillTakesIt()
    {
        var begun = _clock.Now;
        _memory.AfterKeeping = () => _keeper.ForgetAsync(Sam);

        Assert.False(await _keeper.KeepAsync(Sam, Home, begun));
        Assert.Null(await _keeper.ArriveAsync(Sam));
    }

    [Fact]
    public async Task WhatNobodyCameForInNinetyDaysIsDeletedAndComingKeepsIt()
    {
        await _keeper.KeepAsync(Sam, Home, _clock.Now);
        await _keeper.KeepAsync(Kim, Home, _clock.Now);
        await _keeper.AskAsync(Sam);
        await _keeper.ForgetAsync("lee");

        _clock.Now = _clock.Now.AddDays(60);
        Assert.NotNull(await _keeper.ArriveAsync(Kim));
        Assert.Equal(0, await _keeper.ForgetUnusedAsync());

        _clock.Now = _clock.Now.AddDays(31);
        Assert.Equal(1, await _keeper.ForgetUnusedAsync());
        Assert.Null(await _keeper.ArriveAsync(Sam));
        Assert.Same(Home, await _keeper.ArriveAsync(Kim));

        // Counts of earlier days and old marks of deletions go too
        Assert.Equal(0, _memory.Counts);
        Assert.Equal(0, _memory.Marks);
    }

    [Fact]
    public void OnlyTheStartThatEverybodyGetsNeedsNoKeeping()
    {
        Assert.True(Kept.First.IsFirst);
        Assert.True(new Kept(Kept.First.Trip, []).IsFirst);
        Assert.False((Kept.First with { Trip = Kept.First.Trip with { Minutes = 45 } }).IsFirst);
        Assert.False(Home.IsFirst);
    }

    [Fact]
    public void AQuestionIsCutToWhatThePageAllowsWhateverThePageSends()
    {
        Assert.Equal(Allowance.LongestQuestion, Allowance.Cut(new string('a', 100_000)).Length);
        Assert.Equal("a b", Allowance.Cut("  a b \n"));
        Assert.Equal("", Allowance.Cut("   "));
    }
}

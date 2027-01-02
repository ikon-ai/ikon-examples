public class KeepingTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AWinThatIsBeingWrittenIsDeletedWithTheRest()
    {
        var keeping = new Keeping();
        var rows = new List<string> { "old win" };
        var database = new TaskCompletionSource();
        var saving = keeping.SaveAsync("mia", Noon, async () =>
        {
            await database.Task;
            rows.Add("win");
        });
        var forgetting = keeping.ForgetAsync("mia", Noon.AddSeconds(1), async () => rows.Clear());
        database.SetResult();
        await Task.WhenAll(saving, forgetting);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task WhatBeganBeforeADeletionIsNotWrittenAfterItButNewThingsAre()
    {
        var keeping = new Keeping();
        var rows = new List<string>();
        await keeping.ForgetAsync("mia", Noon, async () => rows.Clear());

        Assert.False(await keeping.SaveAsync("mia", Noon.AddSeconds(-30), async () => rows.Add("win from before")));
        Assert.True(await keeping.SaveAsync("leo", Noon.AddSeconds(-30), async () => rows.Add("leo's win")));
        Assert.True(await keeping.SaveAsync("mia", Noon.AddSeconds(5), async () => rows.Add("new win")));
        Assert.Equal(["leo's win", "new win"], rows);
    }

    [Fact]
    public async Task AFailedDeletionStillKeepsOldThingsOut()
    {
        var keeping = new Keeping();
        await Assert.ThrowsAsync<IOException>(() => keeping.ForgetAsync("mia", Noon, () => throw new IOException()));

        Assert.False(await keeping.SaveAsync("mia", Noon, () => throw new InvalidOperationException("It must not be written")));
    }
}

public class NameTests
{
    [Fact]
    public void WhoeverHasNoNameHasANicknameThatNobodyElseInTheListHas()
    {
        var names = Words.NamesOf([("a", "Mia"), ("b", null), ("b", ""), ("c", "Leo")]);

        Assert.Equal(["Mia", "Leo"], [names[0], names[3]]);
        Assert.Equal(4, names.Distinct().Count());
        Assert.DoesNotContain("", names);
    }

    [Fact]
    public void WhoeverIsForgottenLeavesNoNameInWhatHeNoticed()
    {
        IReadOnlyList<Habit> habits = [new(HabitKind.DodgesLeft, "Mia", 9, 10), new(HabitKind.HelpsSameFriend, "Leo", 5, 5, Friend: "Mia"), new(HabitKind.StaysClose, "Leo", 20, 20), new(HabitKind.DodgesLeft, null, 20, 30)];

        Assert.Equal([HabitKind.StaysClose, HabitKind.DodgesLeft], Habits.Without(habits, "Mia").Select(h => h.Kind));
        Assert.DoesNotContain(Habits.Without(habits, "Mia"), h => h.Text.Contains("Mia", StringComparison.Ordinal));
    }

    [Fact]
    public void ANewNameCountsWithWhatWasCountedUnderTheOldOne()
    {
        var leo = new Tally { Helps = { ["Mia"] = 3, ["Noodle"] = 1 } };
        leo.Rename("Mia", "Noodle");
        Assert.Equal(4, Assert.Single(leo.Helps).Value);

        leo.Rename("Noodle", "Noodle");
        Assert.Equal(4, leo.Helps["Noodle"]);
    }
}

public class AllowanceTests
{
    [Theory]
    [InlineData(Costly.Round)]
    [InlineData(Costly.Answer)]
    [InlineData(Costly.Greeting)]
    [InlineData(Costly.Name)]
    public void TheLastOneOfADayIsAllowedAndTheNextIsNot(Costly what)
    {
        Assert.Null(Allowance.WhyNot(what, Allowance.Most(what)));
        Assert.NotNull(Allowance.WhyNot(what, Allowance.Most(what) + 1));
    }
}

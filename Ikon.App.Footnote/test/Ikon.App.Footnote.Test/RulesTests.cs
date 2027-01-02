public class RulesTests
{
    [Fact]
    public void TheLastOneOfADayIsGivenAndTheNextIsNot()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
        }
    }

    [Fact]
    public async Task NothingFromBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        var arrived = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        var wrote = 0;

        await keeping.ForgetAsync("u", arrived.AddSeconds(5), () => Task.CompletedTask);

        Assert.Null(await keeping.KeepAsync("u", arrived, async () => (object?)++wrote));
        Assert.NotNull(await keeping.KeepAsync("u", arrived.AddSeconds(6), async () => (object?)++wrote));
        Assert.NotNull(await keeping.KeepAsync("other", arrived, async () => (object?)++wrote));
        Assert.Equal(2, wrote);
    }

    [Fact]
    public async Task ADeletionWaitsForAWriteThatIsUnderWayAndThenDeletesWhatItWrote()
    {
        var keeping = new Keeping();
        var began = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        var writing = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();

        var write = keeping.KeepAsync("u", began, async () =>
        {
            order.Add("write begins");
            var written = await writing.Task;
            order.Add("write ends");
            return written;
        });
        var forget = keeping.ForgetAsync("u", began.AddSeconds(1), () =>
        {
            order.Add("delete");
            return Task.CompletedTask;
        });

        // The deletion has not run while the write holds the person's gate
        Assert.False(forget.IsCompleted);
        Assert.Equal(["write begins"], order);

        writing.SetResult("row");
        await forget;

        Assert.Equal("row", await write);
        Assert.Equal(["write begins", "write ends", "delete"], order);
        Assert.Null(await keeping.KeepAsync("u", began, async () => (object?)"late"));
    }

    [Fact]
    public async Task WhatIsSavedOfAnUploadBeganWhenItsPlaceWasTaken()
    {
        var (place, keeping) = (new OneAtATime(), new Keeping());
        var start = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

        // The file begins to arrive, and the person deletes their data while it is on its way
        var hold = place.Take(page: 1, start);
        Assert.NotNull(hold);
        Assert.Equal(start, hold.Since);
        Assert.False(keeping.IsForgottenSince("u", hold.Since));
        await keeping.ForgetAsync("u", start.AddSeconds(5), () => Task.CompletedTask);

        Assert.True(keeping.IsForgottenSince("u", hold.Since));
    }

    [Fact]
    public void OnlyTheHoldThatHasThePlaceGivesItBack()
    {
        var place = new OneAtATime();
        var now = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

        var first = place.Take(page: 1, now);
        Assert.NotNull(first);
        Assert.Null(place.Take(page: 2, now));

        // Page 1 closes and its place is freed. Page 2 begins a document
        Assert.True(place.Release(first));
        var second = place.Take(page: 2, now);
        Assert.NotNull(second);

        // The upload of page 1 is reported as failed only now. The place of page 2 stays taken
        Assert.Null(place.Of(1));
        Assert.False(place.Release(first));
        Assert.False(place.Release(null));
        Assert.True(place.IsTaken);
        Assert.Same(second, place.Of(2));
        Assert.Null(place.Take(page: 3, now));

        Assert.True(place.Release(second));
        Assert.False(place.IsTaken);
    }

    [Fact]
    public void ASlowReadDoesNotReplaceWhatThePageDidAfterIt()
    {
        var turns = new Turns();

        // The page opens an earlier answer, which is slow. Then the person asks a question
        var opening = turns.Begin(page: 1);
        var other = turns.Begin(page: 2);
        Assert.True(turns.IsStill(1, opening));
        var asking = turns.Begin(page: 1);

        Assert.False(turns.IsStill(1, opening));
        Assert.True(turns.IsStill(1, asking));
        Assert.True(turns.IsStill(2, other));

        // A page that has closed waits for nothing
        turns.Leave(1);
        Assert.False(turns.IsStill(1, asking));
    }

    [Theory]
    [InlineData("Write to anna@example.org for details")]
    [InlineData("See example.nl for the rules")]
    [InlineData("See Example.COM for the rules")]
    [InlineData("See example.no/rules")]
    [InlineData("Call 22 33 44 55 now")]
    [InlineData("Call 040-1234567 now")]
    [InlineData("See www.example.org")]
    [InlineData("See example.com/rules")]
    [InlineData("Call +358 40 123 4567 now")]
    public void AnAddressIsFound(string text)
    {
        Assert.NotNull(Decency.Address(text));
    }

    [Theory]
    [InlineData("The penalty is 0.5% of the value, up to 10%.")]
    [InlineData("Clause 4.2 applies from 1 February 2026.")]
    [InlineData("Orders over 10 000 euros need a signature.")]
    [InlineData("It is valid 01.01.2026-31.12.2026.")]
    [InlineData("The meeting is on 2026-12-26 at 14:00.")]
    [InlineData("The budget is 12 500 000 euros, or 1,250,000.50 dollars.")]
    [InlineData("Sign it. The next step follows. See p. 12 and no. 5.")]
    public void FiguresAndDatesAreNoAddress(string text)
    {
        Assert.Null(Decency.Address(text));
    }

    [Fact]
    public void WhatCouldNotBeCheckedIsNotShown()
    {
        Assert.False(Decency.MayShow([]));
        Assert.False(Decency.MayShow([("violence", double.NaN)]));
        Assert.False(Decency.MayShow([("violence", 0.1), ("hate", 0.5)]));
        Assert.True(Decency.MayShow([("violence", 0.1), ("hate", 0.2)]));
    }

    [Fact]
    public void ATextIsCutBetweenCharactersAndNeverInsideOne()
    {
        // The third place is the first half of an emoji, which no database saves by itself
        Assert.Equal("ab", Stored.Cut("ab\U0001F600cd", 3));
        Assert.Equal("ab\U0001F600", Stored.Cut("ab\U0001F600cd", 4));
        Assert.Equal("abc", Stored.Cut("abc", 3));
    }

    [Fact]
    public void ANameAndAQuestionAreOneLineOfALengthThatIsKept()
    {
        Assert.Equal(Stored.LongestName, Stored.Name(new string('a', 200)).Length);
        Assert.Equal(Stored.LongestQuestion, Stored.Question(new string('b', 2000)).Length);
        Assert.Equal("Document", Stored.Name(" \u0000<> "));
        Assert.Equal("What is the rate?", Stored.Question("  What is\nthe\trate?  "));
    }

    [Fact]
    public void OnlyWhatCanBeAnIdIsLookedUp()
    {
        Assert.True(Stored.MayBeId("abc123XYZ"));
        Assert.False(Stored.MayBeId("abc 123"));
        Assert.False(Stored.MayBeId("a'; DROP TABLE x; --"));
        Assert.False(Stored.MayBeId(new string('a', 41)));
        Assert.False(Stored.MayBeId(""));
    }
}

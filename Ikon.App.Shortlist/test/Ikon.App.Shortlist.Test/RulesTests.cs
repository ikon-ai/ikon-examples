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
        Assert.False(place.Release(first));
        Assert.False(place.Release(null));
        Assert.Null(place.Take(page: 3, now));

        Assert.True(place.Release(second));
        Assert.NotNull(place.Take(page: 3, now));
    }

    [Fact]
    public void ASlowReadDoesNotReplaceWhatThePageDidAfterIt()
    {
        var turns = new Turns();

        // The page opens the comparison, which is slow. Then the person changes a weight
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
    public void ANameIsOneLineOfALengthThatIsKept()
    {
        Assert.Equal(Stored.LongestName, Stored.Name(new string('a', 200)).Length);
        Assert.Equal("Document", Stored.Name(" \u0000<> "));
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

    [Fact]
    public async Task ADeletionThatFailedLeavesThePersonsThingsToBeSavedAsBefore()
    {
        var keeping = new Keeping();
        var (before, at) = (DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("u", at, () => throw new InvalidOperationException()));

        // Nothing was deleted, so what began before is still kept: it was dropped without a word before, for as long as the instance lived
        Assert.False(keeping.IsForgottenSince("u", before));
        Assert.Equal("kept", await keeping.KeepAsync("u", before, () => Task.FromResult<string?>("kept")));

        // An earlier deletion that did succeed still holds after a later one fails
        await keeping.ForgetAsync("u", at, () => Task.CompletedTask);
        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("u", at.AddMinutes(5), () => throw new InvalidOperationException()));
        Assert.True(keeping.IsForgottenSince("u", before));
        Assert.False(keeping.IsForgottenSince("u", at.AddMinutes(1)));
    }

    /// <summary>A stand-in for the table of comparisons: it keeps a state only under a higher number than it has, as the save statement does.</summary>
    private sealed class Shelf
    {
        public string? Kept { get; private set; }
        public long Version { get; private set; }
        public Queue<bool> Fails { get; } = new();

        public Task<bool> WriteAsync(string value, long version, DateTimeOffset since)
        {
            if (Fails.TryDequeue(out var fails) && fails)
            {
                throw new TimeoutException();
            }

            if (version > Version)
            {
                (Kept, Version) = (value, version);
            }

            return Task.FromResult(true);
        }
    }

    [Fact]
    public async Task ALateRetryNeverPutsAnOlderComparisonOverANewerOne()
    {
        var (latest, keeping, shelf) = (new Latest<string>("", DateTimeOffset.UnixEpoch), new Keeping(), new Shelf());
        var first = latest.Change(_ => "with the offer");
        shelf.Fails.Enqueue(true);

        // The first save fails. While it waits to try again, the person deletes the offer, and that change is saved
        var saved = await latest.SaveAsync(first, keeping, "u", shelf.WriteAsync, async _ =>
        {
            var second = latest.Change(_ => "without the offer");
            Assert.Equal(Kept.Saved, await latest.SaveAsync(second, keeping, "u", shelf.WriteAsync, _ => Task.CompletedTask, 3));
        }, 3);

        // The retry finds that it is no longer the newest and writes nothing: the deleted offer's findings do not come back
        Assert.Equal(Kept.Superseded, saved);
        Assert.Equal("without the offer", shelf.Kept);
    }

    [Fact]
    public async Task ASaveIsTriedAgainAndSaysWhenItCouldNotBeMadeOrWasForgotten()
    {
        var (latest, keeping, shelf) = (new Latest<string>("", DateTimeOffset.UnixEpoch), new Keeping(), new Shelf());
        var version = latest.Change(_ => "one");
        shelf.Fails.Enqueue(true);
        shelf.Fails.Enqueue(true);
        Assert.Equal(Kept.Saved, await latest.SaveAsync(version, keeping, "u", shelf.WriteAsync, _ => Task.CompletedTask, 3));
        Assert.Equal("one", shelf.Kept);

        var failing = latest.Change(_ => "two");
        Enumerable.Repeat(true, 3).ToList().ForEach(shelf.Fails.Enqueue);
        Assert.Equal(Kept.Failed, await latest.SaveAsync(failing, keeping, "u", shelf.WriteAsync, _ => Task.CompletedTask, 3));
        Assert.Equal("one", shelf.Kept);

        // The person deleted their data after the state began: it is not written. A state that begins after the deletion is
        await keeping.ForgetAsync("u", DateTimeOffset.UnixEpoch.AddMinutes(1), () => Task.CompletedTask);
        Assert.Equal(Kept.Forgotten, await latest.SaveAsync(latest.Touch(), keeping, "u", shelf.WriteAsync, _ => Task.CompletedTask, 3));
        Assert.Equal("one", shelf.Kept);
        var fresh = latest.Reset("three", shelf.Version, DateTimeOffset.UnixEpoch.AddMinutes(2));
        Assert.Equal(Kept.Saved, await latest.SaveAsync(fresh, keeping, "u", shelf.WriteAsync, _ => Task.CompletedTask, 3));
        Assert.Equal("three", shelf.Kept);
    }

    [Fact]
    public void AStateThatWasReadIsNewerThanEveryChangeBeforeItAndAChangeThatThrowsChangesNothing()
    {
        var latest = new Latest<string>("", DateTimeOffset.UnixEpoch);
        var early = latest.Change(_ => "typed before the read ended");
        var read = latest.Reset("from the database", 40, DateTimeOffset.UnixEpoch);
        Assert.True(read > 40);
        Assert.Null(latest.ToSave(early));
        Assert.True(latest.Change(v => v + "!") > read);

        Assert.Throws<OverflowException>(() => latest.Change(_ => throw new OverflowException()));
        Assert.Equal("from the database!", latest.Value);
    }

    [Fact]
    public void ProposedWeightsAreBoundToTheRequirementsTheyWereSetFor()
    {
        string[] ids = ["a1", "b2", "c3"];
        var written = Proposal.Write([9, 1, 5], ids);
        Assert.Equal([9, 1, 5], Proposal.Read(written, ids).Weights);
        Assert.False(Proposal.Read(written, ids).IsStale);

        // The owner replaced the second requirement. The weights are not put on the new list: 1 would land on a requirement that the colleague never saw
        Assert.Equal((null, true), Proposal.Read(written, ["a1", "x9", "c3"]));
        Assert.Equal((null, true), Proposal.Read(written, ["a1", "b2"]));
        Assert.Equal((null, true), Proposal.Read(written, ["b2", "a1", "c3"]));

        // What is no proposal at all is none, and is not called stale
        Assert.Equal((null, false), Proposal.Read("9.1.5", ids));
        Assert.Equal((null, false), Proposal.Read("9.1.11~abcdef", ids));
        Assert.Equal((null, false), Proposal.Read(new string('1', Proposal.Longest + 1), ids));
        Assert.Equal((null, false), Proposal.Read(null, ids));
    }

    [Theory]
    [InlineData("Laptop 40 1200 48000")]
    [InlineData("Laptop | 40 | 1200 | 48000")]
    [InlineData("Order 2026 1187 44 12 for 40 units")]
    public void ARowOfAPriceTableIsNoPhoneNumber(string text) => Assert.Null(Decency.Address(text));

    [Theory]
    [InlineData("call +358 40 123 4567")]
    [InlineData("our desk is at 040 123 4567")]
    [InlineData("tel. 9 123 4567")]
    [InlineData("Phone: 555 123 4567")]
    public void APhoneNumberIsStillFound(string text) => Assert.NotNull(Decency.Address(text));

    [Fact]
    public void AnAddressIsFoundInALongTextToo()
    {
        Assert.NotNull(Decency.Address(new string('x', Decency.Longest * 2 + 17) + " write to sam@example.com"));
        Assert.Null(Decency.Address(new string('x', Decency.Longest * 3)));
    }
}

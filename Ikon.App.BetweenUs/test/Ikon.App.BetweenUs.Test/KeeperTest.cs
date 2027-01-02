using static Rooms;

/// <summary>What is kept when two people choose to keep a transcript, who can read it, and what a deletion takes.</summary>
public class KeeperTest
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static Kept Transcript(string id = "t1") => new(id, Noon, "en", "es",
    [
        new KeptLine(1, Side.Near, Sam, "Hello", "Hola", "en", "es"),
        new KeptLine(2, Side.Far, Kim, "Gracias", "Thanks", "es", "en"),
    ]);

    [Fact]
    public void Keepable_IsOnlyWhatTheOtherHalfRead()
    {
        var room = OnePhone.Delivered(Side.Near, "Hello", "Hola");
        room = Rules.Say(room, room.Talk, Sam, Side.Near, "Doubted", isSure: false).Room;
        room = Rules.Say(room, room.Talk, Sam, Side.Far, "En camino", isSure: true).Room;

        var line = Assert.Single(Keeper.Keepable(room));
        Assert.Equal(("Hello", "Hola", Sam), (line.Original, line.Translation, line.By));
    }

    [Fact]
    public async Task Keep_IsReadByItsHoldersAndNobodyElse()
    {
        var keeper = new Keeper(new Memory(), new Clock(Noon));

        Assert.True(await keeper.KeepAsync(Transcript(), [Sam, Kim], Noon));
        Assert.Equal(2, (await keeper.ReadAsync(Kim, "t1"))!.Lines.Count);
        Assert.Single(await keeper.TitlesAsync(Sam));
        Assert.Null(await keeper.ReadAsync("eve", "t1"));
        Assert.Empty(await keeper.TitlesAsync("eve"));
    }

    [Fact]
    public async Task Keep_NothingDelivered_KeepsNothing()
    {
        var memory = new Memory();

        Assert.False(await new Keeper(memory, new Clock(Noon)).KeepAsync(Transcript() with { Lines = [] }, [Sam], Noon));
        Assert.Empty(memory.Transcripts);
    }

    [Fact]
    public async Task Keep_AfterOneOfTheTwoDeletedTheirData_HasNeitherTheirCopyNorTheirWords()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        clock.Now = Noon.AddSeconds(5);
        await new Keeper(memory, clock).ForgetAsync(Sam);

        Assert.True(await keeper.KeepAsync(Transcript(), [Sam, Kim], begun: Noon));
        Assert.Null(await keeper.ReadAsync(Sam, "t1"));
        Assert.Equal("Gracias", Assert.Single((await keeper.ReadAsync(Kim, "t1"))!.Lines).Original);
    }

    [Fact]
    public async Task Keep_ADeletionThatRunsWhileItIsWritten_LeavesNothingOfThatPerson()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        memory.AfterWrite = () => new Keeper(memory, clock).ForgetAsync(Sam);

        Assert.False(await keeper.KeepAsync(Transcript() with { Lines = [new KeptLine(1, Side.Near, Sam, "Hello", "Hola", "en", "es")] }, [Sam], Noon));
        Assert.Empty(memory.Transcripts);
        Assert.Empty(memory.Holders);
    }

    // Sam deleted their data, came back and kept another conversation. A save that finds the mark must not take that too
    [Fact]
    public async Task Keep_AfterADeletion_TakesNothingThePersonKeptSince()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        clock.Now = Noon.AddSeconds(5);
        await keeper.ForgetAsync(Sam);
        clock.Now = Noon.AddMinutes(1);
        await keeper.KeepAsync(Transcript("later"), [Sam], begun: clock.Now);
        await keeper.ChooseAsync(Sam, new Choice("en", "fi"), clock.Now);

        Assert.True(await keeper.KeepAsync(Transcript(), [Sam, Kim], begun: Noon));

        Assert.Null(await keeper.ReadAsync(Sam, "t1"));
        Assert.Equal(2, (await keeper.ReadAsync(Sam, "later"))!.Lines.Count);
        Assert.NotNull(await keeper.ChoiceAsync(Sam));
    }

    // Sam came into the conversation after it began, and after deleting their data. The time that counts is Sam's own
    [Fact]
    public async Task Keep_SomebodyWhoCameAfterTheirDeletion_HoldsTheirCopy()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        clock.Now = Noon.AddSeconds(5);
        await keeper.ForgetAsync(Sam);

        Assert.True(await keeper.KeepAsync(Transcript(), [Sam, Kim], begun: Noon, since: new Dictionary<string, DateTimeOffset> { [Sam] = Noon.AddSeconds(10) }));
        Assert.Equal(2, (await keeper.ReadAsync(Sam, "t1"))!.Lines.Count);
    }

    // What was said into a phone that is no holder is checked for a deletion like the holders are
    [Fact]
    public async Task Keep_ALineOfSomebodyWhoDeletedTheirDataAndHoldsNoCopy_IsNotKept()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        clock.Now = Noon.AddSeconds(5);
        await keeper.ForgetAsync(Kim);

        Assert.True(await keeper.KeepAsync(Transcript(), [Sam], begun: Noon));
        Assert.Equal("Hello", Assert.Single((await keeper.ReadAsync(Sam, "t1"))!.Lines).Original);
    }

    [Fact]
    public async Task Keep_ThatFailsAfterItWasWritten_LeavesNothing_AndTriedAgainWritesOneTranscript()
    {
        var memory = new Memory();
        var keeper = new Keeper(memory, new Clock(Noon));
        memory.AfterWrite = () => throw new TimeoutException();

        await Assert.ThrowsAsync<TimeoutException>(() => keeper.KeepAsync(Transcript(), [Sam, Kim], Noon));
        Assert.Empty(memory.Transcripts);
        Assert.Empty(memory.Holders);

        Assert.True(await keeper.KeepAsync(Transcript(), [Sam, Kim], Noon));
        Assert.True(await keeper.KeepAsync(Transcript(), [Sam], Noon));
        Assert.Single(memory.Transcripts);
        Assert.Null(await keeper.ReadAsync(Kim, "t1"));
    }

    // Kim's phone left before the end and was not asked, so nothing said into it is kept
    [Fact]
    public void Keepable_WhatWasSaidIntoAPhoneThatLeft_IsNotKept()
    {
        var room = Rules.Leave(TwoPhones.Delivered(Side.Near, "Hello", "Hola").Delivered(Side.Far, "Gracias", "Thanks"), Kim);

        Assert.Equal("Hello", Assert.Single(Keeper.Keepable(room)).Original);
    }

    [Fact]
    public async Task Keep_ADeletionFromBeforeTheConversation_DoesNotStopIt()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        await keeper.ForgetAsync(Sam);
        clock.Now = Noon.AddMinutes(1);

        Assert.True(await keeper.KeepAsync(Transcript(), [Sam], begun: clock.Now));
        Assert.NotNull(await keeper.ReadAsync(Sam, "t1"));
    }

    // One person deleting a transcript must not take it from the other
    [Fact]
    public async Task LetGo_ByOneHolder_LeavesItForTheOther_AndTheLastOneDeletesIt()
    {
        var memory = new Memory();
        var keeper = new Keeper(memory, new Clock(Noon));
        await keeper.KeepAsync(Transcript(), [Sam, Kim], Noon);

        await keeper.LetGoAsync(Sam, "t1");
        Assert.Null(await keeper.ReadAsync(Sam, "t1"));
        Assert.Equal(2, (await keeper.ReadAsync(Kim, "t1"))!.Lines.Count);

        await keeper.LetGoAsync(Kim, "t1");
        Assert.Empty(memory.Transcripts);
    }

    [Fact]
    public async Task Forget_TakesThePersonsWordsOutOfTheOthersCopy_AndKeepsTheDaysCount()
    {
        var memory = new Memory();
        var keeper = new Keeper(memory, new Clock(Noon));
        await keeper.KeepAsync(Transcript(), [Sam, Kim], Noon);
        await keeper.ChooseAsync(Sam, new Choice("en", "fi"), Noon);
        await keeper.TakeAsync(Sam, Costly.Presses, 5);

        await keeper.ForgetAsync(Sam);

        Assert.Equal("Gracias", Assert.Single((await keeper.ReadAsync(Kim, "t1"))!.Lines).Original);
        Assert.Null(await keeper.ChoiceAsync(Sam));
        Assert.Empty(await keeper.TitlesAsync(Sam));
        Assert.Equal(5, memory.Used[(Sam, DateOnly.FromDateTime(Noon.UtcDateTime), Costly.Presses)]);
    }

    [Fact]
    public async Task Choose_BegunBeforeADeletion_IsNotKept()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        clock.Now = Noon.AddSeconds(2);
        await keeper.ForgetAsync(Sam);

        await keeper.ChooseAsync(Sam, new Choice("en", "fi"), begun: Noon);
        Assert.Null(await keeper.ChoiceAsync(Sam));
    }

    [Fact]
    public async Task Read_KeepsATranscriptForAnotherLifetime_AndAnExpiredOneIsGone()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        await keeper.KeepAsync(Transcript(), [Sam], Noon);

        clock.Now = Noon + Keeper.Lifetime - TimeSpan.FromDays(1);
        Assert.NotNull(await keeper.ReadAsync(Sam, "t1"));

        clock.Now += TimeSpan.FromDays(30);
        Assert.NotNull(await keeper.ReadAsync(Sam, "t1"));

        clock.Now += Keeper.Lifetime;
        Assert.Null(await keeper.ReadAsync(Sam, "t1"));
        Assert.Empty(await keeper.TitlesAsync(Sam));
    }

    [Fact]
    public async Task Take_StopsAtTheDaysLimit_AndANewDayStartsAgain()
    {
        var clock = new Clock(Noon);
        var keeper = new Keeper(new Memory(), clock);
        var most = Allowance.Most(Costly.Rooms);

        for (var i = 0; i < most; i++)
        {
            Assert.True(await keeper.TakeAsync(Sam, Costly.Rooms));
        }

        Assert.False(await keeper.TakeAsync(Sam, Costly.Rooms));
        Assert.True(await keeper.TakeAsync(Kim, Costly.Rooms));

        clock.Now = Noon.AddDays(1);
        Assert.True(await keeper.TakeAsync(Sam, Costly.Rooms));
    }

    [Fact]
    public async Task Sweep_DeletesWhatIsOlderThanItsLifetime_AndLeavesTheRest()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        await keeper.KeepAsync(Transcript("old"), [Sam, Kim], Noon);
        await keeper.ChooseAsync(Sam, new Choice("en", "fi"), Noon);
        await keeper.TakeAsync(Sam, Costly.Presses);
        await keeper.ForgetAsync("eve");

        clock.Now = Noon + Keeper.Lifetime - TimeSpan.FromHours(1);
        await keeper.KeepAsync(Transcript("new"), [Sam], clock.Now);
        await keeper.ChooseAsync(Kim, new Choice("es", "en"), clock.Now);
        await keeper.TakeAsync(Kim, Costly.Presses);
        await keeper.ForgetAsync("mallory");
        Assert.Equal(0, await keeper.SweepAsync());
        Assert.NotNull(await keeper.ChoiceAsync(Sam));

        clock.Now = Noon + Keeper.Lifetime + TimeSpan.FromHours(1);
        Assert.Equal(1, await keeper.SweepAsync());

        Assert.Equal("new", Assert.Single(memory.Transcripts).Key);
        Assert.Equal(("new", Sam), Assert.Single(memory.Holders));
        Assert.Null(await keeper.ChoiceAsync(Sam));
        Assert.NotNull(await keeper.ChoiceAsync(Kim));
        Assert.Equal(Kim, Assert.Single(memory.Used).Key.UserId);
        Assert.Equal("mallory", Assert.Single(memory.Forgotten).Key);
    }

    // What was said before the second phone was let in was never shown to it, so its copy of the transcript does not have it either
    [Fact]
    public async Task Keep_WhatWasSaidBeforeTheSecondPhoneJoined_IsOnlyInTheFirstPhonesCopy()
    {
        var room = Rules.Answer(Rules.Ask(OnePhone.Delivered(Side.Near, "Before", "Antes"), Kim), Sam, Kim, isLetIn: true).Delivered(Side.Far, "Gracias", "Thanks");
        var memory = new Memory();
        var keeper = new Keeper(memory, new Clock(Noon));
        await keeper.KeepAsync(new Kept("t1", Noon, "en", "es", Keeper.Keepable(room)), [Sam, Kim], Noon);

        Assert.Equal(["Before", "Gracias"], (await keeper.ReadAsync(Sam, "t1"))!.Lines.Select(l => l.Original));
        Assert.Equal(["Gracias"], (await keeper.ReadAsync(Kim, "t1"))!.Lines.Select(l => l.Original));

        await keeper.LetGoAsync(Sam, "t1");
        Assert.Equal("Gracias", Assert.Single(memory.Transcripts["t1"].Kept.Lines).Original);
    }
}

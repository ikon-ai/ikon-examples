/// <summary>What is kept of a person, what a deletion takes, and which names have passed the check.</summary>
public class KeeperTest
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly Me Sam = new("Sam", "fi", IsLow: false, IsChecked: true);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void NeedsCheck_ANameKeptBeforeNamesWereChecked_IsCheckedLikeANewOne()
    {
        Assert.True(Keeper.NeedsCheck("Sam", seated: null, kept: Sam with { IsChecked = false }));
        Assert.True(Keeper.NeedsCheck("Sam", seated: null, kept: null));
        Assert.True(Keeper.NeedsCheck("Kim", seated: null, kept: Sam));
        Assert.False(Keeper.NeedsCheck("Sam", seated: null, kept: Sam));
        Assert.False(Keeper.NeedsCheck("Sam", seated: "Sam", kept: null));
    }

    // A name kept before names were checked was stored without the mark, and so is what an older build wrote
    [Fact]
    public void Me_StoredWithoutTheMark_IsNotChecked() =>
        Assert.False(System.Text.Json.JsonSerializer.Deserialize<Me>("""{"Name":"Sam","Language":"fi","IsLow":false}""")!.IsChecked);

    [Fact]
    public async Task Keep_BegunBeforeADeletionAtAnotherTable_IsNotKept()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        var elsewhere = new Keeper(memory, clock);
        var begun = keeper.Now;
        clock.Now = Noon.AddSeconds(2);
        await elsewhere.ForgetAsync("sam");

        Assert.False(await keeper.KeepAsync("sam", Sam, begun));
        Assert.Empty(memory.Kept);
    }

    [Fact]
    public async Task Keep_ADeletionThatRunsWhileTheNameIsWritten_LeavesNothing()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        memory.AfterKeep = () => new Keeper(memory, clock).ForgetAsync("sam");

        Assert.False(await keeper.KeepAsync("sam", Sam, keeper.Now));
        Assert.Empty(memory.Kept);
    }

    [Fact]
    public async Task Keep_AfterAnEarlierDeletion_IsKeptForNinetyDays()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        await keeper.ForgetAsync("sam");
        clock.Now = Noon.AddSeconds(1);

        Assert.True(await keeper.KeepAsync("sam", Sam, keeper.Now));
        Assert.Equal((Sam, Noon.AddSeconds(1).AddDays(90)), memory.Kept["sam"]);
        Assert.False(await keeper.WasForgottenSinceAsync("sam", keeper.Now));
        Assert.True(await keeper.WasForgottenSinceAsync("sam", Noon));
        Assert.False(await keeper.WasForgottenSinceAsync("kim", Noon));
    }

    [Fact]
    public async Task Arrive_KeepsTheNameForAnotherNinetyDays_AndReadingAloneDoesNot()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        await keeper.KeepAsync("sam", Sam, keeper.Now);
        clock.Now = Noon.AddDays(30);

        Assert.Equal(Sam, await keeper.KeptAsync("sam"));
        Assert.Equal(Noon.AddDays(90), memory.Kept["sam"].Until);

        Assert.Equal(Sam, await keeper.ArriveAsync("sam"));
        Assert.Equal(Noon.AddDays(120), memory.Kept["sam"].Until);
        Assert.Null(await keeper.ArriveAsync("kim"));
    }

    [Fact]
    public async Task Take_CountsForTheUtcDay_AndADeletionDoesNotGiveANewDay()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);

        for (var i = 0; i < Allowance.Most(Costly.Names); i++)
        {
            Assert.True(await keeper.TakeAsync("sam", Costly.Names));
        }

        Assert.False(await keeper.TakeAsync("sam", Costly.Names));
        Assert.True(await keeper.TakeAsync("kim", Costly.Names));
        Assert.True(await keeper.TakeAsync("sam", Costly.Tables));

        await keeper.ForgetAsync("sam");
        Assert.False(await keeper.TakeAsync("sam", Costly.Names));

        clock.Now = Noon.AddHours(12);
        Assert.True(await keeper.TakeAsync("sam", Costly.Names));
    }

    [Fact]
    public async Task ForgetUnused_AsksForNinetyDaysOfNames_ADayOfMarks_AndTheDaysBeforeToday()
    {
        var memory = new Memory();
        await new Keeper(memory, new Clock(Noon)).ForgetUnusedAsync();

        Assert.Equal((Noon.AddDays(-90), new DateOnly(2026, 12, 26), Noon.AddDays(-1)), memory.Unused);
    }
}

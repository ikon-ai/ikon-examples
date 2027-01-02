/// <summary>What is kept of a person, what a deletion takes, and what a day allows.</summary>
public class KeeperTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task A_name_that_was_being_checked_when_its_person_deleted_their_data_elsewhere_is_not_kept()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var room = new Keeper(memory, clock);
        var firstPage = new Keeper(memory, clock);
        var begun = room.Now;
        clock.Now = Noon.AddSeconds(2);
        await firstPage.ForgetAsync("ann");

        Assert.True(await room.WasForgottenSinceAsync("ann", begun));
        Assert.False(await room.KeepNameAsync("ann", "Ann", begun));
        Assert.Empty(memory.Names);
    }

    [Fact]
    public async Task A_deletion_that_runs_while_the_name_is_written_leaves_nothing()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var room = new Keeper(memory, clock);
        memory.AfterKeep = () => new Keeper(memory, clock).ForgetAsync("ann");

        Assert.False(await room.KeepNameAsync("ann", "Ann", room.Now));
        Assert.Empty(memory.Names);
    }

    [Fact]
    public async Task A_name_kept_after_an_earlier_deletion_stays_and_coming_back_keeps_it_longer()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);
        await keeper.ForgetAsync("ann");
        clock.Now = Noon.AddSeconds(1);

        Assert.True(await keeper.KeepNameAsync("ann", "Ann", keeper.Now));
        Assert.False(await keeper.WasForgottenSinceAsync("ann", keeper.Now));
        Assert.False(await keeper.WasForgottenSinceAsync("bob", Noon));

        clock.Now = Noon.AddDays(30);
        Assert.Equal("Ann", await keeper.ArriveAsync("ann"));
        Assert.Equal(Noon.AddDays(30), memory.Names["ann"].SeenAt);
        Assert.Equal("", await keeper.ArriveAsync("bob"));
    }

    [Fact]
    public async Task Deleting_does_not_give_a_new_day_and_the_next_utc_day_does()
    {
        var (memory, clock) = (new Memory(), new Clock(Noon));
        var keeper = new Keeper(memory, clock);

        for (var i = 0; i < Allowance.Most(Costly.Name); i++)
        {
            Assert.Null(await keeper.WhyNotAsync("ann", Costly.Name));
        }

        Assert.NotNull(await keeper.WhyNotAsync("ann", Costly.Name));
        Assert.Null(await keeper.WhyNotAsync("bob", Costly.Name));
        Assert.Null(await keeper.WhyNotAsync("ann", Costly.Answer));
        Assert.True(await keeper.IsSpentAsync("ann", Costly.Name));
        Assert.False(await keeper.IsSpentAsync("ann", Costly.Show));

        await keeper.ForgetAsync("ann");
        Assert.NotNull(await keeper.WhyNotAsync("ann", Costly.Name));

        clock.Now = Noon.AddHours(12);
        Assert.Null(await keeper.WhyNotAsync("ann", Costly.Name));
    }

    [Fact]
    public async Task The_clean_up_asks_for_ninety_days_of_names_a_day_of_marks_and_the_counts_of_days_that_are_over()
    {
        var memory = new Memory();
        await new Keeper(memory, new Clock(Noon)).ForgetUnusedAsync();

        Assert.Equal((Noon.AddDays(-90), new DateOnly(2030, 1, 1), Noon.AddDays(-1)), memory.Unused);
    }
}

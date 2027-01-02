public class KeeperTests
{
    private const string Sam = "sam", Kim = "kim";

    private static readonly Plan Home = new() { Bends = [new(1800, 2000), new(2500, 4100.5)], WhatIfs = [WhatIf.Budget] };

    private readonly Clock _clock = new();
    private readonly Memory _memory = new();
    private readonly Keeper _keeper;

    public KeeperTests() => _keeper = new Keeper(_memory, _clock);

    [Fact]
    public async Task A_day_has_so_many_requests_and_the_next_day_begins_anew()
    {
        for (var i = Allowance.RequestsPerDay - 1; i >= 0; i--)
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
    public async Task Deleting_your_data_does_not_give_a_new_day()
    {
        for (var i = 0; i < Allowance.RequestsPerDay; i++)
        {
            await _keeper.AskAsync(Sam);
        }

        await _keeper.ForgetAsync(Sam);

        Assert.True(await _keeper.IsEnoughAsync(Sam));
        Assert.Null(await _keeper.AskAsync(Sam));
    }

    [Fact]
    public async Task Deleting_takes_only_your_own()
    {
        await _keeper.KeepAsync(Sam, Home, _clock.Now);
        await _keeper.KeepAsync(Kim, Home, _clock.Now);

        await _keeper.ForgetAsync(Sam);

        Assert.Null(await _keeper.ArriveAsync(Sam));
        Assert.Same(Home, await _keeper.ArriveAsync(Kim));
    }

    [Fact]
    public async Task What_was_begun_before_a_deletion_is_not_kept_after_it()
    {
        var begun = _clock.Now;
        _clock.Now = begun.AddSeconds(30);
        await _keeper.ForgetAsync(Sam);
        _clock.Now = begun.AddSeconds(90);

        // The engineer is done only now
        Assert.False(await _keeper.KeepAsync(Sam, Home, begun));
        Assert.Null(await _keeper.ArriveAsync(Sam));

        // What the person does after deleting is kept again
        Assert.True(await _keeper.KeepAsync(Sam, Home, _clock.Now));
        Assert.Same(Home, await _keeper.ArriveAsync(Sam));
    }

    [Fact]
    public async Task A_deletion_that_runs_while_something_is_saved_still_takes_it()
    {
        var begun = _clock.Now;
        _memory.AfterKeeping = () => _keeper.ForgetAsync(Sam);

        Assert.False(await _keeper.KeepAsync(Sam, Home, begun));
        Assert.Null(await _keeper.ArriveAsync(Sam));
    }

    [Fact]
    public async Task What_nobody_came_for_in_ninety_days_is_deleted_and_coming_keeps_it()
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
    public void Only_the_line_that_everybody_starts_with_needs_no_keeping()
    {
        Assert.True(Plan.First.IsFirst);
        Assert.False(Plan.First.Toggle(WhatIf.Sea).IsFirst);
        Assert.False((Plan.First with { Bends = [.. Plan.First.Bends.Skip(1)] }).IsFirst);
        Assert.False(Home.IsFirst);
    }

    [Fact]
    public void A_line_is_read_back_as_it_was_written()
    {
        // The app keeps a line as JSON
        var read = JsonSerializer.Deserialize<Plan>(JsonSerializer.Serialize(Home))!;

        Assert.Equal(Home.Bends, read.Bends);
        Assert.Equal(Home.WhatIfs, read.WhatIfs);
    }

    [Fact]
    public void ARequestIsCutToWhatThePageAllowsWhateverThePageSends()
    {
        Assert.Equal(Allowance.LongestRequest, Allowance.Cut(new string('a', 100_000)).Length);
        Assert.Equal("a b", Allowance.Cut("  a b \n"));
        Assert.Equal("", Allowance.Cut("   "));
    }
}

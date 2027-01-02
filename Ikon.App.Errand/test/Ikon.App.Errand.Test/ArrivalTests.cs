public class ArrivalTests
{
    [Theory]
    [InlineData(Reach.Looking, false, null, false, Showing.Sample, false)]
    [InlineData(Reach.Known, false, null, false, Showing.Sample, false)]
    [InlineData(Reach.Away, false, null, false, Showing.Sample, true)]
    [InlineData(Reach.Known, true, null, false, Showing.Errand, false)]
    [InlineData(Reach.Away, true, null, false, Showing.Errand, false)]
    [InlineData(Reach.Known, false, Reach.Looking, false, Showing.Sample, false)]
    [InlineData(Reach.Known, false, Reach.Away, false, Showing.Sample, true)]
    [InlineData(Reach.Known, true, Reach.Away, false, Showing.Errand, true)]
    [InlineData(Reach.Away, false, Reach.Known, true, Showing.Replay, false)]
    public void Something_is_always_shown_and_what_is_missing_is_said(Reach room, bool hasErrand, Reach? replay, bool hasReplay, Showing shows, bool isAway) =>
        Assert.Equal((shows, isAway), Arrival.For(room, hasErrand, replay, hasReplay));

    [Fact]
    public async Task Storage_that_never_answers_is_given_up() =>
        Assert.Equal(Reach.Away, (await Arrival.FetchAsync(() => new TaskCompletionSource<string?>().Task, new HastyClock())).Reach);

    [Fact]
    public async Task Storage_that_fails_isnt_taken_for_empty()
    {
        var (reach, _, problem) = await Arrival.FetchAsync<string>(() => throw new IOException(), new StillClock());
        Assert.Equal(Reach.Away, reach);
        Assert.IsType<IOException>(problem);
    }

    [Fact]
    public async Task Finding_nothing_is_an_answer() =>
        Assert.Equal((Reach.Known, null, null), await Arrival.FetchAsync(() => Task.FromResult<string?>(null), new StillClock()));

    /// <summary>A clock on which every wait is over at once.</summary>
    private sealed class HastyClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => System.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}

public class RaceTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 5, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Somebody_alone_starts_after_the_countdown() =>
        Assert.Equal(Now + RaceRules.Countdown, Ready(People(1), 1, Now).Find(1)!.StartsAt);

    [Fact]
    public void The_others_get_time_to_join_and_everybody_starts_at_the_same_moment()
    {
        var race = Ready(People(3), 1, Now);
        Assert.Equal(Now + RaceRules.WaitForOthers, race.Find(1)!.StartsAt);

        race = Ready(race, 2, Now.AddSeconds(4));

        Assert.Equal(Now + RaceRules.WaitForOthers, race.Find(1)!.StartsAt);
        Assert.Equal(race.Find(1)!.StartsAt, race.Find(2)!.StartsAt);
    }

    [Fact]
    public void Nobody_waits_once_everybody_is_ready()
    {
        var race = Ready(Ready(People(2), 1, Now), 2, Now.AddSeconds(2));

        Assert.All(race.Riders, r => Assert.Equal(Now.AddSeconds(2) + RaceRules.Countdown, r.StartsAt));
    }

    [Fact]
    public void Somebody_ready_at_the_last_moment_still_gets_a_countdown()
    {
        var race = Ready(Ready(People(3), 1, Now), 2, Now.AddSeconds(9));

        Assert.Equal(Now.AddSeconds(9) + RaceRules.Countdown, race.Find(2)!.StartsAt);
        Assert.Equal(race.Find(2)!.StartsAt, race.Find(1)!.StartsAt);
    }

    [Fact]
    public void A_new_start_leaves_those_who_are_riding_alone()
    {
        var race = Ready(People(2), 1, Now);
        var started = Now.AddSeconds(-20);
        race = race.With(race.Find(1)! with { Stage = Stage.Riding, StartsAt = started });

        race = Ready(race, 2, Now);

        Assert.Equal(started, race.Find(1)!.StartsAt);
        Assert.Equal(Now + RaceRules.Countdown, race.Find(2)!.StartsAt);
        Assert.NotNull(RaceRules.WhyNotReady(race, 1));
    }

    [Theory]
    [InlineData(10, 600, true)]
    [InlineData(10, 640, true)]
    [InlineData(10, 700, false)]
    [InlineData(-2, 1, false)]
    public void Nobody_rides_faster_than_time_passes(double secondsRidden, int steps, bool isPossible)
    {
        var rider = People(1).Find(1)! with { StartsAt = Now };

        Assert.Equal(isPossible, RaceRules.IsPossible(rider, steps, Now.AddSeconds(secondsRidden)));
    }

    [Fact]
    public void A_slowed_down_ride_counts_by_the_clock_and_a_slow_connection_costs_nothing()
    {
        Assert.Equal(60.12, RaceRules.OfficialTime(60.123, Now, Now.AddSeconds(61.5)));
        Assert.Equal(88, RaceRules.OfficialTime(60, Now, Now.AddSeconds(90)));
    }

    private static Race Ready(Race race, int client, DateTimeOffset now) => RaceRules.Ready(race, client, now);

    private static Race People(int count) => Enumerable.Range(1, count).Aggregate(Race.Empty, (race, i) => RaceRules.Join(race, i, $"user-{i}", ""));
}

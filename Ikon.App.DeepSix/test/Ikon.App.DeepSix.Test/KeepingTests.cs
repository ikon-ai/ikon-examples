/// <summary>What is kept: the log of a dive, the limits of a day, and nothing from before somebody deleted their data.</summary>
public class KeepingTests
{
    private static (Dive Dive, Logbook Logbook) Logged(Mission mission, Skill skill, int seed, Station? nobodyAt = null)
    {
        var dive = new Dive(mission, seed);
        var random = new Random(seed);
        var hands = Enum.GetValues<Station>().Where(s => s != nobodyAt).Select(s => new Hand(s, skill, random)).ToArray();
        var logbook = new Logbook();

        while (dive.Ending == Ending.None)
        {
            foreach (var hand in hands)
            {
                hand.Act(dive);
            }

            logbook.Watch(dive, dive.Step());
        }

        return (dive, logbook);
    }

    [Fact]
    public void TheLogOfAGoodDiveHasItsBestMomentAndEndsWithTheSurface()
    {
        var (dive, logbook) = Logged(ReadyMissions.All[0], Skill.Steady, 1);
        var log = logbook.Log(dive, [true, false, false, false]);
        Assert.Equal(Ending.Surfaced, log.Ending);
        Assert.NotNull(log.Best);
        Assert.NotSame(log.Moments[^1], log.Best);
        Assert.True(log.Moments[^1].Score > 0);
        Assert.Contains(log.Moments, m => m.Score > 0 && m.Text.Contains("wreck", StringComparison.Ordinal));
        Assert.Equal(dive.Time, log.Profile.Count * 5, 5.0);
        Assert.InRange(log.Deepest, 100, 150);
        Assert.Equal([true, false, false, false], log.Stations);
    }

    [Fact]
    public void TheLogOfALostDiveHasItsWorstMomentAndSaysHowItEnded()
    {
        // Without sonar nobody knows of the patrol boat, and it gets every such crew (MissionTests)
        var (dive, logbook) = Logged(ReadyMissions.Of("lamp"), Skill.Steady, 3, nobodyAt: Station.Sonar);
        var log = logbook.Log(dive, [false, false, false, false]);
        Assert.Equal(Ending.Crushed, log.Ending);
        Assert.True(log.Moments[^1].IsEnd);
        Assert.NotNull(log.Worst);
        Assert.NotSame(log.Moments[^1], log.Worst);
        Assert.Contains(log.Moments, m => m.Score < 0 && m.Text.Contains("heard", StringComparison.Ordinal));
        Assert.True(log.Moments.Count <= Logbook.MostMoments + 3);
    }

    [Fact]
    public void ALogSurvivesBeingStoredAndRead()
    {
        var options = Stored.Json;
        var (dive, logbook) = Logged(ReadyMissions.Of("storm"), Skill.Steady, 2);
        var log = logbook.Log(dive, [true, true, false, false]);
        var read = JsonSerializer.Deserialize<DiveLog>(JsonSerializer.Serialize(log, options), options)!;
        Assert.Equal(log.Moments, read.Moments);
        Assert.Equal(log.Ending, read.Ending);
        Assert.Equal(log.Best, read.Best);

        var mission = JsonSerializer.Deserialize<Mission>(JsonSerializer.Serialize(dive.Mission, options), options)!;
        Assert.Equal(dive.Mission.Legs, mission.Legs);
        Assert.Equal(dive.Mission.Storm, mission.Storm);
    }

    [Theory]
    [InlineData(Kind.Rocks, "rocks", "a rocks")]
    [InlineData(Kind.Whale, "a whale", "a a whale")]
    public void AWrongNameIsWrittenAsASentenceHasIt(Kind kind, string said, string never)
    {
        var logbook = new Logbook();
        logbook.Watch(Stands.Dive(), [new Happening(What.NamedWrong, (int)kind)]);
        var line = Assert.Single(logbook.Moments).Text;
        Assert.Contains($" {said},", line, StringComparison.Ordinal);
        Assert.DoesNotContain(never, line, StringComparison.Ordinal);
    }

    [Fact]
    public void EachOfTwoLeaksInOneCompartmentIsTimedFromWhenItSprang()
    {
        var dive = Stands.Dive(Stands.Calm() with { Hazards = [new Hazard(HazardKind.Leak, 0, Space.Bow, 0.3), new Hazard(HazardKind.Leak, 20, Space.Bow, 0.5)] });
        var logbook = new Logbook();
        var sprungAt = new Dictionary<double, double>();
        var took = new List<double>();

        void Run(double seconds)
        {
            for (var i = 0; i < (int)Math.Round(seconds / Dive.Dt); i++)
            {
                var happened = dive.Step();

                foreach (var h in happened.Where(h => h.What == What.LeakSprung))
                {
                    sprungAt[h.Value] = dive.Time;
                }

                took.AddRange(happened.Where(h => h.What == What.LeakPatched).Select(h => dive.Time - sprungAt[h.Value]));
                logbook.Watch(dive, happened);
            }
        }

        dive.Set(Control.GoTo, (int)Space.Bow);
        Run(25);
        dive.Set(Control.Patch, 1);
        Run(60);

        // The bigger leak is patched first, though it sprang later. The log's line is what people read, so it is compared as it is written
        Assert.Equal(2, took.Count);
        Assert.True(took[1] > took[0] + 20, $"{took[0]} s and {took[1]} s");
        Assert.Equal(took.Select(t => $"Leak in the bow patched in {Math.Round(t).ToString(CultureInfo.InvariantCulture)} s"), logbook.Moments.Where(m => m.Text.Contains("patched", StringComparison.Ordinal)).Select(m => m.Text));
    }

    [Theory]
    [InlineData(Costly.Talk)]
    [InlineData(Costly.Mission)]
    public void ACountThatCouldNotBeSavedIsNotCalledADayThatIsUsedUp(Costly what) => Assert.NotEqual(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1), DailyLimit.WhyNotCounted(what));

    [Fact]
    public void APressIsCutOffAtItsLongestHoweverLongTheButtonIsHeld()
    {
        var press = new Press(rate: 1000, channels: 2, TimeSpan.FromSeconds(2));
        press.Add(new float[200]);
        Assert.False(press.IsWorthHearing);

        foreach (var _ in Enumerable.Range(0, 100))
        {
            press.Add(new float[300]);
        }

        Assert.True(press.IsWorthHearing);
        Assert.Equal(TimeSpan.FromSeconds(2), press.Length);
        Assert.Equal(4000, press.Sound().Length);
    }

    [Fact]
    public void ADeletionIsMarkedUnderAHashOfTheUserIdAndNeverTheId()
    {
        const string userId = "user-qwzkmnpxyt";
        Assert.Equal(Stored.Mark(userId), Stored.Mark(userId));
        Assert.NotEqual(Stored.Mark(userId), Stored.Mark("user-qwzkmnpxyu"));
        Assert.DoesNotContain("qwzk", Stored.Mark(userId), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("abcdefghjk", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void WhatIsTooLongToBeAnIdIsNotLookedUp(string? id, bool mayBe)
    {
        Assert.Equal(mayBe, Stored.MayBeId(id));
        Assert.False(Stored.MayBeId(new string('a', 41)));
    }

    [Fact]
    public async Task WhatTheDatabaseRefusesAsDeletedIsNotKept()
    {
        // The statement that saves checks the mark of a deletion in the database, and writes nothing when another instance has put one there
        var keeping = new Keeping();
        Assert.Null(await keeping.KeepAsync<string>("sam", DateTimeOffset.UnixEpoch, async () => null));
    }

    [Theory]
    [InlineData(24, 0, true)]
    [InlineData(20, 4, true)]
    [InlineData(20, 3, false)]
    [InlineData(1, 0, false)]
    public void ABigScreenTakesAPlaceInTheRoomLikeAnyOtherPage(int people, int bigScreens, bool isFull) => Assert.Equal(isFull, Room.IsFull(people, bigScreens));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 2)]
    [InlineData(4, 1)]
    [InlineData(9, 1)]
    public void HowManyStationsOnePersonMayHoldGoesByHowManyAreOnBoard(int people, int most) => Assert.Equal(most, Room.MostStations(people));

    [Fact]
    public void TheAppsLogGetsAnIdOnlyAsTheBeginningOfItsHash()
    {
        // The id of a log or a mission opens its page, and no letter of this one is a hex digit
        const string id = "qwzkmnpxyt";
        var written = Stored.Short(id);
        Assert.Equal(written, Stored.Short(id));
        Assert.NotEqual(written, Stored.Short("qwzkmnpxyu"));
        Assert.InRange(written.Length, 4, 12);
        Assert.DoesNotContain(written, c => id.Contains(c, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59.9, "0:59")]
    [InlineData(332, "5:32")]
    public void SecondsAreWrittenAsAClock(double seconds, string clock) => Assert.Equal(clock, Logbook.Clock(seconds));

    [Theory]
    [InlineData(Costly.Talk)]
    [InlineData(Costly.Thought)]
    [InlineData(Costly.Line)]
    [InlineData(Costly.Mission)]
    public void ADayHasALimitForEverythingThatCostsMoney(Costly what)
    {
        Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
        Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
    }

    [Fact]
    public async Task NothingIsWrittenThatBeganBeforeSomebodyDeletedTheirData()
    {
        var keeping = new Keeping();
        var began = new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
        var deleted = 0;
        await keeping.ForgetAsync("sam", began.AddMinutes(5), async () => deleted++);
        Assert.Equal(1, deleted);
        Assert.Null(await keeping.KeepAsync("sam", began, async () => "the log of a dive that began before"));
        Assert.Equal("kept", await keeping.KeepAsync("sam", began.AddMinutes(6), async () => "kept"));
        Assert.Equal("kept", await keeping.KeepAsync("kim", began, async () => "kept"));
    }

    [Theory]
    [InlineData("violence", 0.7, true)]
    [InlineData("violence", 0.9, false)]
    [InlineData("sexual", 0.4, false)]
    [InlineData("harassment", 0.2, true)]
    public void ALineIsOnlySaidWhenTheSafetyModelFindsItHarmless(string category, double score, bool mayShow) => Assert.Equal(mayShow, Friendly.MayShow([(category, score), ("hate", 0.01)]));

    [Fact]
    public void ALineThatNobodyScoredIsNotSaid()
    {
        Assert.False(Friendly.MayShow([]));
        Assert.False(Friendly.MayShow([("violence", double.NaN)]));
        Assert.True(Friendly.MayShow([("violence", 0.01)]));
    }

    [Fact]
    public void SomebodyMayOnlyDoSoMuchInAStretchOfTime()
    {
        var allowance = new Allowance(most: 2, TimeSpan.FromSeconds(10));
        var now = new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
        Assert.True(allowance.Take("sam", now));
        Assert.True(allowance.Take("sam", now.AddSeconds(1)));
        Assert.False(allowance.Take("sam", now.AddSeconds(2)));
        Assert.True(allowance.Take("kim", now.AddSeconds(2)));
        Assert.True(allowance.Take("sam", now.AddSeconds(10)));
    }
}

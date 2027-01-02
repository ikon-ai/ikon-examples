public class KitTests
{
    [Fact]
    public void ADayEndsForOnePersonAtTheirLimitAndForEverybodyAtTheCeiling()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            var most = DailyLimit.Most(what);
            var ceiling = DailyLimit.MostForAll(what);

            Assert.Null(DailyLimit.Take(what, most - 1, most - 1).WhyNot);
            Assert.NotNull(DailyLimit.Take(what, most, most).WhyNot);
            Assert.Null(DailyLimit.Take(what, 0, ceiling - 1).WhyNot);

            // Somebody who has used nothing is still refused once everybody together is at the ceiling
            Assert.NotNull(DailyLimit.Take(what, 0, ceiling).WhyNot);
            Assert.True(ceiling > most);
            Assert.NotEqual(DailyLimit.WhyNot(what, isMineOver: true), DailyLimit.WhyNotCounted(what));
            Assert.NotEqual(DailyLimit.WhyNot(what, isMineOver: true), DailyLimit.WhyNot(what, isMineOver: false));
        }
    }

    [Fact]
    public void OnePersonCannotUseUpEverybodysDay()
    {
        // A script that saves a name over and over. Every try asks for a safety check. Once the person's own day is over, a try is refused and counted nowhere,
        // so everybody else's checks go on. Before, each refused try still raised everybody's count, and 60,000 of them closed the app for the day
        var (mine, everyone) = (0, 0);

        for (var i = 0; i < 100_000; i++)
        {
            (mine, everyone, _) = DailyLimit.Take(Costly.Check, mine, everyone);
        }

        Assert.Equal(DailyLimit.Most(Costly.Check), mine);
        Assert.Equal(DailyLimit.Most(Costly.Check), everyone);
        Assert.Null(DailyLimit.Take(Costly.Check, 0, everyone).WhyNot);

        // A request that everybody's ceiling refuses is not counted towards everybody either
        var atCeiling = DailyLimit.Take(Costly.Ask, 3, DailyLimit.MostForAll(Costly.Ask));
        Assert.Equal(DailyLimit.MostForAll(Costly.Ask), atCeiling.Everyone);
        Assert.NotNull(atCeiling.WhyNot);
    }

    [Theory]
    [InlineData("Sam", null)]
    [InlineData("Åsa Öberg", null)]
    [InlineData("Line 2 lead", null)]
    [InlineData("Operations Sam", null)]
    [InlineData("S", "short")]
    [InlineData("sam@example.com", "address")]
    [InlineData("see www.example.com", "address")]
    [InlineData("https://x.y", "address")]
    [InlineData("casino-win.com", "address")]
    [InlineData("Sam at gmail", "address")]
    [InlineData("call 0401234567", "number")]
    [InlineData("<Sam", "markup")]
    [InlineData("Sam>", "markup")]
    [InlineData("Sam/Kim", "markup")]
    [InlineData("12", "no letter")]
    [InlineData("Operator 1", "the app's own word")]
    [InlineData("operator", "the app's own word")]
    [InlineData("An operator", "the app's own word")]
    [InlineData("Shift lead", "the app's own word")]
    [InlineData("Somebody", "the app's own word")]
    public void ANameIsAPlainName(string name, string? wrong) => Assert.Equal(wrong == null, Names.WhyNot(Names.Tidy(name)) == null);

    [Fact]
    public void ANameIsKeptAsOneShortLine()
    {
        Assert.Equal("Sam Lee", Names.Tidy("  Sam\n\t Lee\u0007 "));
        Assert.Equal(Names.Longest, Names.Tidy(new string('a', 80)).Length);
        Assert.Equal("", Names.Tidy(null));
    }

    [Fact]
    public void EverybodyHasANumberUntilTheirNameHasPassed()
    {
        var crew = new Crew();
        crew.Arrive("a", null);
        crew.Arrive("b", "Kim");
        crew.Arrive("a", null);

        Assert.Equal("Operator 1", crew.NameOf("a"));
        Assert.Equal("Kim", crew.NameOf("b"));
        Assert.Equal("Somebody", crew.NameOf("never-here"));
        Assert.Equal("Somebody", crew.NameOf(""));
        Assert.Equal(2, crew.Find("a")!.Pages);

        crew.Rename("a", "Sam");
        Assert.Equal("Sam", crew.NameOf("a"));

        // Somebody who has left is still named beside what they did
        crew.Leave("b");
        Assert.Equal("Kim", crew.NameOf("b"));
        Assert.Equal(["a"], crew.Here.Select(m => m.UserId));
    }

    [Fact]
    public void SomebodyWhoIsForgottenIsANewOperatorAndTheirNameIsGone()
    {
        var crew = new Crew();
        crew.Arrive("a", "Sam");
        crew.Arrive("b", null);
        crew.Forget("a");

        Assert.Equal("Operator 3", crew.NameOf("a"));
        Assert.Equal(1, crew.Find("a")!.Pages);

        crew.Leave("b");
        crew.Forget("b");
        Assert.Null(crew.Find("b"));
        Assert.Equal("Somebody", crew.NameOf("b"));
    }

    [Fact]
    public void SomebodyWhoPressedSomethingBeforeIsNamedWithoutBeingHere()
    {
        // After a restart the log is played again. Whoever pressed something in it has their name or a number, and is not "Somebody"
        var crew = new Crew();
        crew.Remember("a", "Sam");
        crew.Remember("b", null);
        crew.Remember("", null);

        Assert.Equal("Sam", crew.NameOf("a"));
        Assert.Equal("Operator 2", crew.NameOf("b"));
        Assert.Empty(crew.Here);

        // When they come back they are the same person, and nobody who is here is renumbered by it
        crew.Arrive("b", "Kim");
        crew.Remember("b", null);
        Assert.Equal("Kim", crew.NameOf("b"));
        Assert.Equal(2, crew.Find("b")!.Number);
    }

    [Fact]
    public void AFullWallMakesRoomByLettingGoOfSomebodyWhoLeft()
    {
        var crew = new Crew();

        for (var i = 0; i < Crew.MostListed; i++)
        {
            crew.Arrive($"u{i}", null);
        }

        crew.Arrive("late", null);
        Assert.Null(crew.Find("late"));

        crew.Leave("u7");
        crew.Arrive("later", null);
        Assert.NotNull(crew.Find("later"));
        Assert.Null(crew.Find("u7"));
        Assert.Equal(Crew.MostListed, crew.Here.Count);
    }

    [Fact]
    public void APressIsCutAtItsLongestAndAShortOneIsNotWorthHearing()
    {
        var press = new Press(rate: 1000, channels: 1, TimeSpan.FromSeconds(2));
        press.Add(new float[200]);
        Assert.False(press.IsWorthHearing);

        press.Add(new float[1500]);
        Assert.True(press.IsWorthHearing);

        press.Add(new float[1500]);
        Assert.Equal(2000, press.Sound().Length);
        Assert.Equal(TimeSpan.FromSeconds(2), press.Length);
    }

    [Fact]
    public void AnAllowanceRefusesTheOneTooManyAndGivesAgainLater()
    {
        var allowance = new Allowance(most: 2, TimeSpan.FromSeconds(10));
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.True(allowance.Take("a", start));
        Assert.True(allowance.Take("a", start.AddSeconds(1)));
        Assert.False(allowance.Take("a", start.AddSeconds(2)));
        Assert.True(allowance.Take("b", start.AddSeconds(2)));
        Assert.True(allowance.Take("a", start.AddSeconds(10)));
    }

    [Fact]
    public async Task NothingThatBeganBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var deleted = 0;

        Assert.Equal("kept", await keeping.KeepAsync("a", start, () => Task.FromResult<string?>("kept")));

        await keeping.ForgetAsync("a", start.AddSeconds(5), () =>
        {
            deleted++;
            return Task.CompletedTask;
        });

        Assert.Equal(1, deleted);
        Assert.Null(await keeping.KeepAsync("a", start.AddSeconds(4), () => Task.FromResult<string?>("kept")));
        Assert.Equal("kept", await keeping.KeepAsync("a", start.AddSeconds(6), () => Task.FromResult<string?>("kept")));
        Assert.Equal("kept", await keeping.KeepAsync("b", start, () => Task.FromResult<string?>("kept")));
    }

    [Fact]
    public async Task ADeletionThatFailedIsNotRememberedAsDone()
    {
        var keeping = new Keeping();
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("a", start.AddSeconds(5), () => throw new InvalidOperationException()));

        Assert.Equal("kept", await keeping.KeepAsync("a", start, () => Task.FromResult<string?>("kept")));
    }

    [Fact]
    public void ACheckWithoutScoresPassesNothing()
    {
        Assert.False(Friendly.MayShow([]));
        Assert.True(Friendly.MayShow([("hate", 0.01), ("violence", 0.2)]));
        Assert.False(Friendly.MayShow([("hate", 0.01), ("violence", 0.5)]));
        Assert.False(Friendly.MayShow([("hate", double.NaN)]));
    }

    [Fact]
    public void WhatIsStoredAboutAnIdDoesNotGiveTheIdAway()
    {
        Assert.True(Stored.MayBeId("abcdefgh23"));
        Assert.False(Stored.MayBeId("short"));
        Assert.False(Stored.MayBeId("has space in it"));
        Assert.False(Stored.MayBeId(null));

        // The log's name for a plant shares no beginning with the id, which opens the plant's page: it is of the id's hash
        var tag = Stored.Short("abcdefgh23");
        Assert.Equal(8, tag.Length);
        Assert.NotEqual("abcd", tag[..4]);
        Assert.Equal(tag, Stored.Short("abcdefgh23"));
        Assert.NotEqual(tag, Stored.Short("abcdefgh24"));
        Assert.NotEqual(Stored.Mark("u1"), Stored.Mark("u2"));
        Assert.DoesNotContain("u1", Stored.Mark("u1"), StringComparison.Ordinal);
    }

    [Fact]
    public void APlantIsTheSamePlantInEveryProcessAndAfterEveryRelease()
    {
        // A plant is kept as its id and what was pressed in it, and is played again from those. These values are what every kept plant depends on:
        // when one of them changes (the seed's hash, the dice, the schedule, the simulation), a plant that is opened again has other faults, and what was pressed in it
        // belongs to findings that are no longer there. A change that moves them needs a way to carry kept plants over
        var seed = Stored.Seed("abcdefgh23");
        Assert.Equal(3918215480900086393UL, seed);

        var faults = Schedule.Of(seed, 2);
        Assert.Equal(PinnedSchedule, string.Join(" ", faults.Select(f => $"{f.Trouble}:{f.Line}@{f.Onset}:{f.Dead}")));

        var floor = new Floor(seed, [.. faults]).To(30);
        Assert.Equal(PinnedReadings, string.Join(" ", new[] { Gauge.Speed, Gauge.Vibration, Gauge.Pressure, Gauge.DryerB }.Select(g => floor.Reading(1, g).ToString("R", CultureInfo.InvariantCulture))));
    }

    private const string PinnedSchedule = "FilterClog:1@1392:CoolantFlow SlowLeak:2@2132:Rejects DeadSensor:0@2892:CoolantFlow SensorDrift:1@3616:CoolantFlow BearingWear:2@4328:BearingRear";
    private const string PinnedReadings = "59.657734 2.8703218 160.55528 180.06714";
}

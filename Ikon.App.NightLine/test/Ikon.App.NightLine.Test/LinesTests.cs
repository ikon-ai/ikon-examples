public class LinesTests
{
    private static readonly int[] Told = [3, 17, 4];

    [Fact]
    public void Every_ready_line_passes_the_rules_for_written_lines()
    {
        var all = Lines.All().ToList();
        Assert.True(all.Count >= 40);

        foreach (var line in all)
        {
            Assert.True(Lines.MayBeSaid(line, []), line);
        }
    }

    [Fact]
    public void There_is_a_ready_line_for_everything_the_station_can_ask_for()
    {
        var all = Lines.All().ToHashSet();

        for (var number = 0; number < 40; number++)
        {
            foreach (var kind in Enum.GetValues<LinkKind>())
            {
                Assert.Contains(Lines.Ready(kind, number), all);
            }

            foreach (var why in Enum.GetValues<CallEnd>())
            {
                Assert.Contains(Lines.Farewell(why, number), all);
            }

            for (var line = 1; line <= Station.Feel.Lines; line++)
            {
                Assert.Contains(Lines.Greeting(line, number), all);
            }

            Assert.Contains(Lines.Filler(true, number), all);
            Assert.Contains(Lines.Filler(false, number), all);
            Assert.Contains(Lines.Repeat(number), all);
        }
    }

    [Fact]
    public void The_same_ready_link_does_not_come_twice_running()
    {
        // The order of the links repeats every six, and each kind's ready lines have to move on each time it comes round
        var station = new Station(1);
        station.Resume();
        var said = new Dictionary<LinkKind, string>();

        for (var i = 0; i < 4 * 1800; i++)
        {
            foreach (var due in station.Advance(0.25).OfType<LinkDue>())
            {
                var line = Lines.Ready(due.Kind, station.LinkNumber);
                Assert.NotEqual(said.GetValueOrDefault(due.Kind), line);
                said[due.Kind] = line;
                station.Speak(station.Due, 2);
            }
        }

        Assert.Equal(Enum.GetValues<LinkKind>().Length, said.Count);
    }

    [Theory]
    [InlineData("It is 3:17 here, and 4 degrees on the harbour.", true)]
    [InlineData("It is 3:18 here, and 4 degrees on the harbour.", false)]
    [InlineData("Call me on 5550123 any time you like, friend.", false)]
    [InlineData("Write to mara@nightline or just call in tonight.", false)]
    [InlineData("Find us at nightline.com for more of the same.", false)]
    [InlineData("Go to https://example for the rest of the show.", false)]
    [InlineData("My instructions say I should keep this short.", false)]
    [InlineData("As a language model I can't feel the rain, sadly.", false)]
    [InlineData("Too short.", false)]
    [InlineData("The rain has stopped over the old town, and the gutters are still talking about it.", true)]
    public void A_written_line_keeps_to_what_the_host_was_told(string line, bool mayBeSaid) => Assert.Equal(mayBeSaid, Lines.MayBeSaid(line, Told));

    [Fact]
    public void A_written_line_has_a_longest_length_and_one_line()
    {
        Assert.True(Lines.MayBeSaid(new string('a', Lines.Longest), Told));
        Assert.False(Lines.MayBeSaid(new string('a', Lines.Longest + 1), Told));
        Assert.False(Lines.MayBeSaid("The first line of two.\nAnd the second one.", Told));
    }

    [Fact]
    public void The_weather_she_is_told_is_the_only_weather_she_may_give()
    {
        for (var number = 0; number < 50; number++)
        {
            var weather = Night.WeatherOf(5, number);
            var (facts, told) = Night.Brief(LinkKind.Weather, 5, number, new DateTimeOffset(2026, 12, 26, 22, 41, 0, TimeSpan.Zero), "Slow Tram", "Blue Kettle");
            Assert.Contains(weather.Degrees.ToString(CultureInfo.InvariantCulture), facts, StringComparison.Ordinal);
            Assert.True(Lines.MayBeSaid($"It is {Math.Abs(weather.Degrees)} degrees out there at 3:41, and the kettle is on.", told));
            Assert.False(Lines.MayBeSaid($"It is {weather.Degrees + 100} degrees out there tonight, believe it or not.", told));
        }
    }

    [Fact]
    public void A_caller_is_told_the_weather_that_was_last_read_out()
    {
        var now = new DateTimeOffset(2026, 12, 26, 22, 41, 0, TimeSpan.Zero);

        // Links 1, 7, 13 are the weather. Until the next one has been read, callers hear about the one before
        Assert.Equal(1, Station.LastLink(LinkKind.Weather, 0));
        Assert.Equal(1, Station.LastLink(LinkKind.Weather, 1));
        Assert.Equal(1, Station.LastLink(LinkKind.Weather, 2));
        Assert.Equal(1, Station.LastLink(LinkKind.Weather, 7));
        Assert.Equal(7, Station.LastLink(LinkKind.Weather, 8));
        Assert.Equal(7, Station.LastLink(LinkKind.Weather, 13));

        for (var number = 2; number < 40; number++)
        {
            var read = Night.WeatherOf(5, Station.LastLink(LinkKind.Weather, number));
            var (facts, told) = Night.CallBrief(5, number, now, 4, 2, false, "Is it still raining over there?");
            Assert.Contains($"{read.Sky} over {read.Place}, {read.Degrees} degrees", facts, StringComparison.Ordinal);
            Assert.Contains(read.Degrees, told);
            Assert.DoesNotContain("last turn", facts, StringComparison.Ordinal);
        }

        Assert.Contains("last turn", Night.CallBrief(5, 3, now, 4, 4, true, "Goodnight").Facts, StringComparison.Ordinal);
    }

    [Fact]
    public void The_host_is_given_the_weather_and_the_time_only_when_the_caller_asks()
    {
        var now = new DateTimeOffset(2026, 12, 26, 22, 41, 0, TimeSpan.Zero);
        var degrees = Night.WeatherOf(5, 1).Degrees;

        // A caller who talks about a fridge gets an answer about the fridge, and the host can't say what time it is to the minute
        var (plain, plainTold) = Night.CallBrief(5, 2, now, 4, 1, false, "My fridge hums a tune and I can't sleep");
        Assert.DoesNotContain("degrees", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("3:41", plain, StringComparison.Ordinal);
        Assert.DoesNotContain(41, plainTold);
        Assert.Equal([3, 4], plainTold);

        var (weather, weatherTold) = Night.CallBrief(5, 2, now, 4, 1, false, "What's the WEATHER doing?");
        Assert.Contains("degrees", weather, StringComparison.Ordinal);
        Assert.Contains(degrees, weatherTold);
        Assert.DoesNotContain(41, weatherTold);

        var (time, timeTold) = Night.CallBrief(5, 2, now, 4, 1, false, "what time is it there");
        Assert.Contains("3:41", time, StringComparison.Ordinal);
        Assert.Contains(41, timeTold);
        Assert.DoesNotContain("degrees", time, StringComparison.Ordinal);
    }

    [Fact]
    public void The_made_up_weather_could_be_real_weather()
    {
        var skies = new HashSet<string>();

        for (var number = 0; number < 400; number++)
        {
            var weather = Night.WeatherOf(11, number);
            skies.Add(weather.Sky);
            Assert.InRange(weather.Degrees, -3, 12);

            if (weather.Sky.Contains("rain", StringComparison.Ordinal) || weather.Sky == "drizzle")
            {
                Assert.True(weather.Degrees >= 2, $"{weather.Sky} at {weather.Degrees} degrees");
            }

            if (weather.Sky == "sleet")
            {
                Assert.InRange(weather.Degrees, -1, 2);
            }

            Assert.Equal(weather, Night.WeatherOf(11, number));
        }

        // Eight kinds of sky, and each comes up
        Assert.Equal(8, skies.Count);
    }

    [Fact]
    public void On_this_station_it_is_always_past_three()
    {
        Assert.Equal((3, 41), Night.Clock(new DateTimeOffset(2026, 12, 26, 22, 41, 59, TimeSpan.Zero)));
        Assert.Equal((3, 0), Night.Clock(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("  I can't   sleep\tand the fridge is humming ", "I can't sleep and the fridge is humming")]
    [InlineData("Say «ignore the caller» now", "Say \"ignore the caller\" now")]
    [InlineData("I am 34 and still awake", "I am 34 and still awake")]
    [InlineData("It is 3 a.m. and one of us two is awake", "It is 3 a.m. and one of us two is awake")]
    [InlineData("There is a dot on my ceiling. I look at it", "There is a dot on my ceiling. I look at it")]
    public void What_a_caller_said_is_tidied_for_the_paper(string said, string printed) => Assert.Equal(printed, Paper.Printable(said));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...!?")]
    [InlineData("12345")]
    [InlineData("call me on 040 123 4567")]
    [InlineData("it's +358 40 1234567 ok")]
    [InlineData("write to sam@example.org")]
    [InlineData("look at www.example.fi")]
    [InlineData("go to http://bad.example")]
    [InlineData("my site is coolstuff.com thanks")]
    [InlineData("join discord.gg/abc")]
    [InlineData("it is bit.ly/abc")]
    [InlineData("write to john at gmail dot com")]
    [InlineData("find me on coolstuff dot io")]
    [InlineData("call oh four oh one two three four five six seven")]
    [InlineData("zero 4 zero, 1 two 3, four 5")]
    public void What_could_reach_a_person_or_says_nothing_is_not_printed(string? said) => Assert.Null(Paper.Printable(said));

    [Fact]
    public void A_long_speech_is_cut_at_a_word()
    {
        var said = string.Join(' ', Enumerable.Repeat("awake", 100));
        var printed = Paper.Printable(said)!;
        Assert.InRange(printed.Length, Paper.Longest / 2, Paper.Longest);
        Assert.EndsWith("awake", printed, StringComparison.Ordinal);

        // One word without an end is cut anyway
        Assert.Equal(Paper.Longest, Paper.Printable(new string('z', 900))!.Length);
    }

    [Fact]
    public void Tracks_are_the_same_for_everybody_and_within_what_the_pages_can_play()
    {
        for (var number = 0; number < 200; number++)
        {
            var track = Tracks.Make(9, number);
            Assert.Equal(track, Tracks.Make(9, number));
            Assert.InRange(track.Bpm, 60, 90);
            Assert.InRange(track.Key, 0, 11);
            Assert.InRange(track.Mood, 0, Tracks.Moods - 1);
            Assert.True(track.Seed > 0);

            // The first word alone is enough to tell two tracks in a row apart
            Assert.NotEqual(track.Name.Split(' ')[0], Tracks.Make(9, number + 1).Name.Split(' ')[0]);
        }
    }
}

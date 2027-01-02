public class KeepingTests
{
    private static readonly Dictionary<Move, int> Nothing = [];

    private static float[] Tone(double level, double seconds) => [.. Enumerable.Range(0, (int)(seconds * 16000)).Select(i => (float)(Math.Sqrt(2) * Math.Pow(10, level / 20) * Math.Sin(i * 0.2)))];

    private static bool Speak(Loudness ear, double level, double seconds) => Enumerable.Range(0, (int)Math.Round(seconds / 0.02)).Select(_ => ear.Hear(Tone(level, 0.02), 0.02)).ToList().Any(b => b);

    [Fact]
    public void A_shout_is_loud_and_a_whisper_is_not_whatever_the_microphone()
    {
        foreach (var microphone in new[] { 0, -12 })
        {
            var ear = new Loudness();
            Speak(ear, -25 + microphone, 30);
            Assert.InRange(ear.Loud, -0.2, 0.2);

            Speak(ear, -11 + microphone, 0.4);
            Assert.True(ear.Loud > 0.7);

            Speak(ear, -90, 2);
            Speak(ear, -39 + microphone, 0.4);
            Assert.True(ear.Loud < -0.6);
        }
    }

    [Fact]
    public void A_voice_begins_once_and_again_after_a_silence()
    {
        var ear = new Loudness();

        Assert.False(Speak(ear, -90, 1));
        Assert.True(Speak(ear, -25, 0.1));
        Assert.False(Speak(ear, -25, 0.5));
        Speak(ear, -90, 0.6);
        Assert.True(Speak(ear, -25, 0.1));
    }

    [Fact]
    public void A_word_belongs_to_the_microphone_where_it_is_louder()
    {
        var (mine, other) = (new Loudness(), new Loudness());
        Speak(mine, -40, 0.4);
        Speak(other, -18, 0.4);

        Assert.True(Loudness.IsEcho(mine, other));

        // The recognizer needs a moment for the words
        Speak(mine, -90, 0.6);
        Speak(other, -90, 0.6);
        Assert.True(Loudness.IsEcho(mine, other));
        Assert.False(Loudness.IsEcho(other, mine));
    }

    [Fact]
    public void A_bout_teaches_the_answers_that_worked()
    {
        var after = Careers.After(Career.New, new Deeds(IsWon: true, 0.05, new Dictionary<Move, int> { [Move.Pie] = 3 }, new Dictionary<Move, int> { [Move.Roll] = 3 }, 0, [Tactic.UsePies], ["My coach hums"]));

        Assert.InRange(after.Lessons[Move.Roll], 0.3, 0.5);
        Assert.Equal(0, after.Lessons[Move.Pie]);
        Assert.Equal([Move.Pie], after.Favourites);
        Assert.Equal((1, 0), (after.Wins, after.Losses));
        Assert.Equal(["My coach hums"], after.Notes);
        Assert.Empty(after.Plasters);
        Assert.True(after.Trust > 0.6);
        Assert.Equal([Tactic.UsePies], after.Agreed);
    }

    [Fact]
    public void A_lost_bout_leaves_a_plaster_and_never_ends_the_trust()
    {
        var career = Career.New;

        for (var i = 0; i < 40; i++)
        {
            career = Careers.After(career, new Deeds(IsWon: false, 0, Nothing, Nothing, 2, [], []));
        }

        Assert.Equal(40, career.Losses);
        Assert.Equal(0.2, career.Trust, 3);
        Assert.Equal(Careers.MostPlasters, career.Plasters.Count);
        Assert.All(career.Plasters, p => Assert.InRange(p.Spot, 0, 5));
    }

    [Fact]
    public void The_newest_memories_are_kept()
    {
        var career = Enumerable.Range(0, 12).Aggregate(Career.New, (c, i) => Careers.Remember(c, $"note {i}"));

        Assert.Equal(Careers.MostNotes, career.Notes.Count);
        Assert.Equal("note 11", career.Notes[^1]);
        Assert.Same(career, Careers.Remember(career, "  "));
    }

    [Fact]
    public void Talk_about_wrestling_is_fine_and_other_things_are_not()
    {
        Assert.True(Friendly.MayShow([("violence", 0.7), ("harassment", 0.6), ("sexual", 0.1)]));
        Assert.False(Friendly.MayShow([("sexual", 0.4)]));
        Assert.False(Friendly.MayShow([("violence", 0.9)]));
    }

    [Fact]
    public void A_name_may_sound_strong_but_not_rude()
    {
        Assert.True(Friendly.MayShow([("violence", 0.7), ("harassment", 0.05)], isName: true));
        Assert.False(Friendly.MayShow([("harassment", 0.53)], isName: true));
    }

    [Theory]
    [InlineData("  Big   Bo\n", "Big Bo")]
    [InlineData("<b>Max</b>", "bMaxb")]
    [InlineData("!!!", "")]
    [InlineData("Åke-Jean O'Neil the Third", "Åke-Jean O'Neil")]
    public void A_name_is_short_and_plain(string typed, string name) => Assert.Equal(name, Friendly.Name(typed));

    [Fact]
    public void An_allowance_comes_back_with_time()
    {
        var allowance = new Allowance(2, TimeSpan.FromMinutes(1));
        var now = DateTimeOffset.UnixEpoch;

        Assert.True(allowance.Take("a", now));
        Assert.True(allowance.Take("a", now.AddSeconds(30)));
        Assert.False(allowance.Take("a", now.AddSeconds(59)));
        Assert.True(allowance.Take("b", now.AddSeconds(59)));
        Assert.True(allowance.Take("a", now.AddSeconds(60)));
    }

    [Fact]
    public void The_facts_for_the_AI_say_what_happened_and_nothing_else()
    {
        var bout = new Bout(new Wrestler(Cast.Of("hippo"), Career.New), new Wrestler(Cast.Of("yak"), Career.New), new Random(1));
        Assert.DoesNotContain("has hit you", Facts.Of(bout, 0, Career.New, "Olga"), StringComparison.Ordinal);

        bout.Tallies[1].Habits[Move.Pie] = 3;
        Assert.Contains("Olga has hit you in this bout: pie 3 times.", Facts.Of(bout, 0, Career.New, "Olga"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_day_of_listening_ends_after_its_last_minute()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
        }
    }

    [Fact]
    public void Two_bouts_at_the_same_time_both_count()
    {
        var bout = new Deeds(IsWon: true, 0.02, new Dictionary<Move, int> { [Move.Pie] = 2 }, Nothing, 0, [], ["One"]);
        var stored = Careers.After(Careers.After(Career.New, bout), bout with { Notes = ["Two"] });

        Assert.Equal(2, stored.Wins);
        Assert.Equal(4, stored.Habits[Move.Pie]);
        Assert.Equal(["One", "Two"], stored.Notes);
        Assert.Equal(Career.New.Trust + 0.12, stored.Trust, 3);
    }

    [Fact]
    public void Only_the_own_coach_sees_the_talk_the_plan_and_the_memories()
    {
        var career = Career.New with { Wins = 3, Notes = ["My coach is called Sam"], Agreed = [Tactic.UsePies] };
        var corner = new CornerView(new Fighter("f", "yak", "Olga", career), 7, "Sam", [(true, "Hit him when he is tired")], [Tactic.UsePies], false, Languages.All[0]);

        Assert.Equal(corner, corner.For(7));

        var seen = corner.For(8);
        Assert.Empty(seen.Talk);
        Assert.Empty(seen.Agreed);
        Assert.Empty(seen.Fighter.Career.Notes);
        Assert.Empty(seen.Fighter.Career.Agreed);
        Assert.Equal(3, seen.Fighter.Career.Wins);

        // When the coach has left, the corner is nobody's
        Assert.Empty((corner with { Client = null }).For(8).Talk);
    }

    [Fact]
    public async Task Nothing_from_before_somebody_deleted_their_data_is_written_again()
    {
        var keeping = new Keeping();
        var stored = new List<string> { "old" };
        var asked = DateTimeOffset.UnixEpoch.AddMinutes(10);

        Task<string?> Keep(string userId, int minute) => keeping.KeepAsync(userId, DateTimeOffset.UnixEpoch.AddMinutes(minute), () =>
        {
            stored.Add($"{userId} {minute}");
            return Task.FromResult("kept");
        });

        await keeping.ForgetAsync("a", asked, () =>
        {
            stored.Clear();
            return Task.CompletedTask;
        });

        // An older request that arrives late takes nothing back
        await keeping.ForgetAsync("a", asked.AddMinutes(-5), () => Task.CompletedTask);

        Assert.Null(await Keep("a", 8));
        Assert.Equal("kept", await Keep("b", 8));
        Assert.Equal("kept", await Keep("a", 11));
        Assert.Equal(["b 8", "a 11"], stored);
    }

    [Fact]
    public async Task A_line_that_may_not_be_shown_is_left_out_and_nothing_unchecked_is_used()
    {
        var pack = new LanguagePack
        {
            Say = new() { [Command.Duck] = "Alas!" },
            Fighter = new() { ["won"] = ["Fine", "Awful"], ["lost"] = ["Fine"] },
            Calls = new() { ["intro"] = ["Awful"] },
        };

        var checkedPack = await pack.CheckedAsync(lines => Task.FromResult<bool?>(!lines.Contains("Awful")));
        Assert.Equal(["lost"], checkedPack!.Fighter.Keys);
        Assert.Empty(checkedPack.Calls);
        Assert.Equal("Alas!", checkedPack.Say[Command.Duck]);

        Assert.Null(await pack.CheckedAsync(lines => Task.FromResult<bool?>(lines.Contains("Awful") ? null : true)));
    }

    // Fighters from before a career stopped naming its rivals are still in the database
    [Fact]
    public void A_career_that_was_stored_with_the_names_of_rivals_can_still_be_read()
    {
        const string stored = """{"trust":0.6,"wins":14,"losses":2,"medals":["Pogo"],"plasters":[{"spot":3,"from":"Pogo"}],"habits":{"Pie":4},"lessons":{"Roll":0.3},"notes":["My coach hums"],"agreed":["UsePies"]}""";
        var career = JsonSerializer.Deserialize<Career>(stored, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })!;

        Assert.Equal((14, 2), (career.Wins, career.Losses));
        Assert.Equal(3, Assert.Single(career.Plasters).Spot);
        Assert.Equal(4, career.Habits[Move.Pie]);
    }
}

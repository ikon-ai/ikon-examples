public class StationTests
{
    private const double Dt = 0.25;

    /// <summary>A station that somebody listens to.</summary>
    private static Station Awake(int seed = 7)
    {
        var station = new Station(seed);
        station.Resume();
        return station;
    }

    private static List<Happening> Run(Station station, double seconds, double speech = 3)
    {
        var all = new List<Happening>();

        for (var i = 0; i < (int)Math.Round(seconds / Dt); i++)
        {
            var happened = station.Advance(Dt);
            all.AddRange(happened);

            if (happened.Any(h => h is LinkDue or GreetingDue or FarewellDue))
            {
                station.Speak(station.Due, speech);
            }
        }

        return all;
    }

    /// <summary>Runs until the caller of this page may talk.</summary>
    private static void UntilOpen(Station station, int client)
    {
        for (var i = 0; i < 4000 && !(station.OnAir?.Client == client && station.Step == CallStep.Open); i++)
        {
            Run(station, Dt);
        }

        Assert.Equal(client, station.OnAir?.Client);
        Assert.Equal(CallStep.Open, station.Step);
    }

    [Fact]
    public void A_station_nobody_listens_to_stands_still()
    {
        var station = new Station(1);
        Assert.Empty(station.Advance(600));
        Assert.Equal(0, station.Time);

        station.Resume();
        Run(station, 30);
        station.Pause();
        var time = station.Time;
        Assert.Empty(Run(station, 600));
        Assert.Equal(time, station.Time);
    }

    [Fact]
    public void A_show_that_stood_still_during_music_goes_on_with_a_new_piece_and_the_host_soon()
    {
        var station = Awake();
        Run(station, Station.Feel.FirstBed + 12);
        Assert.Equal(Phase.Bed, station.Phase);
        var before = station.Track;
        station.Pause();

        var began = Assert.Single(station.Resume().OfType<BedBegan>());
        Assert.NotEqual(before.Seed, began.Track.Seed);
        Assert.Single(Run(station, Station.Feel.FirstBed + 0.5).OfType<LinkDue>());
    }

    [Fact]
    public void The_host_speaks_soon_after_the_station_wakes()
    {
        var station = Awake();
        var happened = Run(station, Station.Feel.FirstBed + 1);
        Assert.Contains(happened, h => h is LinkDue { Kind: LinkKind.Ident });
        Assert.Equal(Phase.Link, station.Phase);
    }

    [Fact]
    public void The_first_listener_to_tune_in_hears_the_host_soon()
    {
        var station = Awake();
        Run(station, Station.Feel.FirstBed + 12);
        Assert.Equal(Phase.Bed, station.Phase);
        station.Hurry();
        var happened = Run(station, Station.Feel.Welcome + 0.5);
        Assert.Single(happened.OfType<LinkDue>());

        // While she talks, and while the station stands still, there is nothing to hurry
        station.Hurry();
        Assert.Equal(Phase.Link, station.Phase);
        station.Pause();
        station.Hurry();
        Assert.Empty(Run(station, 60));
    }

    [Fact]
    public void Music_and_talk_take_turns_and_every_kind_of_link_comes_round()
    {
        var station = Awake();
        var happened = Run(station, 900);
        var kinds = happened.OfType<LinkDue>().Select(l => l.Kind).ToList();
        Assert.True(kinds.Count >= 9, $"{kinds.Count} links in 15 minutes");

        foreach (var kind in Enum.GetValues<LinkKind>())
        {
            Assert.Contains(kind, kinds);
        }

        // Between two links there is always music, and two tracks in a row are never the same
        var order = happened.Where(h => h is LinkDue or BedBegan).ToList();

        for (var i = 1; i < order.Count; i++)
        {
            Assert.NotEqual(order[i - 1].GetType(), order[i].GetType());
        }

        var tracks = happened.OfType<BedBegan>().Select(b => b.Track).ToList();

        for (var i = 1; i < tracks.Count; i++)
        {
            Assert.NotEqual(tracks[i - 1].Name, tracks[i].Name);
            Assert.NotEqual(tracks[i - 1].Seed, tracks[i].Seed);
        }
    }

    [Fact]
    public void A_link_whose_voice_never_comes_does_not_stop_the_show()
    {
        var station = Awake();
        var beds = 0;

        for (var i = 0; i < 4 * 600; i++)
        {
            // Nobody ever calls Speak
            beds += station.Advance(Dt).Count(h => h is BedBegan);
        }

        Assert.True(beds >= 6, $"{beds} tracks in 10 minutes");
    }

    [Fact]
    public void A_voice_that_comes_too_late_is_not_played()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        UntilOpen(station, 1);

        // The greeting's voice is long over. The caller hangs up, and the station asks for a goodbye
        var greeting = station.Due;
        Assert.Single(station.Leave(1).OfType<FarewellDue>());
        Assert.False(station.Speak(greeting, 3));
        Assert.True(station.Speak(station.Due, 3));
        Assert.False(station.Speak(station.Due, 3));
    }

    [Fact]
    public void A_caller_is_on_the_air_soon_and_the_music_is_cut_short_for_them()
    {
        var station = Awake();
        Run(station, Station.Feel.FirstBed + 6);
        Assert.Equal(Phase.Bed, station.Phase);
        Run(station, 10);
        var called = station.Time;
        var caller = station.CallIn(11, "ann");
        Assert.Equal(1, caller?.Line);
        Assert.Equal([1, 0, 0, 0, 0, 0], station.Lamps());

        UntilOpen(station, 11);
        Assert.InRange(station.Time - called, Station.Feel.CallerWait, Station.Feel.CallerWait + 3 + Station.Feel.Gap + 1);
        Assert.Equal([2, 0, 0, 0, 0, 0], station.Lamps());
    }

    [Fact]
    public void Music_that_has_only_just_begun_is_not_cut_at_once()
    {
        var station = Awake();
        Run(station, Station.Feel.FirstBed + 4.5);
        Assert.Equal(Phase.Bed, station.Phase);

        // The host's link has just ended and the music has just begun when somebody calls
        station.CallIn(11, "ann");
        var bedBegan = station.Time;
        Run(station, Station.Feel.ShortestBed - 2);
        Assert.Equal(Phase.Bed, station.Phase);
        Run(station, 8);
        Assert.Equal(Phase.Call, station.Phase);
        Assert.True(station.Time - bedBegan >= Station.Feel.ShortestBed - 2);
    }

    [Fact]
    public void Callers_go_on_the_air_in_the_order_they_called()
    {
        var station = Awake();
        station.CallIn(1, "a");
        station.CallIn(2, "b");
        station.CallIn(3, "c");
        Assert.Equal(0, station.Ahead(station.CallerOf(1)!));
        Assert.Equal(1, station.Ahead(station.CallerOf(2)!));
        Assert.Equal(2, station.Ahead(station.CallerOf(3)!));

        var order = new List<int>();

        for (var i = 0; i < 4 * 400 && order.Count < 3; i++)
        {
            foreach (var greeting in Run(station, Dt).OfType<GreetingDue>())
            {
                order.Add(greeting.Client);
            }

            // Everybody hangs up as soon as they may talk
            if (station.OnAir is { } onAir && station.Step == CallStep.Open)
            {
                station.Leave(onAir.Client);
                station.Speak(station.Due, 2);
            }
        }

        Assert.Equal([1, 2, 3], order);
    }

    [Fact]
    public void After_two_calls_in_a_row_there_is_music_even_when_somebody_waits()
    {
        var station = Awake();

        for (var client = 1; client <= 4; client++)
        {
            station.CallIn(client, $"u{client}");
        }

        var happened = new List<Happening>();

        for (var i = 0; i < 4 * 600 && happened.OfType<GreetingDue>().Count() < 4; i++)
        {
            happened.AddRange(Run(station, Dt));

            if (station.OnAir is { } onAir && station.Step == CallStep.Open)
            {
                happened.AddRange(station.Leave(onAir.Client));
                station.Speak(station.Due, 2);
            }
        }

        var order = happened.Where(h => h is GreetingDue or BedBegan).Select(h => h is GreetingDue ? "call" : "music").ToList();
        Assert.Equal(["call", "call", "music", "call", "call"], order);
    }

    [Fact]
    public void One_person_holds_one_line_and_a_seventh_caller_is_refused()
    {
        var station = Awake();
        Assert.NotNull(station.CallIn(1, "ann"));
        Assert.Null(station.CallIn(2, "ann"));
        Assert.Null(station.CallIn(1, "other"));
        Assert.NotNull(station.WhyNotCallIn(2, "ann"));

        for (var client = 10; client < 15; client++)
        {
            Assert.NotNull(station.CallIn(client, $"u{client}"));
        }

        Assert.Null(station.CallIn(99, "late"));
        Assert.NotNull(station.WhyNotCallIn(99, "late"));

        // A line that is hung up is free for the next caller, with the same number
        station.Leave(12);
        Assert.Equal(station.Lamps().ToList().IndexOf(0) + 1, station.CallIn(99, "late")?.Line);
    }

    [Fact]
    public void A_caller_alone_gets_four_turns_and_the_last_answer_ends_the_call()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        var turns = 0;
        var over = new List<CallOver>();

        for (var i = 0; i < 4 * 400 && over.Count == 0; i++)
        {
            over.AddRange(Run(station, Dt).OfType<CallOver>());

            if (station.OnAir != null && station.Step == CallStep.Open)
            {
                var turn = station.Say(1)!;
                turns++;
                Assert.Equal(turns == Station.Feel.Turns, turn.IsLast);
                Assert.True(station.Answer(turn, 4));
            }
        }

        Assert.Equal(Station.Feel.Turns, turns);
        Assert.Equal(CallEnd.Done, Assert.Single(over).Why);
        Assert.Null(station.OnAir);
        Assert.Equal([0, 0, 0, 0, 0, 0], station.Lamps());
    }

    [Fact]
    public void A_caller_gets_two_turns_while_somebody_else_waits()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        station.CallIn(2, "bob");
        UntilOpen(station, 1);
        var first = station.Say(1)!;
        Assert.False(first.IsLast);
        station.Answer(first, 2);
        UntilOpen(station, 1);
        Assert.True(station.Say(1)!.IsLast);
    }

    [Fact]
    public void A_long_call_is_wrapped_up()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        UntilOpen(station, 1);
        var began = station.Time;

        // The caller holds the button again and again without a word, and says something only when the longest call has passed
        while (station.Time - began < Station.Feel.LongestCall)
        {
            Assert.True(station.Hold(1));
            Run(station, 20);
            station.Release(1);
            Run(station, 1);
        }

        Assert.True(station.Say(1)!.IsLast);
    }

    [Fact]
    public void A_caller_who_only_holds_the_button_and_lets_go_does_not_keep_the_line()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        UntilOpen(station, 1);
        var began = station.Time;
        var over = new List<CallOver>();

        for (var i = 0; i < 100 && over.Count == 0; i++)
        {
            station.Hold(1);
            over.AddRange(Run(station, 10).OfType<CallOver>());
            station.Release(1);
            over.AddRange(Run(station, 5).OfType<CallOver>());
        }

        Assert.Equal(CallEnd.TimeUp, Assert.Single(over).Why);
        Assert.InRange(station.Time - began, Station.Feel.CallEnds - 20, Station.Feel.CallEnds + 20);
    }

    [Fact]
    public void A_caller_who_says_nothing_is_taken_off()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        UntilOpen(station, 1);
        var happened = Run(station, Station.Feel.Silence + 1);
        Assert.Equal(CallEnd.Quiet, Assert.Single(happened.OfType<CallOver>()).Why);
        Assert.Contains(happened, h => h is FarewellDue { Why: CallEnd.Quiet });
        Assert.Null(station.OnAir);
    }

    [Fact]
    public void Holding_the_button_keeps_the_line_open_but_not_for_ever()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        UntilOpen(station, 1);
        Assert.True(station.Hold(1));
        Assert.False(station.Hold(1));
        Assert.Empty(Run(station, Station.Feel.Silence + 0.5).OfType<CallOver>());

        // Never let go: after the longest hold the silence counts again
        var happened = Run(station, Station.Feel.LongestHold + Station.Feel.Silence);
        Assert.Equal(CallEnd.Quiet, Assert.Single(happened.OfType<CallOver>()).Why);
    }

    [Fact]
    public void Only_the_caller_on_the_air_may_talk_and_only_when_the_line_is_open()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        station.CallIn(2, "bob");
        Assert.False(station.Hold(1));
        Assert.Null(station.Say(1));
        UntilOpen(station, 1);
        Assert.False(station.Hold(2));
        Assert.Null(station.Say(2));
        Assert.Null(station.Say(77));
        var turn = station.Say(1);
        Assert.NotNull(turn);

        // While the host works on an answer, nothing more is taken
        Assert.Null(station.Say(1));
        Assert.False(station.Hold(1));
    }

    [Fact]
    public void An_answer_for_a_call_that_has_moved_on_is_not_said()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        station.CallIn(2, "bob");
        UntilOpen(station, 1);
        var old = station.Say(1)!;
        station.Leave(1);
        station.Speak(station.Due, 2);
        Assert.False(station.Answer(old, 3));
        Assert.Empty(station.Unheard(old));

        UntilOpen(station, 2);
        Assert.False(station.Answer(old, 3));
        var turn = station.Say(2)!;
        Assert.False(station.Answer(old, 3));
        Assert.True(station.Answer(turn, 3));

        // The same answer twice is said once
        Assert.False(station.Answer(turn, 3));
    }

    [Fact]
    public void An_answer_that_never_comes_gives_the_caller_the_line_back()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        UntilOpen(station, 1);
        var turn = station.Say(1)!;
        var happened = Run(station, Station.Feel.LongestHearing + 1);
        Assert.Contains(happened, h => h is CallOpened { Client: 1 });
        Assert.Equal(CallStep.Open, station.Step);
        Assert.Equal(0, station.Turns);

        // The late answer is dropped
        Assert.False(station.Answer(turn, 3));
    }

    [Fact]
    public void Three_things_that_can_not_go_out_end_the_call()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        UntilOpen(station, 1);

        for (var miss = 1; miss < Station.Feel.Misses; miss++)
        {
            var happened = station.Unheard(station.Say(1)!);
            Assert.Contains(happened, h => h is CallOpened);
            Assert.Equal(CallStep.Open, station.Step);
        }

        var last = station.Unheard(station.Say(1)!);
        Assert.Equal(CallEnd.Lost, Assert.Single(last.OfType<CallOver>()).Why);
        Assert.Contains(last, h => h is FarewellDue { Why: CallEnd.Lost });
        Assert.Equal(0, station.Turns);
    }

    [Fact]
    public void Hanging_up_on_the_air_ends_the_call_and_leaving_the_queue_frees_the_line()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        station.CallIn(2, "bob");
        Assert.Empty(station.Leave(2));
        Assert.Equal([1, 0, 0, 0, 0, 0], station.Lamps());

        UntilOpen(station, 1);
        var happened = station.Leave(1);
        Assert.Equal(CallEnd.HungUp, Assert.Single(happened.OfType<CallOver>()).Why);
        station.Speak(station.Due, 2);
        Assert.Contains(Run(station, 6), h => h is BedBegan);
    }

    [Fact]
    public void Every_line_of_a_person_is_freed_together()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        station.CallIn(2, "bob");
        UntilOpen(station, 1);
        var happened = station.LeaveUser("ann");
        Assert.Single(happened.OfType<CallOver>());
        Assert.Null(station.CallerOf(1));
        Assert.NotNull(station.CallerOf(2));
    }

    [Fact]
    public void When_the_last_listener_has_gone_nobody_is_left_on_the_phones()
    {
        var station = Awake();
        station.CallIn(1, "ann");
        station.CallIn(2, "bob");
        UntilOpen(station, 1);
        var turn = station.Say(1)!;
        station.Pause();
        var happened = station.Resume();
        Assert.Contains(happened, h => h is BedBegan);
        Assert.Null(station.OnAir);
        Assert.Equal([0, 0, 0, 0, 0, 0], station.Lamps());
        Assert.False(station.Answer(turn, 3));
    }

    /// <summary>
    /// People call, talk, fall silent, hang up and leave at random for two hours of show. Whatever they do, music comes back within about nine minutes,
    /// a call never lasts longer than its limit allows, and nobody is ever on two lines.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Whatever_callers_do_the_show_goes_on(int seed)
    {
        var random = new Random(seed);
        var station = Awake(seed);
        var lastBed = 0.0;
        var callBegan = 0.0;
        var pending = new List<(Turn Turn, double At)>();
        var longestCall = Station.Feel.CallEnds + Station.Feel.LongestSpeech + 2;

        for (var i = 0; i < 4 * 7200; i++)
        {
            var happened = station.Advance(Dt).ToList();

            if (random.Next(40) == 0)
            {
                var client = random.Next(1, 12);
                station.CallIn(client, $"u{client % 9}");
            }

            if (random.Next(300) == 0)
            {
                happened.AddRange(station.Leave(random.Next(1, 12)));
            }

            if (station.OnAir is { } onAir && station.Step == CallStep.Open)
            {
                switch (random.Next(30))
                {
                    case 0:
                        station.Hold(onAir.Client);
                        break;
                    case 1:
                        station.Release(onAir.Client);
                        break;
                    case 2:
                        pending.Add((station.Say(onAir.Client)!, station.Time + random.NextDouble() * 30));
                        break;
                }
            }

            foreach (var (turn, _) in pending.Where(p => p.At <= station.Time).ToList())
            {
                if (random.Next(4) == 0)
                {
                    happened.AddRange(station.Unheard(turn));
                }
                else
                {
                    station.Answer(turn, 2 + random.NextDouble() * 10);
                }

                pending.RemoveAll(p => p.Turn == turn);
            }

            // Sometimes the voice that is due never comes
            if (happened.Any(h => h is LinkDue or GreetingDue or FarewellDue) && random.Next(5) > 0)
            {
                station.Speak(station.Due, 1 + random.NextDouble() * 12);
            }

            if (happened.Any(h => h is BedBegan))
            {
                lastBed = station.Time;
            }

            if (happened.Any(h => h is GreetingDue))
            {
                callBegan = station.Time;
            }

            if (station.OnAir != null)
            {
                Assert.True(station.Time - callBegan < longestCall, $"a call of {station.Time - callBegan:0} s");
            }

            Assert.True(station.Time - lastBed < 2 * longestCall + 60, $"no music for {station.Time - lastBed:0} s");
            Assert.Equal(station.Lamps().Count(l => l == 2), station.OnAir == null ? 0 : 1);
            var users = Enumerable.Range(1, 12).Select(station.CallerOf).Where(c => c != null).Select(c => c!.UserId).ToList();
            Assert.Equal(users.Count, users.Distinct().Count());
        }
    }
}

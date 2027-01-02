public class SkyTests
{
    private readonly Sky _sky = new(Given.World);
    private double _now = 100;

    private Pilot Join(int id, Fix? at = null)
    {
        var pilot = _sky.Join(id, $"user {id}", $"Pilot {id}", id, Given.Dawn, _now);

        if (at is { } fix)
        {
            pilot.Fix = fix with { At = _now };
            pilot.HasFlown = true;
        }

        return pilot;
    }

    private List<SkyNews> Tick(double seconds = 0.1, double hoursOfDay = 2)
    {
        _now += seconds;
        return [.. _sky.Tick(_now, 600, Given.Dawn.AddMinutes(hoursOfDay))];
    }

    private List<string> Heard(Pilot pilot, IEnumerable<SkyNews> news) => [.. news.OfType<SkyNews.Say>().Where(s => s.Line.To == pilot.Id).Select(s => s.Line.Phrase)];

    private void Fly(Pilot pilot, Fix fix) => _sky.Hear(pilot.Id, pilot.Placing, fix with { At = _now });

    [Fact]
    public void One_person_at_a_time_has_a_runway_and_the_next_one_gets_it_when_it_is_free()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var first = Join(1, Given.Flying(0, -2000, 300, 2400));
        var second = Join(2, Given.Flying(0, -2600, 300, 2800));

        Assert.NotNull(_sky.AskFor(first, linnet, _now).Landing);
        var refused = _sky.AskFor(second, linnet, _now);
        Assert.Null(refused.Landing);
        Assert.Equal(1, refused.Blocker);
        Assert.DoesNotContain("yourturn", Heard(second, Tick()));

        _sky.Quit(first);
        Assert.Contains("yourturn", Heard(second, Tick()));
        Assert.NotNull(second.Coach);
    }

    [Fact]
    public void A_computer_pilot_gives_its_runway_to_a_person()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var fix = Given.Flying(0, -2000, 300, 2400);
        Assert.NotNull(_sky.Tower.Ask(-1, true, linnet, fix, Given.Calm, [], 0).Landing);
        Assert.Null(_sky.Tower.Ask(-2, true, linnet, fix, Given.Calm, [], 0).Landing);
        var answer = _sky.Tower.Ask(1, false, linnet, fix, Given.Calm, [], 0);
        Assert.NotNull(answer.Landing);
        Assert.Equal(-1, answer.SentAround);
    }

    [Fact]
    public void A_runway_with_somebody_on_it_is_given_to_nobody_else()
    {
        var linnet = Given.World.Airfield("linnet")!;
        Join(1, Given.Flying(0, linnet.X, linnet.Height, linnet.Z, speed: 0, flags: FixFlags.Ground));
        var second = Join(2, Given.Flying(0, -2000, 300, 2400));
        Assert.Equal(1, _sky.AskFor(second, linnet, _now).Blocker);
    }

    [Fact]
    public void An_aeroplane_cannot_jump_and_old_poses_do_not_count_after_a_placing()
    {
        var pilot = Join(1, Given.Flying(0, 0, 300, 0));
        _now += 1;
        Fly(pilot, Given.Flying(0, 5000, 300, 0));
        Assert.Equal(0, pilot.Fix.X);
        Fly(pilot, Given.Flying(0, 40, 300, 0));
        Assert.Equal(40, pilot.Fix.X);
        _sky.Hear(1, pilot.Placing - 1, Given.Flying(_now, 60, 300, 0));
        Assert.Equal(40, pilot.Fix.X);
        Fly(pilot, Given.Flying(0, float.NaN, 300, 0));
        Assert.Equal(40, pilot.Fix.X);
    }

    [Fact]
    public void The_boat_brings_somebody_from_the_sea_to_the_nearest_runway()
    {
        var pilot = Join(1, Given.Flying(0, 4300, 0, 0, speed: 0, flags: FixFlags.Sea));
        Assert.Contains("swim", Heard(pilot, Tick()));
        Tick(5);
        Assert.True(pilot.Fix.IsInSea);
        Fly(pilot, pilot.Fix);
        var news = Tick(5);
        Assert.Contains("dry", Heard(pilot, news));
        Assert.True(Given.World.Airfield("tern")!.IsOnRunway(pilot.Fix.X, pilot.Fix.Z));
    }

    [Fact]
    public void Fuel_runs_low_in_the_air_and_fills_on_a_runway()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var pilot = Join(1, Given.Flying(0, 0, 400, 5000));
        pilot.Fuel = 0.19f;
        Assert.Contains("fuel.low", Heard(pilot, Tick()));
        pilot.Fix = Given.Flying(_now, linnet.X, linnet.Height, linnet.Z, speed: 0, flags: FixFlags.Ground);

        for (var i = 0; i < 9; i++)
        {
            Tick(1);
        }

        Assert.Equal(1, pilot.Fuel);
    }

    [Fact]
    public void The_doctor_needs_a_landing_at_both_ends_in_the_right_order()
    {
        var job = new Job(JobKind.Doctor, Given.World, 0);
        Assert.Equal(JobNews.None, job.Stopped(Given.World.Airfield("tern")!));
        Assert.Equal(JobNews.Step, job.Stopped(Given.World.Airfield("linnet")!));
        Assert.Equal(JobNews.Done, job.Stopped(Given.World.Airfield("tern")!));
    }

    [Fact]
    public void The_post_falls_only_from_low_down_and_before_dark()
    {
        var marrow = Given.World.Place("marrow")!;
        var ground = Given.World.Ground(marrow.X, marrow.Z);
        var job = new Job(JobKind.Post, Given.World, 0);
        Assert.Equal(JobNews.None, job.Watch(Given.Flying(0, marrow.X, ground + 300, marrow.Z), new Trail(), _sky.Life, 12));
        Assert.Equal(JobNews.TooLate, job.Watch(Given.Flying(0, 0, 300, 5000), new Trail(), _sky.Life, 21));
        Assert.Equal(JobNews.Step, job.Watch(Given.Flying(0, marrow.X, ground + 90, marrow.Z), new Trail(), _sky.Life, 12));
        Assert.DoesNotContain("marrow", job.Left);
    }

    [Theory]
    [InlineData(360, JobNews.Done)]
    [InlineData(200, JobNews.None)]
    public void A_ring_has_to_go_all_the_way_around(int degrees, JobNews expected)
    {
        var castle = Given.World.Place("castle")!;
        var trail = new Trail();
        var fix = default(Fix);

        for (var a = 0; a <= degrees; a += 5)
        {
            var (x, z) = Geo.Ahead(castle.X, castle.Z, a, 600);
            fix = Given.Flying(a / 5, x, 350, z);
            trail.Watch(fix);
        }

        Assert.Equal(expected, new Job(JobKind.Ring, Given.World, 0).Watch(fix, trail, _sky.Life, 12));
    }

    [Fact]
    public void What_one_of_a_crew_does_counts_for_both()
    {
        var first = Join(1, Given.Flying(0, 0, 300, 5000));
        var second = Join(2, Given.Flying(0, 200, 300, 5000));
        Assert.Null(_sky.Give(first, JobKind.Balloon, _now, Given.Dawn));
        Assert.Null(_sky.Share(second, first, _now));
        var life = Wildlife.At(600, Given.World);
        second.Fix = Given.Flying(_now, life.BalloonX + 50, life.BalloonY, life.BalloonZ);
        var news = Tick();
        Assert.Equal([1, 2], news.OfType<SkyNews.Finished>().Select(f => f.Pilot.Id).Order());
        Assert.Null(first.Job);
    }

    [Fact]
    public void A_runway_stays_with_somebody_for_as_long_as_they_are_talked_down()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var slow = Join(1, Given.Flying(0, linnet.X - 3000, 400, linnet.Z));
        var next = Join(2, Given.Flying(0, linnet.X + 3000, 400, linnet.Z));
        Assert.NotNull(_sky.AskFor(slow, linnet, _now).Landing);
        var coach = slow.Coach;

        for (var second = 0; second < Tower.KeptFor + 60; second++)
        {
            Fly(slow, slow.Fix);
            Fly(next, next.Fix);
            Tick(1);
        }

        // The same talk-down goes on, and the runway was never free in between
        Assert.Same(coach, slow.Coach);
        Assert.Null(_sky.AskFor(next, linnet, _now).Landing);
        Assert.Null(next.Coach);
    }

    [Fact]
    public void A_runway_of_somebody_whose_page_sleeps_goes_to_the_next_and_they_ask_again_when_they_are_back()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var sleeper = Join(1, Given.Flying(0, linnet.X - 3000, 400, linnet.Z));
        var next = Join(2, Given.Flying(0, linnet.X + 3000, 400, linnet.Z));
        Assert.NotNull(_sky.AskFor(sleeper, linnet, _now).Landing);

        for (var second = 0; second < Tower.KeptFor + 60; second++)
        {
            Fly(next, next.Fix);
            Tick(1);
        }

        Assert.NotNull(_sky.AskFor(next, linnet, _now).Landing);
        Fly(sleeper, sleeper.Fix);
        Assert.Contains("wait", Heard(sleeper, Tick()));
        Assert.Null(sleeper.Coach);
        Assert.Equal("linnet", _sky.Tower.WaitsFor(1));
    }

    [Fact]
    public void Somebody_who_takes_off_before_the_answer_is_not_talked_down()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var onRunway = new Fix(0, linnet.X, linnet.Height, linnet.Z, linnet.Heading, 0, 0, 0, 0, 0, FixFlags.Ground);
        var pilot = Join(1, onRunway);
        var takeOff = Options.For(_sky, pilot, _now, Given.Dawn).Single(o => o.Id == "takeoff");

        // The AI is still choosing its words
        Fly(pilot, Given.Flying(0, linnet.X, linnet.Height + 30, linnet.Z, linnet.Heading));
        Assert.Null(takeOff.Do());
        Assert.Null(pilot.Coach);
        Assert.Null(_sky.Tower.HeldBy(1));
    }

    [Fact]
    public void Somebody_who_waited_to_take_off_and_left_without_the_runway_is_not_called_back_to_it()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var onRunway = new Fix(0, linnet.X, linnet.Height, linnet.Z, linnet.Heading, 0, 0, 0, 0, 0, FixFlags.Ground);
        var (first, second) = (Join(1, onRunway), Join(2, onRunway));
        Assert.Equal("wait.off", Options.For(_sky, second, _now, Given.Dawn).Single(o => o.Id == "takeoff").Do());
        Assert.Equal("linnet", _sky.Tower.WaitsFor(2));

        Fly(second, Given.Flying(0, linnet.X, linnet.Height + 30, linnet.Z, linnet.Heading));
        Fly(first, Given.Flying(0, linnet.X + 2000, 400, linnet.Z));
        var heard = Heard(second, [.. Tick(), .. Tick()]);
        Assert.DoesNotContain("yourturn", heard);
        Assert.Null(second.Coach);
        Assert.Null(_sky.Tower.WaitsFor(2));
        Assert.Null(_sky.Tower.HeldBy(2));
    }

    [Fact]
    public void A_page_that_sleeps_uses_no_fuel_and_is_told_nothing()
    {
        var pilot = Join(1, Given.Flying(0, 0, 400, 5000) with { Throttle = 1 });
        pilot.Fuel = 0.21f;
        List<SkyNews> news = [];

        for (var second = 0; second < 300; second++)
        {
            news.AddRange(Tick(1));
        }

        Assert.Empty(Heard(pilot, news));
        Assert.InRange(pilot.Fuel, 0.2f, 0.21f);

        // Awake again, it goes on as before
        for (var second = 0; second < 30; second++)
        {
            Fly(pilot, pilot.Fix);
            news.AddRange(Tick(1));
        }

        Assert.Contains("fuel.low", Heard(pilot, news));
    }

    [Fact]
    public void The_radio_calls_somebody_hidden_by_the_name_the_app_gave_also_when_a_computer_pilot_makes_way_for_them()
    {
        var ear = Join(1, Given.Flying(0, 0, 2500, 7000));
        var other = Join(2, Given.Flying(0, 0, 2500, 7200));
        _sky.Hide(ear, other.Id);
        (Airfield Airfield, int Computer)? cleared = null;

        // Until a computer pilot is on its way down to a runway
        for (var i = 0; i < 4000 && cleared == null; i++)
        {
            Fly(ear, ear.Fix);
            Fly(other, other.Fix);
            Tick(0.5);
            cleared = Given.World.Airfields.Where(a => _sky.Tower.HolderOf(a.Id) is { IsComputer: true }).Select(a => (a, _sky.Tower.HolderOf(a.Id)!.Pilot)).Cast<(Airfield, int)?>().FirstOrDefault();
        }

        var (airfield, computer) = cleared!.Value;
        ear.Fix = _sky.Computers.Single(c => c.Id == computer).Pilot.Fix with { At = _now, Flags = FixFlags.None };
        Assert.Equal(computer, _sky.AskFor(other, airfield, _now).SentAround);
        var line = Tick().OfType<SkyNews.Say>().Single(s => s.Line.To == ear.Id && s.Line.Phrase == "pip.round").Line;
        Assert.Equal(new Word.Name(Callsign.For(other.Color, other.Id)), line.Words["name"]);
    }

    // Everything flies its round for 50 simulated minutes: no computer pilot may hit the ground, jump or wait for ever
    [Fact]
    public void Computer_pilots_fly_their_rounds_and_land()
    {
        var person = Join(1, Given.Flying(0, 0, 2500, 7000));
        var landings = new Dictionary<string, int>();
        var before = new Dictionary<int, Fix>();

        // Half a second is the longest step that a computer pilot takes
        for (var i = 0; i < 3000 * 2; i++)
        {
            person.Fuel = 1;
            person.Fix = person.Fix with { At = _now };
            Tick(1 / 2.0);

            foreach (var (id, pilot, who, _) in _sky.Computers)
            {
                var fix = pilot.Fix;

                if (!fix.IsOnGround && fix.Y <= Given.World.Ground(fix.X, fix.Z) - 0.5f)
                {
                    Assert.Fail($"{who.Name} is in the ground at {fix}");
                }

                if (before.TryGetValue(id, out var last))
                {
                    Assert.True(FlightRules.CouldFly(last, fix));

                    if (fix.IsOnGround && !last.IsOnGround)
                    {
                        landings[who.Name] = landings.GetValueOrDefault(who.Name) + 1;
                    }
                }

                before[id] = fix;
            }
        }

        Assert.True(landings.Count(l => l.Value >= 2) == 4, string.Join("; ", _sky.Computers.Select(c => $"{c.Who.Name} landed {landings.GetValueOrDefault(c.Who.Name)} times and is at {c.Pilot.Fix.X:0} {c.Pilot.Fix.Y:0} {c.Pilot.Fix.Z:0}, waiting {c.Pilot.IsWaiting}")));
    }

    [Fact]
    public void Who_comes_by_a_friends_link_starts_beside_them_when_the_page_opens_and_is_not_moved_later()
    {
        var friend = Join(1, Given.Flying(90, 0, 600, 0));
        var guest = _sky.Join(2, "user 2", "Guest", 1, Given.Dawn, _now, friend);
        friend.Fix = friend.Fix with { X = 400 };
        _sky.Opened(guest, _now);
        Assert.InRange(guest.Fix.DistanceTo(friend.Fix.X, friend.Fix.Z), 25, 60);

        guest.HasFlown = true;
        friend.Fix = friend.Fix with { X = 900 };
        _sky.Opened(guest, _now);
        Assert.True(guest.Fix.X < 500);
    }

    [Fact]
    public void An_aeroplane_whose_page_has_gone_quiet_is_not_in_the_way_and_comes_back_when_it_speaks()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var pilot = Join(1, new Fix(0, linnet.X, linnet.Height, linnet.Z, linnet.Heading, 0, 0, 0, 0, 0, FixFlags.Ground));
        Tick();
        Assert.Contains(1, _sky.OnRunway(linnet));
        Tick(10);
        Assert.DoesNotContain(1, _sky.OnRunway(linnet));
        Assert.DoesNotContain(_sky.Everybody(), e => e.Id == 1);

        Fly(pilot, pilot.Fix);
        Assert.Contains(1, _sky.OnRunway(linnet));
    }
}

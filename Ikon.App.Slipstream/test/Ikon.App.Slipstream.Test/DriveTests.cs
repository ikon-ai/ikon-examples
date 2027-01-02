public class DriveTests
{
    private const int Gas = 1;

    /// <summary>A number of a car as it travels to the browsers, in the order of FIELDS in drive.js.</summary>
    private static double Field(Road.Run run, int seat, string name)
    {
        using var reader = new StreamReader(typeof(Road).Assembly.GetManifestResourceStream("drive.js")!);
        using var engine = new Engine();
        engine.Modules.Add("drive", reader.ReadToEnd());
        var fields = engine.Modules.Import("drive").Get("FIELDS").AsArray().Select(f => f.AsString()).ToList();
        var at = fields.IndexOf(name);
        Assert.True(at >= 0, $"No car has {name}");
        return BinaryPrimitives.ReadSingleLittleEndian(run.Save().AsSpan((seat * fields.Count + at) * 4));
    }

    private static Road.Run Start(int seats, int laps = HeatRules.Laps) => ReadyTracks.Road("coral-coast")!.Start(laps, seats);

    private static List<Happening> Go(Road.Run run, int steps)
    {
        var all = new List<Happening>();

        for (var i = 0; i < steps; i++)
        {
            all.AddRange(run.Step());
        }

        return all;
    }

    [Fact]
    public void NobodyLeavesBeforeTheLightsGoOut()
    {
        var run = Start(1);
        run.Sit(0, false);
        run.Hold(0, 0, Gas);
        Go(run, Road.Go);

        Assert.Equal(0, run.Cars[0].Speed, 2);
        Go(run, 60);
        Assert.True(run.Cars[0].Speed > 10);
    }

    [Fact]
    public void ACarBehindAnotherGetsATow()
    {
        var run = Start(3);
        Go(run, Road.Go + 240);

        // The grid is a line, so somebody behind is in the tow, and the first is not
        var order = HeatRules.Order(run.Cars);
        Assert.True(run.Cars[order[0]].Draft < 0.05);
        Assert.Contains(order.Skip(1), seat => run.Cars[seat].Draft > 0.2);
    }

    [Fact]
    public void DrivingStraightAtACornerEndsInTheWallAndNotOutsideIt()
    {
        var run = Start(1);
        run.Sit(0, false);
        run.Hold(0, 100, Gas);
        var events = Go(run, Road.Go + 600);

        Assert.Contains(events, e => e.Type is "wall" or "crash");
        Assert.InRange(Math.Abs(Field(run, 0, "d")), 0, 14);
    }

    [Fact]
    public void ARaceEndsAfterItsLapsAndTellsTheTimeOfEachLap()
    {
        var run = Start(1, laps: 2);
        var events = Go(run, Road.Go);

        for (var i = 0; i < 80 * Road.Rate && run.Cars[0].Done == 0; i++)
        {
            events.AddRange(run.Step());
        }

        // Nothing more is told right after the finish
        events.AddRange(Go(run, Road.Rate));
        var laps = events.Where(e => e.Type == "lap").Select(e => e.Power).ToList();

        Assert.Equal(2, laps.Count);
        Assert.Equal(run.Cars[0].Done, Assert.Single(events, e => e.Type == "finish").Power, 6);
        // The way from the grid to the line is part of the race, but not of the first lap
        Assert.InRange(run.Cars[0].Done - laps.Sum(), 0.2, 4);
    }

    [Fact]
    public void RollingBackOverTheLineAndForwardAgainDoesNotBeginTheLapAnew()
    {
        const int Brake = 2;
        var road = ReadyTracks.Road("coral-coast")!;
        var run = road.Start(HeatRules.Laps, 1);
        var events = new List<Happening>();
        var speed = 0.0;
        run.Sit(0, false);
        Go(run, Road.Go);

        bool Drive(Func<int> pedals, Func<bool> isThere, int most)
        {
            for (var i = 0; i < most && !isThere(); i++)
            {
                var before = run.Cars[0].Progress;
                run.Hold(0, 0, pedals());
                events.AddRange(run.Step());
                speed = (run.Cars[0].Progress - before) * road.Length * Road.Rate;
            }

            return isThere();
        }

        Assert.True(Drive(() => Gas, () => run.Cars[0].Progress > 0, 10 * Road.Rate));
        var began = Field(run, 0, "since");

        // Slowly, because a car that goes backwards fast is put back on the road
        Assert.True(Drive(() => speed > -3 ? Brake : 0, () => run.Cars[0].Progress < 0, 20 * Road.Rate));
        Drive(() => 0, () => false, 6 * Road.Rate);
        Assert.True(Drive(() => Gas, () => run.Cars[0].Progress > 0, 10 * Road.Rate));

        Assert.Equal((1, 0, began), (Field(run, 0, "lap"), Field(run, 0, "back"), Field(run, 0, "since")));
        Assert.DoesNotContain(events, e => e.Type == "lap");
    }

    [Fact]
    public void ACornerIsFoundByTheNumberPeopleKnowItBy()
    {
        var road = ReadyTracks.Road("coral-coast")!;
        var second = road.Turns[1];

        Assert.Equal(2, road.TurnAt(2 + (second.From + second.To) / 2)!.Number);
        // Before the first corner the last one is behind the car
        Assert.Equal(road.Turns.Count, road.TurnAt(road.Turns[0].From / 2)!.Number);
    }
}

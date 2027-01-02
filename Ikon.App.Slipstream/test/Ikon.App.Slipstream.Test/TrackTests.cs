public class TrackTests
{
    [Fact]
    public void EveryReadyTrackCanBeRacedOnAsItIs() =>
        Assert.All(ReadyTracks.All, track => Assert.Null(Proof.WhyNotRace(new Road(track))));

    [Fact]
    public void AKnottedTrackBecomesOneThatCanBeRacedOn()
    {
        // Crosses itself in the middle, with corners on the spot
        (double X, double Z)[] star = [(0, 200), (120, -160), (-190, 60), (190, 60), (-120, -160), (10, 40), (0, -30)];
        var road = Proof.Find(TrackRules.Check(ReadyTracks.All[0] with { Points = [.. star.Select(p => new RoadPoint(p.X, p.Z, 0, 14))] }));

        Assert.True(road.TryOut().IsDone);
    }

    [Theory]
    [InlineData(false, 0, 0, 40)]
    [InlineData(true, 1, 0, 40)]
    [InlineData(true, 0, 3, 40)]
    [InlineData(true, 0, 0, 5)]
    public void ATrackThatTheDriverCanNotCompleteCleanlyIsRefused(bool isDone, int crashes, int walls, double slowest) =>
        Assert.NotNull(Proof.WhyNotComplete(new TrialLap(isDone, 30, walls, crashes, slowest)));

    [Fact]
    public void NothingADesignSaysGetsPastTheLimits()
    {
        var wild = ReadyTracks.All[0] with
        {
            Name = "A very long name that never ends\nand has lines",
            Points = [.. ReadyTracks.All[0].Points.Select((p, i) => p with { X = p.X * 50, Z = p.Z * 50, Y = i % 2 * 900, W = 400 })],
            Road = ReadyTracks.All[0].Road with { Color = "url(evil)", Wet = double.NaN },
            Things =
            [
                new Thing("Gate", Place.Over, 900, 0, [new Part(Shape.Box, 0, 0, 0, 10, 1, 1, 45, "#FFFFFF", 9, 9)]),
                .. Enumerable.Repeat(new Thing("Big", Place.Beside, 9999, 5, [new Part(Shape.Box, 0, -50, 0, 900, 900, 900, 0, "red", 0, 0)]), 40),
            ],
        };
        var track = TrackRules.Check(wild);

        Assert.True(track.Name.Length <= TrackRules.LongestName && !track.Name.Contains('\n'));
        Assert.True(new Road(track).Length < 1700);
        Assert.All(track.Points, p => Assert.InRange(p.W, 11, 18));
        Assert.All(track.Points.Zip(track.Points.Skip(1)), p => Assert.True(Math.Abs(p.First.Y - p.Second.Y) < 15));
        Assert.Matches("^#[0-9A-F]{6}$", track.Road.Color);
        Assert.InRange(track.Road.Wet, 0, 1);
        Assert.True(track.Things.Count <= 8);

        // A car has to fit under a gate, and nothing beside the road may reach onto it
        var beam = track.Things[0].Parts[0];
        Assert.True(beam.Y >= 6 && beam.Tilt == 0);
        Assert.True(track.Things[1].Parts[0].W <= 14.01);
    }

    [Fact]
    public void ADesignThatEndsWhereItBeganHasThatPointOnce()
    {
        (double X, double Z)[] loop = [(0, 200), (150, 140), (220, 0), (150, -140), (0, -200), (-150, -140), (-220, 0), (-150, 140)];
        var open = ReadyTracks.All[0] with { Points = [.. loop.Select(p => new RoadPoint(p.X, p.Z, 0, 14))] };
        var closed = open with { Points = [.. open.Points, open.Points[0]] };

        Assert.Equal(TrackRules.Check(open).Points, TrackRules.Check(closed).Points);
    }

    [Fact]
    public void ATrackSurvivesItsJson()
    {
        var track = ReadyTracks.All[1];

        Assert.Equal(TrackRules.ToJson(track), TrackRules.ToJson(TrackRules.FromJson(TrackRules.ToJson(track))));
    }
}

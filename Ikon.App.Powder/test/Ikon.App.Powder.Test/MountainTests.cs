public class MountainTests
{
    public static TheoryData<string> Ready => new(ReadyMountains.All.Select(m => m.Id));

    [Theory]
    [MemberData(nameof(Ready))]
    public void A_ready_mountain_can_be_ridden_through_nearly_every_gate(string id)
    {
        var mountain = ReadyMountains.Find(id)!;

        var trial = new Snow(mountain).TryOut();

        Assert.True(trial.IsDone && trial.Falls == 0 && trial.Gates >= mountain.Gates.Count - 1, $"{trial} of {mountain.Gates.Count} gates");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_wildest_design_becomes_a_mountain_that_can_be_ridden(int seed)
    {
        var (mountain, snow) = Proof.Find(MountainRules.Check(Wild(seed)));

        Assert.True(Proof.IsClean(mountain, snow.TryOut()));
    }

    [Fact]
    public void Somebody_who_only_stands_on_the_board_gets_down_too()
    {
        var ride = new Snow(ReadyMountains.All[0]).Start();

        while (!ride.Now.IsDone && ride.Now.Steps < 200 * 60)
        {
            ride.Play(new Hands(0, 0, 0, 0, 0));
        }

        Assert.True(ride.Now.IsDone);
    }

    [Fact]
    public void Broken_numbers_and_colours_are_replaced()
    {
        var wild = Wild(1);

        var mountain = MountainRules.Check(wild with
        {
            Name = " \n ",
            Bumps = double.NaN,
            Shape = [new Bend(double.PositiveInfinity, double.NaN, 900)],
            Gates = [new Gate(double.NaN, 0)],
            Look = wild.Look with { Sky = "red; }", Snow = "#000000", Light = double.NegativeInfinity },
        });

        Assert.Equal("New mountain", mountain.Name);
        Assert.Empty(mountain.Gates);
        Assert.All(mountain.Shape, b => Assert.True(b is { Pitch: >= 13 and <= 29, Width: >= 24 and <= 46, Turn: >= -22 and <= 22 }));
        Assert.InRange(mountain.Look.Light, 0.3, 1);
        Assert.Matches("^#[0-9A-F]{6}$", mountain.Look.Sky);
        // Nobody sees a track in black snow
        Assert.NotEqual("#000000", mountain.Look.Snow);
    }

    [Fact]
    public void No_gate_stands_where_people_land()
    {
        var mountain = MountainRules.Check(Wild(2) with
        {
            Length = 1000,
            Jumps = [new Jump(0.5, 0, 1)],
            Gates = [new Gate(0.2, 0), new Gate(0.47, 0), new Gate(0.55, 0), new Gate(0.7, 0)],
        });

        Assert.Equal([0.2, 0.7], mountain.Gates.Select(g => g.At));
    }

    // Every number as far out as the seed likes, the way a confused model might write them
    private static Mountain Wild(int seed)
    {
        var random = new Random(seed);
        double Far() => random.NextDouble() < 0.3 ? random.NextDouble() * 200 - 100 : random.NextDouble() * 2 - 1;
        List<T> Many<T>(int count, Func<T> make) => [.. Enumerable.Range(0, count).Select(_ => make())];

        return new Mountain("wild", "Wild", seed, 90_000, 9,
            Many(9, () => new Bend(20 + Far() * 20, 30 + Far() * 20, Far() * 90)),
            Many(40, () => new Gate(random.NextDouble(), Far())),
            Many(20, () => new Jump(random.NextDouble(), Far(), 5)),
            new Trees(TreeKind.Pine, "#2F5A50", 7, 7),
            ReadyMountains.All[0].Look,
            new Weather(WeatherKind.Snow, 1, 1));
    }
}

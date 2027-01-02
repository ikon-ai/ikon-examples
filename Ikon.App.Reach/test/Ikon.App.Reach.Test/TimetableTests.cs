public class TimetableTests
{
    private const int Eight = 8 * 3600;

    // Four stops 5 km apart on a line east, so nobody walks between them, and one more by the last
    private const int A = 0, B = 1, C = 2, D = 3, ByD = 4;

    [Fact]
    public void YouRideTheFirstVehicleYouCanCatch()
    {
        var reached = Real(Runs("1", "bus", [A, B, C], Eight - 60, Eight + 300, Eight + 900)).From(0, 0, Eight, 3600);

        // Rides take 10 minutes a stop with no wait between
        Assert.Equal(0, reached[A]);
        Assert.Equal(300 + 600, reached[B]);
        Assert.Equal(300 + 1200, reached[C]);
        Assert.Equal(Timetable.Never, reached[D]);
    }

    [Fact]
    public void NothingPastTheLimitIsReached()
    {
        var reached = Real(Runs("1", "bus", [A, B, C], Eight)).From(0, 0, Eight, 1000);

        Assert.Equal(600, reached[B]);
        Assert.Equal(Timetable.Never, reached[C]);
    }

    [Fact]
    public void AChangeTakesTimeSoAVehicleThatLeavesAtOnceIsMissed()
    {
        var reached = Real(Runs("1", "bus", [A, B], Eight), Runs("2", "bus", [B, C], Eight + 600, Eight + 1500)).From(0, 0, Eight, 3600);

        Assert.Equal(1500 + 600, reached[C]);
    }

    [Fact]
    public void AFasterVehicleThatLeavesLaterIsTaken()
    {
        var slow = Runs("1", "bus", [A, B], Eight);
        var fast = slow with { Trips = [[Eight, Eight, Eight + 1800, Eight + 1800], [Eight + 60, Eight + 60, Eight + 400, Eight + 400]] };

        Assert.Equal(400, Real(fast).From(0, 0, Eight, 3600)[B]);
    }

    [Fact]
    public void YouWalkFromAStopToTheOneBesideIt()
    {
        var reached = Real(Runs("1", "bus", [A, D], Eight)).From(0, 0, Eight, 3600);

        Assert.Equal(600 + (int)(300 / Timetable.MetresPerSecond), reached[ByD]);
    }

    [Fact]
    public void AClosedLineTakesNobodyAnywhere()
    {
        var city = Town(Runs("1", "bus", [A, B], Eight + 300), Runs("M1", "metro", [A, C], Eight + 300));
        var reached = new Timetable(city, [Changes.Close(city, ["metro"], "")]).From(0, 0, Eight, 3600);

        Assert.NotEqual(Timetable.Never, reached[B]);
        Assert.Equal(Timetable.Never, reached[C]);
    }

    [Fact]
    public void VehiclesPassAClosedStopAndCallAtTheNext()
    {
        var city = Town(Runs("1", "bus", [A, B, C], Eight));
        var reached = new Timetable(city, [Changes.Skip(city, "Stop B", "")]).From(0, 0, Eight, 3600);

        Assert.Equal(Timetable.Never, reached[B]);
        Assert.Equal(1200, reached[C]);
    }

    [Fact]
    public void ALineRunsAsOftenAsItIsTold()
    {
        var city = Town(Runs("1", "bus", [A, B], Eight - 3600, Eight + 3600));
        var often = new Timetable(city, [Changes.Every(city, ["1"], 5, "")]);

        Assert.Equal(Timetable.Never, new Timetable(city, []).From(0, 0, Eight + 60, 1800)[B]);
        Assert.Equal(240 + 600, often.From(0, 0, Eight + 60, 1800)[B]);
    }

    [Fact]
    public void ANewLineRunsBothWays()
    {
        var city = Town();
        var timetable = new Timetable(city, [Changes.NewLine(city, "9", "metro", ["Stop A", "Stop B", "Stop C"], 5, "")]);

        Assert.NotEqual(Timetable.Never, timetable.From(0, 0, Eight, 1800)[C]);
        Assert.NotEqual(Timetable.Never, timetable.From(10000, 0, Eight, 1800)[A]);
    }

    [Fact]
    public void ANewLineTakesTheNearestStopOfAName()
    {
        // Stop D is the name of the one 15 km away and of one beside Stop B
        var town = Town();
        var city = new City(town.Meta, town.Lines, [.. town.Stops, new Stop("Stop D", 0, 0, 5400, 0)], town.Patterns, town.Trips, town.Squares);

        Assert.Equal([B, 5], Changes.NewLine(city, "9", "bus", ["Stop B", "Stop D"], 5, "").Stops);
    }

    [Fact]
    public void ChangesTheCityCannotHaveAreRefused()
    {
        var city = Town(Runs("1", "bus", [A, B], Eight));

        Assert.Throws<CityException>(() => Changes.Close(city, ["99"], ""));
        Assert.Throws<CityException>(() => Changes.Close(city, [], ""));
        Assert.Throws<CityException>(() => Changes.Skip(city, "Nowhere", ""));
        Assert.Throws<CityException>(() => Changes.Every(city, ["1"], 0, ""));
        Assert.Throws<CityException>(() => Changes.NewLine(city, "9", "rocket", ["Stop A", "Stop B"], 5, ""));
        Assert.Throws<CityException>(() => Changes.NewLine(city, "9", "bus", ["Stop A"], 5, ""));
        Assert.Throws<CityException>(() => Changes.NewLine(city, "9", "bus", ["Stop A", "Stop A"], 5, ""));
    }

    [Fact]
    public void PeopleWithinReachAreCountedOnce()
    {
        var timetable = Real(Runs("1", "bus", [A, D], Eight));
        var reached = timetable.From(0, 0, Eight, 1800);

        // The squares are at the start, by Stop D and its neighbour, and 10 km away where nothing stops
        Assert.Equal((100 + 20, 1 + 2), timetable.People(0, 0, reached, 1800));
    }

    [Fact]
    public void PlacesAreWhereTheNationalGridHasThem()
    {
        // Sörnäinen metro stop H0313, as pyproj has it
        var (x, y) = Geo.ToGrid(60.187941, 24.963203);

        Assert.Equal(387049.2, x, 0.1);
        Assert.Equal(6674084.3, y, 0.1);
    }

    private sealed record Service(string Name, string Mode, int[] Stops, List<int[]> Trips);

    private static Service Runs(string name, string mode, int[] stops, params int[] starts) =>
        new(name, mode, stops, [.. starts.Select(start => stops.SelectMany((_, i) => new[] { start + 600 * i, start + 600 * i }).ToArray())]);

    private static Timetable Real(params Service[] services) => new(Town(services), []);

    private static City Town(params Service[] services) => new(
        new CityMeta("2027-01-12", []),
        [.. services.Select(s => new Line(s.Name, "", s.Mode))],
        [new Stop("Stop A", 0, 0, 0, 0), new Stop("Stop B", 0, 0, 5000, 0), new Stop("Stop C", 0, 0, 10000, 0), new Stop("Stop D", 0, 0, 15000, 0), new Stop("By D", 0, 0, 15300, 0)],
        [.. services.Select((s, i) => new Pattern(i, 0, "", s.Stops, i, []))],
        [.. services.Select(s => s.Trips)],
        [new Square(0, 0, 100, 1), new Square(15150, 0, 20, 2), new Square(10000, 3000, 5000, 5000)]);
}

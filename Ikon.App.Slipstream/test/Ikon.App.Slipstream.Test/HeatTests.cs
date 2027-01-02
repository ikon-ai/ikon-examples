public class HeatTests
{
    private static CarNow Car(double progress, double done = 0) => new(progress, done, 40, 0, false, 0, 0, 0, 0, 0, 0);

    private static Heat With(params string[] names) => names.Select((name, i) => (name, i)).Aggregate(HeatRules.New(), (heat, p) => HeatRules.Join(heat, p.i + 1, $"u{p.i}", p.name, Driver.Screen));

    [Fact]
    public void PeopleStartBehindTheComputersAndGiveTheirCarsBack()
    {
        var heat = With("Mia", "Leo");

        Assert.Equal([6, 7], heat.People.Select(s => s.Number));
        var left = HeatRules.Leave(heat, 1);
        Assert.Equal("Leo", Assert.Single(left.People).Name);
        Assert.Equal(HeatRules.Computers[7], left.Seats[7].Name);
    }

    [Fact]
    public void ANinthPersonGetsNoCar()
    {
        var heat = With("A", "B", "C", "D", "E", "F", "G", "H");

        Assert.Same(heat, HeatRules.Join(heat, 9, "u9", "I", Driver.Wheel));
    }

    [Fact]
    public void TwoPeopleAreNeverCalledTheSame()
    {
        var heat = With("Mia", "mia", "Juno");

        Assert.Equal(8, heat.Seats.Select(s => s.Name.ToLowerInvariant()).Distinct().Count());
    }

    [Fact]
    public void WhoHasFinishedIsOrderedByTimeAndTheOthersByHowFarTheyCame()
    {
        CarNow[] cars = [Car(2.5), Car(3.1, 95.2), Car(3.4, 95.1), Car(2.9), Car(0), Car(0.1), Car(0.2), Car(0.3)];
        var heat = HeatRules.Finish(With("Mia"), cars, new double[8]);

        Assert.Equal([2, 1, 3, 0, 7, 6, 5, 4], heat.Results.Select(r => r.Seat));
        Assert.Equal(10, heat.Results[0].Points);
    }

    [Fact]
    public void ARaceWaitsForThePeopleButNotForever()
    {
        var heat = With("Mia", "Leo");
        var cars = Enumerable.Repeat(Car(2), 8).ToArray();

        // The computers don't decide when it is over
        Assert.False(HeatRules.IsOver(heat, [.. cars.Take(6).Select(_ => Car(3, 80)), Car(2), Car(2)], 100));
        Assert.False(HeatRules.IsOver(heat, [.. cars.Take(7), Car(3, 90)], 100));
        Assert.True(HeatRules.IsOver(heat, [.. cars.Take(7), Car(3, 90)], 116));
        // The cars behind the last person get a moment to come in
        Assert.False(HeatRules.IsOver(heat, [.. cars.Take(6), Car(3, 91), Car(3, 90)], 92));
        Assert.True(HeatRules.IsOver(heat, [.. cars.Take(6), Car(3, 91), Car(3, 90)], 97));
    }

    [Fact]
    public void ASeasonCountsPointsAndRemembersTodayOnly()
    {
        var today = new DateTime(2027, 3, 4, 20, 0, 0, DateTimeKind.Utc);
        PastResult Row(Guid race, string user, int place, int points, DateTime at, int crashes) => new(race, at, "t", user, user, 0, place, points, new Dictionary<int, int> { [4] = crashes });
        var (one, two) = (Guid.NewGuid(), Guid.NewGuid());
        var season = new Season([Row(one, "mia", 1, 10, today.AddDays(-1), 5), Row(one, "leo", 2, 8, today.AddDays(-1), 0), Row(two, "mia", 3, 6, today, 2), Row(two, "leo", 1, 10, today, 0)]);

        Assert.Equal([("leo", 18), ("mia", 16)], season.Table.Select(s => (s.Name, s.Points)));
        Assert.Equal(2, season.CrashesToday("mia", "t", 4, today));
        Assert.Equal(0, season.WinsToday("mia", today));
        Assert.Equal((2, 1), season.Between("mia", "leo"));
    }
}

public class WheelTests
{
    private static byte[] Inputs(params (sbyte Hand, byte Flags)[] steps) => [.. steps.SelectMany(s => new[] { unchecked((byte)s.Hand), s.Flags })];

    [Fact]
    public void ALostMessageIsMadeUpForByTheNext()
    {
        var wheel = new Wheel();
        // The one for step 11 never came. The next repeats it
        wheel.Hear(10, Inputs((5, 1)), now: 7);
        wheel.Hear(12, Inputs((5, 1), (20, 1), (30, 3)), now: 8);

        Assert.Equal((5, 1), wheel.Take(10));
        Assert.Equal((20, 1), wheel.Take(11));
        Assert.Equal((30, 3), wheel.Take(12));
        Assert.Null(wheel.Take(13));
    }

    [Fact]
    public void AnInputThatComesTooLateCountsAtOnce()
    {
        var wheel = new Wheel();
        wheel.Hear(10, Inputs((40, 1), (50, 1)), now: 20);

        Assert.Equal((50, 1), wheel.Take(21));
    }

    [Fact]
    public void SomebodyWhoIsSilentLosesTheWheelUntilTheyComeBack()
    {
        var wheel = new Wheel();
        wheel.Hear(0, Inputs((0, 0)), now: 1);
        Assert.False(wheel.IsHeld);

        wheel.Hear(0, Inputs((0, 1)), now: 2);
        wheel.Take(100);
        Assert.True(wheel.IsHeld);

        wheel.Take(400);
        Assert.False(wheel.IsHeld);
    }

    [Fact]
    public void NonsenseIsNotDriven()
    {
        var wheel = new Wheel();
        wheel.Hear(9000, Inputs((99, 1)), now: 5);
        wheel.Hear(6, [1, 2, 3], now: 5);
        wheel.Hear(6, Inputs((-128, 255)), now: 5);

        Assert.Equal((-100, 15), wheel.Take(9001));
    }
}

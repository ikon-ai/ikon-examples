/// <summary>The line against results of queueing theory that are proved, so a wrong wait can't hide.</summary>
public class QueueTests
{
    // Each day begins with an empty line, which a very busy one would take hours to forget. So these lines are at most 0.75 busy
    private static double Wait(double perHour, double minutes, int servers, double spread) => Average(Flat(perHour, minutes, servers), spread);

    // With these the furthest of six groups of seeds is 2.1% off, and theory is met within 4%
    private const ulong Seeds = 6;

    private static double Average(Business business, double spread)
    {
        var (waited, served) = (0.0, 0);

        for (var seed = 1ul; seed <= Seeds; seed++)
        {
            var result = Simulator.Run(business, seed, spread: spread, isPatienceEqual: true);
            waited += result.Days.Sum(d => d.Waited);
            served += result.Served;
        }

        return waited / served;
    }

    /// <summary>The hours are weighed so that every open one is equally busy.</summary>
    private static Business Flat(double perHour, double minutes, int servers)
    {
        var line = Given.Line(perHour, minutes, servers);
        return line with { Opens = 8 * 60, Closes = 19 * 60, Anchor = line.Anchor with { Opens = 8 * 60, Closes = 19 * 60 }, To = line.From.AddDays(199), Dials = new Dictionary<Dial, Assumption>(line.Dials) { [Dial.Visitors] = Assumption.Said(perHour * 11) } };
    }

    /// <summary>The chance that all servers are busy in an M/M/c line.</summary>
    private static double ErlangC(double load, int servers)
    {
        var (term, sum) = (1.0, 0.0);

        for (var k = 0; k < servers; k++)
        {
            sum += term;
            term *= load / (k + 1);
        }

        var full = term * servers / (servers - load);
        return full / (sum + full);
    }

    private static double ErlangB(double load, int places)
    {
        var blocked = 1.0;

        for (var k = 1; k <= places; k++)
        {
            blocked = load * blocked / (k + load * blocked);
        }

        return blocked;
    }

    [Theory]
    [InlineData(20, 1.5, 1)]
    [InlineData(60, 1.2, 2)]
    public void With_exponential_service_people_wait_as_long_as_Erlang_says(double perHour, double minutes, int servers)
    {
        var load = perHour * minutes / 60;
        var expected = ErlangC(load, servers) * minutes / (servers - load);
        Assert.Equal(expected, Wait(perHour, minutes, servers, spread: 1), expected * 0.04);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    public void With_steadier_service_one_server_keeps_to_Pollaczek_and_Khinchine(double spread)
    {
        const double PerHour = 30;
        const double Minutes = 1.2;
        const double Load = PerHour * Minutes / 60;
        var expected = Load * Minutes * (1 + spread * spread) / (2 * (1 - Load));
        Assert.Equal(expected, Wait(PerHour, Minutes, 1, spread), expected * 0.04);
    }

    [Fact]
    public void As_many_find_no_seat_as_Erlang_says()
    {
        var cafe = Flat(20, 0.2, 30);
        var dials = new Dictionary<Dial, Assumption>(cafe.Dials) { [Dial.Places] = Assumption.Said(8), [Dial.SitShare] = Assumption.Said(100), [Dial.StayLength] = Assumption.Said(20) };
        var result = Simulator.Run(cafe with { Dials = dials }, 7);
        var expected = ErlangB(20 * 20.2 / 60, 8);

        // The first half hour of a day, when all seats are free, makes it a little less
        Assert.InRange(result.Days.Sum(d => d.NoPlace) / (double)result.Came, expected * 0.9, expected * 1.02);
    }

    [Fact]
    public void Only_one_guest_fits_a_hotel_for_one()
    {
        var hotel = Given.Make(Mode.Stays, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 600, 1200, (Dial.Visitors, 0.5), (Dial.Places, 1), (Dial.StayLength, 1), (Dial.Price, 200), (Dial.RainKeeps, 0), (Dial.WarmBrings, 0), (Dial.WeekendBrings, 0));
        var result = Enumerable.Range(1, 200).Select(seed => Simulator.Run(hotel, (ulong)seed)).ToList();

        // Every day somebody comes with the chance 1 - e^-0.5
        Assert.Equal(1 - Math.Exp(-0.5), result.Average(r => r.Served / 365.0), 0.005);
        Assert.All(result, r => Assert.All(r.Days, d => Assert.True(d.LongestLine <= 1)));
    }
}

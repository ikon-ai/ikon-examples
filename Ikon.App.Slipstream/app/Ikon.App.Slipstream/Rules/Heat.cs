/// <summary>Who drives a car.</summary>
public enum Driver
{
    Computer,

    /// <summary>Somebody with a car on their own screen.</summary>
    Screen,

    /// <summary>Somebody whose phone is the wheel, and whose car is on the big screen.</summary>
    Wheel,
}

/// <summary>A car on the track. Its number is also its place in the race's list of cars and its colour.</summary>
/// <param name="Client">Whose page drives it, or 0.</param>
public sealed record Seat(int Number, string Name, Driver Driver = Driver.Computer, int Client = 0, string UserId = "")
{
    public bool IsPerson => Driver != Driver.Computer;
}

public enum Phase
{
    /// <summary>Nobody has started a race on this track yet.</summary>
    Open,
    Racing,
    Over,
}

/// <summary>How somebody did in a race.</summary>
/// <param name="Time">Seconds from the start to the finish, or 0 for a car that was still on its way.</param>
/// <param name="BestLap">Seconds, or 0 without a whole lap.</param>
public sealed record Result(int Seat, string Name, bool IsPerson, string UserId, int Place, double Time, double BestLap, int Points);

/// <summary>Everybody on one track, and how far they are.</summary>
/// <param name="Race">Counts the races, so that what belongs to an earlier one can be told apart.</param>
public sealed record Heat(IReadOnlyList<Seat> Seats, Phase Phase = Phase.Open, int Race = 0)
{
    public IReadOnlyList<Result> Results { get; init; } = [];

    public Seat? Of(int client) => Seats.FirstOrDefault(s => s.IsPerson && s.Client == client);

    public IEnumerable<Seat> People => Seats.Where(s => s.IsPerson);
}

/// <summary>Who sits in which car, and what a race is worth.</summary>
public static class HeatRules
{
    public const int Laps = 3;
    public const int LongestName = 14;

    /// <summary>The computer drivers, one for each car.</summary>
    public static readonly string[] Computers = ["Juno", "Otto", "Pepper", "Bruno", "Wilma", "Ziggy", "Mango", "Hugo"];

    // Seconds the race goes on after the last person has finished, so that the cars behind can come in, and the most seconds it goes on after the first person has finished
    private const double Afterglow = 5;
    private const double Patience = 25;
    private const double Longest = 420;

    private static readonly int[] Worth = [10, 8, 6, 5, 4, 3, 2, 1];

    public static int Cars => Computers.Length;

    public static Heat New() => new([.. Computers.Select((name, i) => new Seat(i, name))]);

    /// <summary>Puts somebody in a car that a computer drives. During a race they take over the car on the road.</summary>
    /// <returns>The same heat when they already have a car or all cars are taken.</returns>
    public static Heat Join(Heat heat, int client, string userId, string name, Driver driver)
    {
        if (heat.Of(client) != null)
        {
            return heat;
        }

        // The first cars are at the front of the grid, and people start behind the computers
        var free = heat.Seats.LastOrDefault(s => !s.IsPerson);
        return free == null ? heat : With(heat, new Seat(free.Number, FreeName(heat, name, free.Number), driver, client, userId));
    }

    /// <summary>Gives the car back to the computer.</summary>
    public static Heat Leave(Heat heat, int client) => heat.Of(client) is { } seat ? With(heat, new Seat(seat.Number, Computers[seat.Number])) : heat;

    /// <summary>Gives somebody another name in their car and in the results on the screen. Without one they are called by their number.</summary>
    public static Heat Rename(Heat heat, string userId, string name)
    {
        foreach (var seat in heat.People.Where(s => s.UserId == userId).ToList())
        {
            heat = With(heat, seat with { Name = FreeName(heat, name, seat.Number) });
        }

        return heat with { Results = [.. heat.Results.Select(r => r.IsPerson && r.UserId == userId ? r with { Name = FreeName(heat, name, r.Seat) } : r)] };
    }

    public static string? WhyNotStart(Heat heat) =>
        heat.Phase == Phase.Racing ? "The race is on." :
        !heat.People.Any() ? "At least one person has to join before the race can start." : null;

    public static Heat Start(Heat heat) => heat with { Phase = Phase.Racing, Race = heat.Race + 1, Results = [] };

    /// <summary>The result, from where the cars are when the race ends. Who has finished is ordered by time, and the others by how far they came.</summary>
    /// <param name="bestLaps">Seconds for each car, or 0.</param>
    public static Heat Finish(Heat heat, IReadOnlyList<CarNow> cars, IReadOnlyList<double> bestLaps)
    {
        var order = Order(cars);
        return heat with
        {
            Phase = Phase.Over,
            Results = [.. order.Select((seat, i) => new Result(seat, heat.Seats[seat].Name, heat.Seats[seat].IsPerson, heat.Seats[seat].UserId, i + 1, cars[seat].Done, bestLaps[seat], Worth[i]))],
        };
    }

    /// <summary>The cars from the first to the last.</summary>
    public static IReadOnlyList<int> Order(IReadOnlyList<CarNow> cars) =>
        [.. Enumerable.Range(0, cars.Count).OrderBy(c => cars[c].Done > 0 ? cars[c].Done : double.MaxValue).ThenByDescending(c => cars[c].Progress)];

    /// <summary>A race is over a moment after every person is at the finish, or some time after the first of them.</summary>
    public static bool IsOver(Heat heat, IReadOnlyList<CarNow> cars, double time)
    {
        var people = heat.People.Select(s => cars[s.Number]).ToList();
        var done = people.Where(c => c.Done > 0).Select(c => c.Done).DefaultIfEmpty(double.MaxValue).ToList();
        return cars.All(c => c.Done > 0) || (people.All(c => c.Done > 0) && time > done.Max() + Afterglow) || time > done.Min() + Patience || time > Longest;
    }

    public static string CleanName(string? name, int number)
    {
        var plain = new string([.. (name ?? "").Where(c => !char.IsControl(c) && c is not ('{' or '}'))]).Trim();
        return plain.Length == 0 ? $"Number {number + 1}" : plain.Length > LongestName ? plain[..LongestName].TrimEnd() : plain;
    }

    public static string Show(double seconds) => TimeSpan.FromSeconds(seconds).ToString(seconds >= 60 ? @"m\:ss\.ff" : @"s\.ff", CultureInfo.InvariantCulture);

    /// <summary>The commentator has to be able to tell two people with the same name apart.</summary>
    private static string FreeName(Heat heat, string? name, int number)
    {
        var clean = CleanName(name, number);
        return heat.Seats.Any(s => s.Number != number && string.Equals(s.Name, clean, StringComparison.OrdinalIgnoreCase)) ? CleanName($"{clean[..Math.Min(clean.Length, LongestName - 2)]} {number + 1}", number) : clean;
    }

    private static Heat With(Heat heat, Seat seat) => heat with { Seats = [.. heat.Seats.Select(s => s.Number == seat.Number ? seat : s)] };
}

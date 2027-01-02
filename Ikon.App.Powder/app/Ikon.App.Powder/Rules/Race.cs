public enum Stage
{
    /// <summary>At the top, or looking at how a ride went.</summary>
    Watching,

    /// <summary>Waiting for the start that has been set.</summary>
    Ready,
    Riding,
}

/// <summary>How a ride went, as the server rode it.</summary>
/// <param name="Time">Seconds from the start to the finish.</param>
public sealed record Result(double Time, int Gates, int HalfTurns, double LongestAir);

/// <param name="Color">Which of the riders' colours is theirs.</param>
/// <param name="Ride">Counts this rider's starts, so that what belongs to an earlier ride can be told apart.</param>
public sealed record Rider(int Client, string UserId, string Name, int Color, Stage Stage = Stage.Watching, int Ride = 0, DateTimeOffset StartsAt = default, Result? Last = null);

/// <summary>Everybody on one slope.</summary>
public sealed record Race(IReadOnlyList<Rider> Riders)
{
    public static Race Empty { get; } = new([]);

    public Rider? Find(int client) => Riders.FirstOrDefault(r => r.Client == client);

    public Race With(Rider rider) => new([.. Riders.Select(r => r.Client == rider.Client ? rider : r)]);
}

/// <summary>Who starts when, and which time counts.</summary>
public static class RaceRules
{
    public const int Colors = 10;
    public const int MostRiders = 16;
    public const int LongestName = 16;

    /// <summary>The countdown when the start doesn't have to wait for other riders.</summary>
    public static readonly TimeSpan Countdown = TimeSpan.FromSeconds(3.4);

    /// <summary>How long the others get to join a start.</summary>
    public static readonly TimeSpan WaitForOthers = TimeSpan.FromSeconds(10);

    /// <summary>What a slow connection may cost before a ride counts as longer than it was.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(2);

    /// <summary>A rider the server hears nothing from for this long is no longer riding.</summary>
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(15);

    // Steps that may arrive early, because clocks don't run at quite the same speed
    private const int EarlySteps = 40;
    private const int StepsPerSecond = 60;

    public static Race Join(Race race, int client, string userId, string name)
    {
        if (race.Find(client) != null)
        {
            return race;
        }

        var color = Enumerable.Range(0, Colors).FirstOrDefault(c => race.Riders.All(r => r.Color != c), race.Riders.Count % Colors);
        return new Race([.. race.Riders, new Rider(client, userId, CleanName(name, color), color)]);
    }

    /// <summary>Gives somebody another name. Without one they are called by their number.</summary>
    public static Race Rename(Race race, string userId, string name) => new([.. race.Riders.Select(r => r.UserId == userId ? r with { Name = CleanName(name, r.Color) } : r)]);

    /// <summary>Whether a ride may stand on the mountain's public list. One from a room with friends never does.</summary>
    public static bool IsForEverybody(string? room) => string.IsNullOrEmpty(room);

    public static Race Leave(Race race, int client) => new([.. race.Riders.Where(r => r.Client != client)]);

    public static string? WhyNotReady(Race race, int client) => race.Find(client) switch
    {
        null => "You are not on this mountain.",
        { Stage: not Stage.Watching } => "You are already riding.",
        _ when race.Riders.Count(r => r.Stage != Stage.Watching) >= MostRiders => "The slope is full. Wait until somebody has finished riding.",
        _ => null,
    };

    /// <summary>
    /// Puts a rider at the start. Everybody waiting starts at the same moment: at once when nobody else is at the top, and otherwise after a little time for the others to join.
    /// </summary>
    public static Race Ready(Race race, int client, DateTimeOffset now)
    {
        var rider = race.Find(client)!;
        race = race.With(rider with { Stage = Stage.Ready, Ride = rider.Ride + 1, StartsAt = default });

        var isOthersAtTop = race.Riders.Any(r => r.Stage == Stage.Watching);
        var set = race.Riders.Where(r => r.Stage == Stage.Ready && r.StartsAt > now).Select(r => r.StartsAt).DefaultIfEmpty(now + WaitForOthers).Min();
        var soonest = now + Countdown;
        var start = !isOthersAtTop || set < soonest ? soonest : set;
        return new Race([.. race.Riders.Select(r => r.Stage == Stage.Ready && (r.StartsAt > now || r.Client == client) ? r with { StartsAt = start } : r)]);
    }

    /// <summary>Whether so many steps can have been ridden by now. Nobody can send a ride faster than it is ridden.</summary>
    public static bool IsPossible(Rider rider, int steps, DateTimeOffset now) => steps <= (now - rider.StartsAt).TotalSeconds * StepsPerSecond + EarlySteps;

    /// <summary>The time that counts. A ride that took longer on the clock than in its steps was slowed down, so the clock counts.</summary>
    public static double OfficialTime(double ridden, DateTimeOffset startsAt, DateTimeOffset now) => Math.Round(Math.Max(ridden, (now - startsAt - Grace).TotalSeconds), 2);

    public static string CleanName(string? name, int color)
    {
        var plain = new string([.. (name ?? "").Where(c => !char.IsControl(c))]).Trim();
        return plain.Length == 0 ? $"Rider {color + 1}" : plain.Length > LongestName ? plain[..LongestName].TrimEnd() : plain;
    }

    public static string Show(double seconds) => TimeSpan.FromSeconds(seconds).ToString(seconds >= 60 ? @"m\:ss\.ff" : @"s\.ff", CultureInfo.InvariantCulture);
}

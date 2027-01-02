/// <summary>Thrown when a change can't be made. The message tells the planner why, so that it can correct the change.</summary>
public sealed class CityException(string message) : Exception(message);

public enum ChangeKind
{
    /// <summary>The lines don't run.</summary>
    Close,

    /// <summary>Vehicles pass the stops without stopping.</summary>
    Skip,

    /// <summary>The lines run every so many minutes all day.</summary>
    Every,

    /// <summary>A new line runs both ways between the stops.</summary>
    NewLine,
}

/// <summary>One thing that is different from the real city. A list of them is all that a person changes.</summary>
/// <param name="Text">What the change is, in a few words for the person.</param>
/// <param name="Lines">The lines it is about, as indexes in the city. Empty for a new line.</param>
/// <param name="Stops">The stops it is about, as indexes in the city. A new line calls at them in this order.</param>
public sealed record Change(ChangeKind Kind, string Text, int[] Lines, int[] Stops, int Minutes = 0, string Mode = "", string Name = "");

/// <summary>Turns names into changes, and refuses the ones that can't be made.</summary>
public static class Changes
{
    public const int Most = 12;
    public const int MostStops = 40;

    /// <summary>How fast each kind of vehicle runs between stops in metres a second, and how many seconds a stop takes.</summary>
    public static readonly IReadOnlyDictionary<string, (double Speed, int Stop)> Vehicles = new Dictionary<string, (double, int)>
    {
        ["bus"] = (8, 20),
        ["tram"] = (8, 25),
        ["lightrail"] = (11, 25),
        ["metro"] = (17, 30),
        ["train"] = (22, 40),
        ["ferry"] = (6, 90),
    };

    public static Change Close(City city, string[] lines, string text) => new(ChangeKind.Close, text, LinesNamed(city, lines), []);

    public static Change Skip(City city, string stop, string text) => new(ChangeKind.Skip, text, [], StopsNamed(city, stop));

    public static Change Every(City city, string[] lines, int minutes, string text)
    {
        CheckMinutes(minutes);
        return new Change(ChangeKind.Every, text, LinesNamed(city, lines), [], minutes);
    }

    public static Change NewLine(City city, string name, string mode, string[] stops, int minutes, string text)
    {
        CheckMinutes(minutes);

        if (!Vehicles.ContainsKey(mode))
        {
            throw new CityException($"There is no vehicle {mode}. Use one of {string.Join(", ", Vehicles.Keys)}.");
        }

        if (stops.Length is < 2 or > MostStops)
        {
            throw new CityException($"A line has from 2 to {MostStops} stops.");
        }

        // Several places can share a name, so each stop is the one that follows the line best
        var candidates = stops.Select(s => StopsNamed(city, s)).ToList();
        var chosen = new List<int>();

        for (var i = 0; i < candidates.Count; i++)
        {
            var from = city.Stops[i > 0 ? chosen[^1] : candidates[1][0]];
            chosen.Add(candidates[i].MinBy(s => City.Distance(from.X, from.Y, city.Stops[s].X, city.Stops[s].Y)));
        }

        for (var i = 1; i < chosen.Count; i++)
        {
            if (chosen[i] == chosen[i - 1])
            {
                throw new CityException($"The line stops at {city.Stops[chosen[i]].Name} twice in a row.");
            }
        }

        return new Change(ChangeKind.NewLine, text, [], [.. chosen], minutes, mode, name);
    }

    /// <summary>Lines by their number, or every line of a kind of vehicle.</summary>
    public static int[] LinesNamed(City city, string[] names)
    {
        var found = new HashSet<int>();

        foreach (var name in names.Select(n => n.Trim()))
        {
            var some = Enumerable.Range(0, city.Lines.Count).Where(i => Same(city.Lines[i].Short, name) || Same(city.Lines[i].Mode, name)).ToList();

            if (some.Count == 0)
            {
                throw new CityException($"There is no line {name}. Look for it with find_lines.");
            }

            found.UnionWith(some);
        }

        return found.Count > 0 ? [.. found.Order()] : throw new CityException("Name at least one line.");
    }

    public static int[] StopsNamed(City city, string name)
    {
        var found = Enumerable.Range(0, city.Stops.Count).Where(i => Same(city.Stops[i].Name, name.Trim())).ToArray();
        return found.Length > 0 ? found : throw new CityException($"There is no stop {name}. Look for it with find_stops.");
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static void CheckMinutes(int minutes)
    {
        if (minutes is < 1 or > 120)
        {
            throw new CityException("A line runs every 1 to 120 minutes.");
        }
    }
}

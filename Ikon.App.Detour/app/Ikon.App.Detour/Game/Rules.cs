/// <summary>The rules of a hunt. Nothing here knows about screens, voices or AI.</summary>
public static partial class Rules
{
    public const int Clues = 5;
    public const int FewestClues = 3;
    public const int MostHelp = 3;
    public const int HelpCosts = 15;
    public const int LongestName = 14;
    public const int LongestWish = 200;
    public const int KeptHunts = 12;
    public const int KeptDays = 90;

    // Close enough for a minute of riding, and far enough to be a ride
    private const float ShortestLeg = 220;
    private const float LongestLeg = 1500;
    private const float LongestFirstLeg = 1300;
    private const int LongestRiddle = 220;
    private const int LongestHint = 140;
    private const int LongestTitle = 40;

    // Faster than the browser lets anybody ride, so that a late message is not taken for cheating
    private const float TopSpeed = 24;
    private const float Slack = 15;

    private static readonly float[] Areas = [190, 105, 55, 0];

    /// <summary>The places near enough to be a clue of a hunt that starts here, nearest first.</summary>
    public static List<Place> Candidates(City city, Spot start, int most) =>
        [.. city.Places.Where(p => City.Ride(start, p) <= LongestFirstLeg + LongestLeg).OrderBy(p => City.Ride(start, p)).Take(most)];

    /// <summary>
    /// Puts clues that were written for places into an order that is good to ride, and drops the ones that break a rule:
    /// an unknown or repeated place, a riddle that gives the place away, or a place that is too near or too far.
    /// </summary>
    /// <returns>Null when too few are left for a hunt.</returns>
    public static Hunt? Arrange(City city, string id, string title, Spot start, float heading, IEnumerable<Clue> written)
    {
        var left = written
            .Select(c => new Clue(c.PlaceId.Trim(), Clean(c.Riddle, LongestRiddle), Clean(c.Hint, LongestHint)))
            .Where(c => city.Find(c.PlaceId) is { } place && WhyNotClue(place, c) == null)
            .DistinctBy(c => c.PlaceId)
            .ToDictionary(c => city.Find(c.PlaceId)!);
        var route = new List<Clue>();
        Place? at = null;

        while (route.Count < Clues)
        {
            var next = left.Keys
                .Select(place => (Place: place, Ride: at == null ? City.Ride(start, place) : city.Ride(at, place)))
                .Where(p => p.Ride >= ShortestLeg && p.Ride <= (at == null ? LongestFirstLeg : LongestLeg))
                .OrderBy(p => p.Ride)
                .Select(p => p.Place)
                .FirstOrDefault();

            if (next == null)
            {
                break;
            }

            route.Add(left[next]);
            left.Remove(next);
            at = next;
        }

        return route.Count < FewestClues ? null : new Hunt(id, Clean(title, LongestTitle) is { Length: > 0 } name ? name : "A new hunt", start, heading, route);
    }

    /// <summary>Why a clue can't be used, or null when it can.</summary>
    public static string? WhyNotClue(Place place, Clue clue)
    {
        if (clue.Riddle.Length == 0 || clue.Hint.Length == 0)
        {
            return "It has no words";
        }

        var words = $"{clue.Riddle} {clue.Hint}";

        if (GivesAway(place, words))
        {
            return "It names the place";
        }

        // Nobody gave the writer a year, so it would be made up
        return Year().IsMatch(words) ? "It states a year" : null;
    }

    /// <summary>Whether a text says the place's name, or the part of it that tells which place it is.</summary>
    public static bool GivesAway(Place place, string words) => NameWords(place).Any(word => words.Contains(word, StringComparison.OrdinalIgnoreCase));

    // A place such as "Senate Square" may be called a square, but not the Senate's
    private static readonly HashSet<string> Common =
    [
        "the", "old", "new", "park", "square", "church", "cathedral", "museum", "library", "harbour", "market", "hall", "house", "station", "railway", "central",
        "theatre", "national", "music", "centre", "bridge", "long", "garden", "wheel", "pier", "statue", "three", "washing", "peace", "bear", "elk", "fishing", "design", "carpet", "john",
    ];

    private static IEnumerable<string> NameWords(Place place)
    {
        var name = place.Name.StartsWith("The ", StringComparison.Ordinal) ? place.Name[4..] : place.Name;
        var telling = Word().Matches(name).Select(m => m.Value).Where(w => w.Length > 3 && !Common.Contains(w.ToLowerInvariant()));
        return telling.Append(name);
    }

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\b1[0-9]{3}\b|\b20[0-9]{2}\b")]
    private static partial Regex Year();

    /// <summary>One line of plain text, at most this long.</summary>
    public static string Clean(string? text, int longest)
    {
        var line = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        line = new string([.. line.Where(c => !char.IsControl(c))]);

        if (line.Length <= longest)
        {
            return line;
        }

        var cut = line.LastIndexOf(' ', longest);
        return line[..(cut > longest / 2 ? cut : longest)].TrimEnd();
    }

    /// <summary>Whether a rider can have come this far since the last time. The seconds they were silent count as riding.</summary>
    public static bool CouldRide(Spot from, Spot to, double seconds) => from.To(to) <= TopSpeed * Math.Max(0, seconds) + Slack;

    /// <summary>The run after a rider has got somewhere.</summary>
    public static Run Arrive(City city, Run run, int rider, Spot at, DateTimeOffset now)
    {
        if (run.Began is not { } began || run.Clue is not { } clue || city.Find(clue.PlaceId) is not { } place || at.To(new Spot(place.X, place.Y)) > place.Reach)
        {
            return run;
        }

        var seconds = (now - began).TotalSeconds;
        run = run with { Found = run.Found.Add(new Found(place.Id, rider, seconds)), Help = 0 };
        return run.IsDone ? run with { Seconds = seconds + run.Helps * HelpCosts } : run;
    }

    public static string? WhyNotHelp(Run run) =>
        run.IsDone ? "The hunt is over" :
        run.Help >= MostHelp ? "The place is shown on the map" : null;

    public static Run Help(Run run) => WhyNotHelp(run) != null ? run : run with { Help = run.Help + 1, Helps = run.Helps + 1 };

    /// <summary>Where to look for the place of the clue the riders are on. It is always inside, but never in the middle until it is shown.</summary>
    public static SearchArea? AreaOf(City city, Run run)
    {
        if (run.Clue is not { } clue || city.Find(clue.PlaceId) is not { } place)
        {
            return null;
        }

        var radius = Areas[run.Help];

        if (radius == 0)
        {
            return new SearchArea(place.X, place.Y, place.Reach, true);
        }

        // The same for everybody who rides this hunt, and it can't be worked out from one clue to the next
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{run.Hunt.Id}:{run.Found.Count}"));
        var turn = hash[0] / 256f * MathF.Tau;
        var away = radius * (0.35f + hash[1] / 256f * 0.35f);
        return new SearchArea(place.X + MathF.Sin(turn) * away, place.Y + MathF.Cos(turn) * away, radius, false);
    }

    private static readonly string[] Winds = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    /// <summary>For the guide: how far it is, and which way, as somebody on a bicycle would say it.</summary>
    public static string WayTo(Spot from, Place place)
    {
        var turn = MathF.Atan2(place.X - from.X, place.Y - from.Y);
        var wind = Winds[(int)MathF.Round((turn + MathF.Tau) / (MathF.Tau / 8)) % 8];
        return $"about {Math.Max(50, (int)MathF.Round(from.To(new Spot(place.X, place.Y)) / 50) * 50)} metres to the {wind}";
    }

    public static string Clock(double seconds)
    {
        var whole = (int)Math.Round(seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    /// <summary>The room's hunts with this one first. A hunt that was ridden before keeps its better time.</summary>
    /// <param name="today">As <see cref="DateOnly.DayNumber"/>.</param>
    public static ImmutableList<Ridden> Remember(ImmutableList<Ridden> hunts, Run run, int today)
    {
        if (run.Seconds is not { } seconds)
        {
            return hunts;
        }

        var before = hunts.Find(h => h.Hunt.Id == run.Hunt.Id);
        var best = Math.Min(seconds, before?.Best ?? seconds);
        return [new Ridden(run.Hunt, best, today), .. hunts.Where(h => h.Hunt.Id != run.Hunt.Id).Take(KeptHunts - 1)];
    }

    /// <summary>The room's hunts without those that nobody has ridden for 90 days. One that was kept before the day was written down counts from today.</summary>
    public static ImmutableList<Ridden> Fresh(ImmutableList<Ridden> hunts, int today) =>
        hunts.Any(h => h.RiddenOn == 0 || today - h.RiddenOn > KeptDays) ? [.. hunts.Where(h => h.RiddenOn == 0 || today - h.RiddenOn <= KeptDays).Select(h => h.RiddenOn == 0 ? h with { RiddenOn = today } : h)] : hunts;

    /// <summary>The shared hunts that nobody has opened for 90 days.</summary>
    /// <param name="files">Every shared hunt, with the time it was last written. Opening one writes it again.</param>
    public static IEnumerable<string> Old(IEnumerable<(string Path, DateTimeOffset WrittenAt)> files, DateTimeOffset now) =>
        files.Where(f => (now - f.WrittenAt).TotalDays > KeptDays).Select(f => f.Path);

    /// <summary>The name that others see: the colour until the person's own name has passed its check.</summary>
    public static string NameFor(string? name, bool isChecked, string color) => isChecked && name is { Length: > 0 } ? name : color;

    /// <summary>Whether everybody may read or hear something, from the scores (0 to 1) of a safety model. A ghost story may be a little spooky, so violence has a looser limit than the rest.</summary>
    public static bool IsForAllAges(IEnumerable<(string Kind, double Score)> scores) =>
        scores.All(s => s.Score < (s.Kind.StartsWith("violence", StringComparison.OrdinalIgnoreCase) && !s.Kind.Contains("graphic", StringComparison.OrdinalIgnoreCase) ? 0.6 : 0.35));
}

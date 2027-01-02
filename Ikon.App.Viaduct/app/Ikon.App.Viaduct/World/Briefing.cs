/// <summary>The site and a line in words and letters, for the engineer.</summary>
public static class Briefing
{
    private const double West = 1000, East = 3900, South = 700, North = 5500;

    public static string Task(Site site) => $"""
        You are a railway engineer planning an elevated metro line through real Helsinki. The line starts at Kalasatama,
        ({Plan.Start.X:0},{Plan.Start.Y:0}), and ends at Viikin tiedepuisto, ({Plan.End.X:0},{Plan.End.Y:0}). Both ends are fixed.
        Coordinates are metres: x to the east, y to the north.

        You decide only where the line bends: up to {Plan.MostBends} bends, in order from the start. The rest is worked out for you:
        the widest curve that fits at each bend, the piers, the height and the stations. Stations go on straights of at least
        {Rules.PlatformLength:0} m beside a street, at least {Rules.StationsApart:0} m apart, where they reach the most homes.

        A line can be built when it has no problems left:
        - It runs through no building. Nothing may be taken down.
        - No pier stands on a street, a track, a building, in the protected bird bay or river, or in a reserve. A span reaches 38 m cheaply, 95 m at
          half as much again and 220 m at four times the price, so cross streets and the bay where they are narrow.
        - Every curve has a radius of {Rules.TightestCurve:0} m or more: keep bends gentle and at least 250 m apart.
        - At least {Rules.HomesWanted} homes are within {Rules.Walk:0} m of a station. The densest homes by the line are in Arabianranta.
        - It costs no more than the budget. Short is cheap, a station costs €{Rules.StationCost:0} million, open water adds to each pier.

        Work like this. Look at the map, choose a corridor, and call try_line. After you choose the bends, the computer moves each
        by up to 90 m to slip between buildings, so aim for the right gaps, not for exact metres. Read the problems that are left,
        call look where you cannot see why, and try again: keep the bends
        that work from the best line so far, and change those beside a problem. Stop as soon as a line has no problems and does what
        was asked, and after 8 tries at the latest. People watch the line move while you work: in each note say in a few plain
        words what you are trying, such as "Round the bay to the north". Never use coordinates in notes or in the summary.

        The map, one letter for 50 m, north at the top. # is mostly buildings, o some buildings, . open land, ~ water, b the
        protected bird bay, v the protected river, r a nature reserve. Each row begins with its y, and the top line gives x.
        {Map(site, West, South, East, North, 50)}

        Places: {string.Join(", ", site.Data.Places.Where(p => p.X is > West and < East && p.Y is > South and < North).Select(p => $"{p.Name} ({p.X:0},{p.Y:0})"))}
        """;

    public static string Describe(Viaduct v)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Bends: {string.Join(" ", v.Plan.Bends.Select(b => $"({b.X:0},{b.Y:0})"))}");
        text.AppendLine(CultureInfo.InvariantCulture, $"{v.Track.Length:0} m long, €{v.Cost:0} million of a budget of €{v.Budget:0} million, {v.Homes} homes near a station.");
        text.AppendLine(CultureInfo.InvariantCulture, $"Stations: {string.Join(", ", v.Stations.Select(s => $"{s.Name} ({s.X:0},{s.Y:0})"))}");
        text.AppendLine(v.Problems.Count == 0 ? "No problems: it can be built." : "Problems:");

        foreach (var problem in v.Problems)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- {problem.Text}{(problem.At is { } at ? $", at ({at.X:0},{at.Y:0})" : "")}");
        }

        return text.ToString();
    }

    /// <summary>What stands within 200 m, one letter for 10 m.</summary>
    public static string Look(Site site, double x, double y) => $"One letter for 10 m:\n{Map(site, x - 200, y - 200, x + 200, y + 200, 10)}";

    private static string Map(Site site, double west, double south, double east, double north, double cell)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"      {string.Concat(Enumerable.Range(0, (int)((east - west) / cell / 10)).Select(i => $"{west + i * 10 * cell:0}".PadRight(10)))}");

        for (var y = north - cell / 2; y > south; y -= cell)
        {
            text.Append(CultureInfo.InvariantCulture, $"{y,5:0} ");

            for (var x = west + cell / 2; x < east; x += cell)
            {
                text.Append(Letter(site, x, y, cell));
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    private static char Letter(Site site, double x, double y, double cell)
    {
        var samples = cell > 20 ? 4 : 1;
        var built = 0;

        for (var i = 0; i < samples * samples; i++)
        {
            var sx = x + ((i % samples + 0.5) / samples - 0.5) * cell;
            var sy = y + ((i / samples + 0.5) / samples - 0.5) * cell;
            built += site.BuildingsNear(sx, sy, Rules.DeckHalfWidth).Any() ? 1 : 0;
        }

        return built > samples * samples * 0.5 ? '#'
            : built > samples * samples * 0.12 ? 'o'
            : site.ProtectedAt(x, y) is { } area ? area.IsBirdBay ? 'b' : area.Kind == "natura" ? 'v' : 'r'
            : site.InWater(x, y) ? '~' : '.';
    }
}

/// <summary>What the learner is asked to make true by moving the drawing. The app checks it with arithmetic, and no AI is asked.</summary>
/// <param name="Solution">Numbers that make it true.</param>
public sealed record Goal(string Test, IReadOnlyDictionary<string, double> Solution)
{
    // Of everything a value can be on this drawing. A hand can't place an arrow more exactly
    private const double CloseEnough = 0.012;
    private const int MostTries = 60_000;

    /// <exception cref="FormatException">The goal is no use on this drawing. The message tells the AI why.</exception>
    public static Goal Of(string test, Scene scene)
    {
        var goal = new Goal(test, new Dictionary<string, double>());
        var ways = goal.Ways(scene);

        if (IsTrue(ways, scene.Work(scene.Start)))
        {
            throw new FormatException($"\"{test}\" is true before the learner has done anything");
        }

        return Solve(scene, ways) is { } solution ? goal with { Solution = solution } : throw new FormatException($"\"{test}\" can't be reached with the numbers the learner can move");
    }

    public bool IsReached(Scene scene, IReadOnlyDictionary<string, double> knobs) => IsTrue(Ways(scene), scene.Work(knobs));

    private static bool IsTrue(List<List<Condition>> ways, IReadOnlyDictionary<string, double> all) => ways.Any(way => way.All(c => c.IsTrue(all)));

    private sealed record Condition(Formula Difference, string Sign, double Slack)
    {
        public bool IsTrue(IReadOnlyDictionary<string, double> all)
        {
            var d = Difference.Value(all);
            return Sign switch
            {
                "==" => Math.Abs(d) <= Slack,
                "<" => d < 0,
                ">" => d > 0,
                "<=" => d <= Slack,
                _ => d >= -Slack,
            };
        }
    }

    /// <summary>What has to be true together. A goal with "or" has several ways to reach it.</summary>
    private List<List<Condition>> Ways(Scene scene) => [.. Regex.Split(Test, @"\bor\b|\|\|").Select(way => Conditions(way, scene))];

    private static List<Condition> Conditions(string way, Scene scene)
    {
        var conditions = new List<Condition>();

        foreach (var part in Regex.Split(way, @"\band\b|&&").Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            var sides = Regex.Match(part, "^(.+?)(==|<=|>=|<|>)(.+)$");

            if (!sides.Success)
            {
                throw new FormatException($"A goal is a comparison such as tilt == 0, not \"{part}\"");
            }

            var difference = new Formula([.. Formula.Parse(sides.Groups[1].Value).Tokens, .. Formula.Parse(sides.Groups[3].Value).Tokens, "-"]);

            if (difference.Names.Contains("t"))
            {
                throw new FormatException("A goal can't depend on time");
            }

            conditions.Add(new Condition(difference, sides.Groups[2].Value, Spread(scene, difference) * CloseEnough));
        }

        return conditions.Count > 0 ? conditions : throw new FormatException("The goal is empty");
    }

    /// <summary>How far apart the values of a formula can be when each knob moves alone.</summary>
    private static double Spread(Scene scene, Formula formula)
    {
        var values = scene.Free.SelectMany(k => new[] { k.Min, k.Max }.Select(v => formula.Value(scene.Work(new Dictionary<string, double>(scene.Start) { [k.Name] = v })))).Where(double.IsFinite).ToList();
        return values.Count > 0 ? values.Max() - values.Min() : 0;
    }

    /// <summary>Finds the numbers that make it true with the smallest move from where the drawing is.</summary>
    private static Dictionary<string, double>? Solve(Scene scene, List<List<Condition>> ways)
    {
        var free = scene.Free.ToList();
        var pairs = from a in free from b in free where string.CompareOrdinal(a.Name, b.Name) < 0 select new[] { a, b };
        double Move(Dictionary<string, double> numbers) => free.Sum(k => Math.Abs(numbers[k.Name] - k.Value) / (k.Max - k.Min));

        // One knob alone is the easiest answer to find for the learner too
        return Nearest(free.Select(k => new[] { k })) ?? Nearest(pairs);

        Dictionary<string, double>? Nearest(IEnumerable<Knob[]> moves) =>
            moves.SelectMany(moved => Settings(scene.Start, moved)).Take(MostTries).Where(numbers => IsTrue(ways, scene.Work(numbers))).MinBy(Move);
    }

    private static IEnumerable<Dictionary<string, double>> Settings(Dictionary<string, double> start, Knob[] moved)
    {
        IEnumerable<Dictionary<string, double>> settings = [start];

        foreach (var knob in moved)
        {
            var values = Enumerable.Range(0, (int)Math.Min(1000, Math.Floor(((knob.Max - knob.Min) / knob.Step) + 1.5))).Select(i => knob.Snap(knob.Min + (i * knob.Step)));
            settings = settings.SelectMany(s => values.Select(v => new Dictionary<string, double>(s) { [knob.Name] = v }));
        }

        return settings;
    }
}

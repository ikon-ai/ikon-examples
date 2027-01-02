/// <summary>One thing that speaks for or against a person having a shift.</summary>
/// <param name="Points">What the plan pays for it (above zero) or saves by it (below). Zero for a plain fact.</param>
/// <param name="WishId">The wish it is about, so that the page shows it only to those who may read that wish.</param>
/// <param name="Rule">The rule that forbids it, when it is one.</param>
public sealed record Reason(string Text, double Points, string? WishId, Rule? Rule = null);

/// <summary>Somebody else who could have had the shift.</summary>
/// <param name="Points">How many points worse the plan would be with them. Meaningless when they are not allowed.</param>
/// <param name="Why">The biggest things that make it worse, or the rule that forbids it.</param>
public sealed record Choice(int Person, bool IsAllowed, double Points, IReadOnlyList<Reason> Why);

/// <summary>The answer to "why me?" for one cell.</summary>
public sealed record Why(IReadOnlyList<Reason> Reasons, IReadOnlyList<Choice> Others);

/// <summary>What a change to the plan would do.</summary>
/// <param name="Rows">The plan after it.</param>
/// <param name="Broken">Rules that hold now and would not, and rules that are broken now and would be broken by more.</param>
/// <param name="Mended">Rules that are broken now and would hold, or be broken by less.</param>
/// <param name="Left">How many rules the whole plan would break after it. Only at 0 does every rule hold: a change that breaks nothing new can leave a plan that breaks rules.</param>
public sealed record Moved(sbyte[][] Rows, IReadOnlyList<Break> Broken, IReadOnlyList<Break> Mended, double Points, int Left);

/// <summary>Answers about one cell of a plan: why this person, who else, and what moving it would break. All of it is worked out from the plan with the same rules the solver used.</summary>
public static class Explain
{
    public static Why Cell(Model model, sbyte[][] rows, int p, int d)
    {
        int k = rows[p][d];

        if (k < 0)
        {
            return new Why([], []);
        }

        var team = model.Team;
        var reasons = new List<Reason>();
        var on = Enumerable.Range(0, model.People).Where(q => rows[q][d] == k).ToList();
        reasons.Add(new Reason(string.Create(CultureInfo.InvariantCulture, $"The {Words.Of((Shift)k)} on {Words.Day(team, d)} needs {Words.Count(model.Need[d][k], "person", "people")}"), 0, null));

        for (var s = 0; s < model.Skills.Length; s++)
        {
            if (model.Has[p][s] && on.Count(q => model.Has[q][s]) <= Math.Min(model.SkillNeed[s], model.Need[d][k]))
            {
                reasons.Add(new Reason($"It needs somebody who can {model.Skills[s].ToLowerInvariant()}, and {team.People[p].Name} is the one on it", 0, null));
            }
        }

        // What this one cell costs and saves: the person's points with it, against their points without it
        var without = Model.Copy(rows);
        without[p][d] = Model.Off;
        reasons.AddRange(Compare(model, rows, without, [p]).Where(r => Math.Abs(r.Points) >= 0.5).OrderBy(r => r.Points));

        var others = new List<Choice>();

        for (var q = 0; q < model.People; q++)
        {
            if (q == p || rows[q][d] >= 0)
            {
                continue;
            }

            var moved = Move(model, rows, p, d, q, d, 0)!;

            if (moved.Broken.Count > 0)
            {
                others.Add(new Choice(q, false, 0, [.. moved.Broken.OrderBy(b => b.Person != q).Take(1).Select(b => new Reason(b.Short, 0, b.WishId, b.Rule))]));
            }
            else
            {
                others.Add(new Choice(q, true, moved.Points, [.. Compare(model, moved.Rows, rows, [p, q]).Where(r => r.Points >= 0.5).OrderByDescending(r => r.Points).Take(2)]));
            }
        }

        return new Why(reasons, [.. others.OrderBy(c => !c.IsAllowed).ThenBy(c => c.Points).ThenBy(c => c.Person)]);
    }

    /// <summary>Moves the shift in one cell to another cell. Onto an empty cell it moves; onto a cell with a shift, the two change places.</summary>
    /// <param name="standing">How many rules the whole plan breaks now.</param>
    /// <returns>Null when there is nothing to move, or nothing would change.</returns>
    public static Moved? Move(Model model, sbyte[][] rows, int p, int d, int q, int d2, int standing)
    {
        var (mine, theirs) = (rows[p][d], rows[q][d2]);

        if (mine < 0 || (p == q && d == d2) || mine == theirs)
        {
            return null;
        }

        var after = Model.Copy(rows);
        after[p][d] = theirs;
        after[q][d2] = mine;
        return Judge(model, rows, after, [p, q], [(d, mine), (d, theirs), (d2, mine), (d2, theirs)], standing);
    }

    /// <summary>Two people trade shifts: each works the other's. Cover stays as it is, so only the rules about the two people can break.</summary>
    /// <param name="standing">How many rules the whole plan breaks now.</param>
    /// <returns>Null when one of them already works on the other's day.</returns>
    public static Moved? Trade(Model model, sbyte[][] rows, int p, int d, int q, int d2, int standing)
    {
        var (mine, theirs) = (rows[p][d], rows[q][d2]);

        if (p == q || mine < 0 || theirs < 0 || (d == d2 && mine == theirs) || (d != d2 && (rows[p][d2] >= 0 || rows[q][d] >= 0)))
        {
            return null;
        }

        var after = Model.Copy(rows);
        (after[p][d], after[q][d2]) = (Model.Off, Model.Off);
        (after[p][d2], after[q][d]) = (theirs, mine);
        return Judge(model, rows, after, [p, q], [(d, mine), (d2, theirs)], standing);
    }

    /// <summary>Every shift of somebody else that a person could trade one of their own for without breaking a rule that holds now, or breaking a broken one more. The trade that leaves the plan best comes first.</summary>
    /// <param name="with">Whom a trade may be asked of, or null for anybody.</param>
    public static List<(int Person, int Day, double Points)> Trades(Model model, sbyte[][] rows, int p, int d, Func<int, bool>? with = null)
    {
        var trades = new List<(int Person, int Day, double Points)>();

        for (var q = 0; q < model.People; q++)
        {
            for (var d2 = 0; d2 < model.Days && (with == null || with(q)); d2++)
            {
                if (Trade(model, rows, p, d, q, d2, 0) is { Broken.Count: 0 } trade)
                {
                    trades.Add((q, d2, trade.Points));
                }
            }
        }

        return [.. trades.OrderBy(t => t.Points).ThenBy(t => t.Person).ThenBy(t => t.Day)];
    }

    private static Moved Judge(Model model, sbyte[][] rows, sbyte[][] after, int[] people, (int Day, int Shift)[] shifts, int standing)
    {
        // Only the rules about these people and these shifts can have changed, so only they are checked, before and after
        var was = model.CheckAround(rows, people, shifts);
        var now = model.CheckAround(after, people, shifts);
        var wasSize = was.GroupBy(b => b.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(b => b.Size), StringComparer.Ordinal);
        var nowSize = now.GroupBy(b => b.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(b => b.Size), StringComparer.Ordinal);
        var touched = people.Concat(people.SelectMany(x => model.Linked[x])).Distinct().ToList();
        var points = touched.Sum(x => model.PersonCost(x, after[x], after) - model.PersonCost(x, rows[x], rows));
        return new Moved(after,
            [.. now.Where(b => !wasSize.TryGetValue(b.Key, out var size) || b.Size > size + 1e-9)],
            [.. was.Where(b => !nowSize.TryGetValue(b.Key, out var size) || size < b.Size - 1e-9)],
            points, standing - was.Count + now.Count);
    }

    /// <summary>What one plan pays more or less than another, thing by thing, for some people and those whose wishes name them.</summary>
    /// <returns>Each difference, above zero where the first plan pays more.</returns>
    private static List<Reason> Compare(Model model, sbyte[][] first, sbyte[][] second, int[] people)
    {
        var (a, b) = (new List<Term>(), new List<Term>());

        foreach (var x in people.Concat(people.SelectMany(x => model.Linked[x])).Distinct().Order())
        {
            model.PersonCost(x, first[x], first, a);
            model.PersonCost(x, second[x], second, b);
        }

        var reasons = new List<Reason>();

        foreach (var key in a.Concat(b).Select(t => t.Key).Distinct(StringComparer.Ordinal))
        {
            var (inFirst, inSecond) = (a.FirstOrDefault(t => t.Key == key), b.FirstOrDefault(t => t.Key == key));
            var points = (inFirst?.Points ?? 0) - (inSecond?.Points ?? 0);

            if (Math.Abs(points) > 1e-9)
            {
                reasons.Add(new Reason((inFirst ?? inSecond)!.Text, points, (inFirst ?? inSecond)!.WishId));
            }
        }

        return reasons;
    }
}

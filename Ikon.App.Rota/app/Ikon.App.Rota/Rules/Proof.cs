/// <summary>One change that makes a complete plan possible. It was tried before it is offered: the solver made a plan with it that keeps every rule.</summary>
/// <param name="WishId">The must that becomes a preference.</param>
/// <param name="Points">What the plan made with it pays. The fix with the fewest points comes first.</param>
public sealed record Fix(string WishId, string Text, double Points);

/// <summary>Rules that cannot hold together.</summary>
/// <param name="IsProven">True when no plan can exist, shown by counting: there are fewer people who may work than places. False when the solver found no complete plan in its tries, which is not a proof that there is none.</param>
/// <param name="WishIds">Every must that is part of it. Making one of them a wish helps only when it is among <paramref name="Fixes"/>: when the day lacks more than one person, no single one is enough.</param>
/// <param name="Fixes">The single changes that were solved and gave a plan with every rule kept. Empty when none did.</param>
/// <param name="Advice">What else would help, and what it means when there is no fix to press.</param>
/// <param name="Tried">How many musts were tried as a wish.</param>
/// <param name="Candidates">How many musts could have been tried.</param>
public sealed record Conflict(bool IsProven, string Text, IReadOnlyList<string> WishIds, int Day, IReadOnlyList<Fix> Fixes, string Advice, int Tried = 0, int Candidates = 0);

/// <summary>Says when a team's rules cannot hold together, which ones, and which single changes were tried and work.</summary>
public static class Proof
{
    public const int MostFixesTried = 6;

    /// <summary>
    /// Looks for something that no plan can keep, by counting only. A shift somebody must work that another of their musts forbids, or that more people must work than it needs.
    /// A week that needs more shifts than the team's hours allow. A day that needs more different people than the musts leave free: nobody works two shifts a day, so a day needs as many
    /// different people as it has places, and one with each skill for each shift. Every must that is part of it is named.
    /// </summary>
    /// <param name="tries">How many changes the solver tries for each fix it offers. Null for as many as a plan of this size gets.</param>
    /// <param name="before">The plan that a fix would be solved from, so that a fix that is offered gives the plan that was tried.</param>
    /// <param name="within">Milliseconds for all the trials together. 0 tries nothing and offers no fix; without it there is no limit.</param>
    /// <returns>The first such thing, or null. Null is no promise that a plan exists: rest and weekly hours of one person are not counted here.</returns>
    public static Conflict? Impossible(Team team, IReadOnlyList<Wish> wishes, int seed = 1, int? tries = null, sbyte[][]? before = null, IEnumerable<int>? held = null, double within = double.PositiveInfinity)
    {
        var model = new Model(team, wishes);
        Conflict Told(string text, int day, List<Wish> cause, string extra, int gap = 1)
        {
            // When the day lacks two people or more, no single must can be enough, so none is solved for
            var (fixes, tried) = gap > 1 ? ([], 0) : Try(team, model.Wishes, cause, seed, tries, before, held, within);
            var advice = fixes.Count > 0 ? $"Or {extra}."
                : cause.Count == 0 ? $"{char.ToUpperInvariant(extra[0])}{extra[1..]}."
                : gap > 1 ? string.Create(CultureInfo.InvariantCulture, $"No single change is enough: at least {gap} of these must become wishes. Or {extra}.")
                : tried < cause.Count ? string.Create(CultureInfo.InvariantCulture, $"The app made {tried} of these {cause.Count} a wish, one at a time, and none gave a complete plan. Or {extra}.")
                : $"Making any one of these a wish does not give a complete plan: something else stands in the way too. Or {extra}.";
            return new Conflict(true, text, [.. cause.Select(w => w.Id)], day, fixes, advice, tried, cause.Count);
        }

        for (var p = 0; p < model.People; p++)
        {
            foreach (var (wish, d, k) in model.Wants(p))
            {
                if (model.Barred(p, d, k) is { } bar)
                {
                    return Told($"{wish.Say(team)}. {bar.Say(team)}. Both are musts, and both can't hold.", d, [wish, bar], "remove one of them");
                }

                if (model.Wants(p).FirstOrDefault(w => w.Day == d && w.Shift != k).Wish is { } second)
                {
                    return Told($"{wish.Say(team)}. {second.Say(team)}. Nobody works two shifts a day.", d, [wish, second], "remove one of them");
                }
            }
        }

        for (var d = 0; d < model.Days; d++)
        {
            for (var k = 0; k < Model.Kinds; k++)
            {
                var wanting = Enumerable.Range(0, model.People).SelectMany(p => model.Wants(p).Where(w => w.Day == d && w.Shift == k).Select(w => w.Wish)).ToList();

                if (wanting.Count > model.Need[d][k])
                {
                    return Told(string.Create(CultureInfo.InvariantCulture, $"The {Words.Of((Shift)k)} on {Words.Day(team, d)} needs {Words.Count(model.Need[d][k], "person", "people")}, and {wanting.Count} must work it."), d, wanting,
                        "raise the cover of that shift", wanting.Count - model.Need[d][k]);
                }
            }
        }

        for (var week = 0; week * 7 < model.Days; week++)
        {
            var days = Enumerable.Range(week * 7, Math.Min(7, model.Days - week * 7)).ToList();
            var places = days.Sum(d => model.Need[d].Sum());
            var most = Enumerable.Range(0, model.People).Sum(p => Math.Min(days.Count, (int)Math.Floor(model.Cap[p] / Enumerable.Range(0, Model.Kinds).Min(model.PaidHours) + 1e-9)));

            if (most < places)
            {
                return new Conflict(true, string.Create(CultureInfo.InvariantCulture, $"The week of {Words.Day(team, week * 7)} has {places} places to fill, and the team's hours allow {most} shifts."), [], week * 7, [],
                    "Add a person, raise somebody's hours or lower the cover.");
            }
        }

        for (var d = 0; d < model.Days; d++)
        {
            for (var skill = -1; skill < model.Skills.Length; skill++)
            {
                var (seated, places) = Seat(model, d, skill);

                if (seated >= places)
                {
                    continue;
                }

                // A person's musts are part of it when the day could seat more people without them. Somebody with two musts for the day is named with both: either alone changes nothing
                var cause = new List<Wish>();
                var limited = 0;

                for (var p = 0; p < model.People; p++)
                {
                    var theirs = model.Wishes.Where(w => w.IsMust && model.PlaceOf(w.Person) == p && Closes(model, w, d)).ToList();

                    if (theirs.Count > 0 && Seat(new Model(team, [.. model.Wishes.Except(theirs)]), d, skill).Seated > seated)
                    {
                        cause.AddRange(theirs);
                        limited++;
                    }
                }

                var day = Words.Day(team, d);
                var can = skill < 0 ? "" : model.Skills[skill].ToLowerInvariant();
                var have = skill < 0 ? model.People : Enumerable.Range(0, model.People).Count(p => model.Has[p][skill]);
                var text = skill < 0
                    ? string.Create(CultureInfo.InvariantCulture, $"{day} has {places} places to fill, and nobody works two shifts a day. The team has {have} people, and musts limit {limited} of them that day. Only {seated} of the {places} places can be filled.")
                    : string.Create(CultureInfo.InvariantCulture, $"{day} needs {Words.Count(places, "person", "people")} who can {can}, across its shifts. {have} in the team can, and musts limit {limited} of them that day. Only {seated} of the {places} places can be filled.");
                return Told(text, d, cause, skill < 0 ? "add a person" : $"add a person who can {can}", places - seated);
            }
        }

        return null;
    }

    /// <summary>
    /// What to say when the solver left a rule broken and counting shows nothing impossible: a shift short, or a shift somebody must work and does not have.
    /// It tries turning musts into preferences, one at a time: first those that are broken, then those that close the short shifts to somebody, then the rest.
    /// </summary>
    public static Conflict Shortfall(Team team, IReadOnlyList<Wish> wishes, Solved solved, int seed = 1, int? tries = null, sbyte[][]? before = null, IEnumerable<int>? held = null, double within = double.PositiveInfinity)
    {
        var model = new Model(team, wishes);
        var first = solved.Breaks[0];
        var broken = solved.Breaks.Where(b => b.Rule == Rule.Wish).Select(b => model.Wishes.FirstOrDefault(w => w.Id == b.WishId)).OfType<Wish>();
        var closing = solved.Breaks.Where(b => b.Rule is Rule.Cover or Rule.Skill).SelectMany(b => model.Wishes.Where(w => w.IsMust && Closes(model, w, b.Day, b.Shift)));
        List<Wish> candidates = [.. broken.Concat(closing).Concat(model.Wishes.Where(w => w.IsMust)).Distinct()];
        var (fixes, tried) = Try(team, model.Wishes, candidates, seed, tries, before, held, within);
        var more = solved.Breaks.Count > 1 ? $", and {Words.Count(solved.Breaks.Count - 1, "more rule is", "more rules are")} broken" : "";
        var text = string.Create(CultureInfo.InvariantCulture, $"No complete plan in {solved.Tries} tries. {first.Text}{more}. That is not a proof that there is none.");
        var advice = fixes.Count > 0 ? "Or add a person, or lower the cover."
            : candidates.Count == 0 ? "Add a person, or lower the cover."
            : string.Create(CultureInfo.InvariantCulture, $"The app made {tried} of the {Words.Count(candidates.Count, "must", "musts")} a wish, one at a time, and none gave a complete plan. More than one may have to change. Or add a person, or lower the cover.");
        return new Conflict(false, text, [], first.Day, fixes, advice, tried, candidates.Count);
    }

    /// <summary>Whether a must keeps its person from some shift of a day, or from one shift of it.</summary>
    private static bool Closes(Model model, Wish wish, int day, int shift = -1) =>
        Enumerable.Range(0, Model.Kinds).Any(k => (shift < 0 || shift == k) && (wish.Kind == WishKind.WantShift ? model.Team.DayOf(wish.From!.Value) == day && (int)wish.Shift! != k : model.Bars(wish, day, k)));

    /// <summary>
    /// Solves once for each must with that must as a preference, from the plan that taking the fix would be solved from, and keeps the ones that give a plan with every rule kept.
    /// The cheapest plan first. At most <see cref="MostFixesTried"/>, and no more than fit into the time.
    /// </summary>
    /// <returns>The fixes that work, and how many musts were tried.</returns>
    private static (List<Fix> Fixes, int Tried) Try(Team team, IReadOnlyList<Wish> wishes, IReadOnlyList<Wish> candidates, int seed, int? tries, sbyte[][]? before, IEnumerable<int>? held, double within)
    {
        var fixes = new List<Fix>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var tried = 0;
        var cells = held?.ToList();

        foreach (var wish in candidates.Take(MostFixesTried))
        {
            var left = within - clock.Elapsed.TotalMilliseconds;

            if (left <= 0)
            {
                break;
            }

            var softer = wish with { IsMust = false };
            var solved = Solver.Solve(new Model(team, [.. wishes.Select(w => w == wish ? softer : w)], before, cells), seed, tries, left);
            tried++;

            if (solved.IsProven)
            {
                fixes.Add(new Fix(wish.Id, softer.Say(team), solved.Points));
            }
        }

        return ([.. fixes.OrderBy(f => f.Points).ThenBy(f => f.WishId, StringComparer.Ordinal)], tried);
    }

    /// <summary>Seats as many different people as it can on one day's places: a place takes somebody no must keeps from its shift and, where the shift needs a skill, the first places take only people who have it.</summary>
    /// <param name="skill">The skill that is counted, or -1 to count people only.</param>
    /// <returns>How many places got a person, and how many there are. With a skill, only the places that need it are counted.</returns>
    private static (int Seated, int Places) Seat(Model model, int day, int skill)
    {
        var places = new List<(int Shift, bool NeedsSkill)>();

        for (var k = 0; k < Model.Kinds; k++)
        {
            var skilled = skill < 0 ? 0 : Math.Min(model.SkillNeed[skill], model.Need[day][k]);

            for (var i = 0; i < (skill < 0 ? model.Need[day][k] : skilled); i++)
            {
                places.Add((k, i < skilled));
            }
        }

        var holder = new int[places.Count];
        Array.Fill(holder, -1);
        var seated = 0;

        for (var p = 0; p < model.People; p++)
        {
            seated += Place(p, new bool[places.Count]) ? 1 : 0;
        }

        return (seated, places.Count);

        // One step of the textbook matching: the person takes a free place, or one whose holder can move to another
        bool Place(int p, bool[] seen)
        {
            for (var i = 0; i < places.Count; i++)
            {
                if (seen[i] || model.IsClosed(p, day, places[i].Shift) || (places[i].NeedsSkill && !model.Has[p][skill]))
                {
                    continue;
                }

                seen[i] = true;

                if (holder[i] < 0 || Place(holder[i], seen))
                {
                    holder[i] = p;
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>Which rule a plan breaks.</summary>
public enum Rule
{
    /// <summary>A shift has fewer or more people than it needs.</summary>
    Cover,

    /// <summary>A shift lacks somebody with a skill it needs.</summary>
    Skill,

    Rest,
    WeekHours,
    DaysInARow,
    NightsInARow,

    /// <summary>A wish that is a must.</summary>
    Wish,
}

/// <summary>One place where a plan breaks a rule.</summary>
/// <param name="Person">The person's place in the team, or -1 for a rule about a shift.</param>
/// <param name="Short">The rule alone, for saying why somebody could not take a shift they do not have.</param>
/// <param name="WishId">The wish that is broken, when the rule is a wish. Its text names the wish, so it is shown only to those who may read that wish. For a missing skill it is the skill's name, which keeps two skills missing on one shift apart.</param>
/// <param name="Size">By how much the rule is broken: people or skills missing or too many, hours of rest missing, hours over the week, days over a run, times over a wish. A change that makes it larger breaks the rule more.</param>
public sealed record Break(Rule Rule, int Person, int Day, int Shift, string? WishId, string Text, string Short, double Size = 1)
{
    /// <summary>The same for the same broken rule in two plans, whatever its size.</summary>
    public string Key => string.Create(CultureInfo.InvariantCulture, $"{Rule} {Person} {Day} {Shift} {WishId}");
}

/// <summary>One thing a plan pays points for.</summary>
/// <param name="Key">The same for the same thing in two plans, so that two plans can be compared term by term.</param>
/// <param name="WishId">The wish it is about, or null for fairness and for changes.</param>
public sealed record Term(string Key, string Text, double Points, string? WishId);

/// <summary>
/// A team and its wishes, made ready for judging plans quickly. A plan is one row for each person with one cell for each day: -1 for a day off, or the shift.
/// One shift a day is all a cell can hold, so nobody is ever booked twice. Nothing is known of the days before the plan: everybody starts it rested, and weeks are counted from its first day.
/// Everything that says whether a plan is allowed, and what it costs, is in this file:
/// the solver, the check of a finished plan, the check of a drag and the explanations all ask here. Only the count of what a shift is short of is kept a second time, in the solver, for speed.
/// </summary>
public sealed class Model
{
    public const int Kinds = 3;
    public const sbyte Off = -1;

    private const int Night = (int)Shift.Night;

    private readonly double[] _paid = [Labour.PaidHours(Shift.Early), Labour.PaidHours(Shift.Late), Labour.PaidHours(Shift.Night)];
    private readonly Dictionary<string, int> _place = new(StringComparer.Ordinal);
    private readonly Wish?[][] _barred;
    private readonly Wish[][] _rowMusts;
    private readonly (Wish Wish, int Day, sbyte Shift)[][] _wants;
    private readonly HashSet<int>? _held;
    private readonly Wish[][] _soft;
    private readonly (Wish Wish, int Other, bool IsOwner)[][] _apart;
    private readonly (Wish Wish, int Other)[][] _pairSoft;
    private readonly double[] _nightShare;
    private readonly double[] _weekendShare;
    private readonly double[] _shiftShare;

    /// <param name="before">The plan there was, when solving again: a new plan pays for each cell it changes.</param>
    /// <param name="held">The cells of the plan before that the manager placed by hand, as person * days + day. Changing one costs more.</param>
    public Model(Team team, IReadOnlyList<Wish> wishes, sbyte[][]? before = null, IEnumerable<int>? held = null)
    {
        Team = team;
        People = team.People.Count;
        Days = team.Days;
        Before = before is { Length: var rows } && rows == People && before.All(r => r.Length == Days) ? before : null;
        _held = Before == null || held == null ? null : [.. held];

        for (var p = 0; p < People; p++)
        {
            _place[team.People[p].Id] = p;
        }

        // A wish about somebody who has left the team, or one that does not fit the plan's days any more, is not judged
        Wishes = [.. wishes.Where(w => w.WhyNot(team) == null)];
        Need = new int[Days][];

        for (var d = 0; d < Days; d++)
        {
            Need[d] = [team.Need(d, Shift.Early), team.Need(d, Shift.Late), team.Need(d, Shift.Night)];
        }

        Skills = [.. team.Needs.Where(n => n.Count > 0).Select(n => n.Skill).Distinct(StringComparer.Ordinal)];
        SkillNeed = [.. Skills.Select(s => team.Needs.Where(n => n.Skill == s).Max(n => n.Count))];
        Has = [.. team.People.Select(person => Skills.Select(s => person.Skills.Contains(s, StringComparer.Ordinal)).ToArray())];
        Cap = [.. team.People.Select(person => Math.Min(person.WeeklyHours, Labour.MostHoursAWeek))];

        _barred = new Wish?[People][];
        _rowMusts = new Wish[People][];
        _wants = new (Wish, int, sbyte)[People][];
        _soft = new Wish[People][];
        _apart = new (Wish, int, bool)[People][];
        _pairSoft = new (Wish, int)[People][];
        var linked = Enumerable.Range(0, People).Select(_ => new HashSet<int>()).ToArray();
        var apart = Enumerable.Range(0, People).Select(_ => new List<(Wish, int, bool)>()).ToArray();

        for (var p = 0; p < People; p++)
        {
            var mine = Wishes.Where(w => _place[w.Person] == p).ToList();
            _barred[p] = new Wish?[Days * Kinds];

            foreach (var wish in mine.Where(w => w.IsMust))
            {
                for (var d = 0; d < Days; d++)
                {
                    for (var k = 0; k < Kinds; k++)
                    {
                        if (Bars(wish, d, k))
                        {
                            _barred[p][d * Kinds + k] ??= wish;
                        }
                    }
                }
            }

            _rowMusts[p] = [.. mine.Where(w => w.IsMust && w.Kind is WishKind.MaxInARow or WishKind.MaxAWeek)];
            _wants[p] = [.. mine.Where(w => w.IsMust && w.Kind == WishKind.WantShift).Select(w => (w, team.DayOf(w.From!.Value), (sbyte)w.Shift!.Value))];
            _soft[p] = [.. mine.Where(w => !w.IsMust && w.Kind is not (WishKind.NotTogether or WishKind.Together))];
            _pairSoft[p] = [.. mine.Where(w => w.Kind == WishKind.Together || (w.Kind == WishKind.NotTogether && !w.IsMust)).Select(w => (w, _place[w.Other!]))];

            foreach (var wish in mine.Where(w => w.Kind is WishKind.NotTogether or WishKind.Together))
            {
                var other = _place[wish.Other!];

                if (wish.Kind == WishKind.NotTogether && wish.IsMust)
                {
                    apart[p].Add((wish, other, true));
                    apart[other].Add((wish, p, false));
                }
                else
                {
                    // What the wish costs is counted for its owner, and it changes when the other person's row does
                    linked[other].Add(p);
                }
            }
        }

        for (var p = 0; p < People; p++)
        {
            _apart[p] = [.. apart[p]];
        }

        Linked = [.. linked.Select(l => l.Order().ToArray())];

        // A fair share follows the contract: somebody on 30 hours gets three quarters of the nights of somebody on 40. Whoever must not work nights gets none, and the others share them
        var seats = Enumerable.Range(0, Days).Sum(d => Need[d].Sum());
        var nights = Enumerable.Range(0, Days).Sum(d => Need[d][Night]);
        var weekends = Enumerable.Range(0, Days).Where(team.IsWeekend).Sum(d => Need[d].Sum());
        var canNight = Enumerable.Range(0, People).Select(p => Enumerable.Range(0, Days).Any(d => _barred[p][d * Kinds + Night] == null)).ToArray();
        var canWeekend = Enumerable.Range(0, People).Select(p => Enumerable.Range(0, Days).Any(d => team.IsWeekend(d) && Enumerable.Range(0, Kinds).Any(k => _barred[p][d * Kinds + k] == null))).ToArray();
        _shiftShare = Share(seats, _ => true);
        _nightShare = Share(nights, p => canNight[p]);
        _weekendShare = Share(weekends, p => canWeekend[p]);
    }

    public Team Team { get; }

    /// <summary>The wishes that are judged.</summary>
    public IReadOnlyList<Wish> Wishes { get; }

    public int People { get; }

    public int Days { get; }

    /// <summary>How many people a shift needs, by day and kind.</summary>
    public int[][] Need { get; }

    /// <summary>The skills that shifts need.</summary>
    public string[] Skills { get; }

    /// <summary>How many people with each skill a shift needs.</summary>
    public int[] SkillNeed { get; }

    /// <summary>Who has which of <see cref="Skills"/>.</summary>
    public bool[][] Has { get; }

    /// <summary>The most paid hours a week for each person: their contract, and never more than <see cref="Labour.MostHoursAWeek"/>.</summary>
    public double[] Cap { get; }

    /// <summary>For each person, the others whose points change when this person's row does.</summary>
    public int[][] Linked { get; }

    public sbyte[][]? Before { get; }

    public int PlaceOf(string personId) => _place.GetValueOrDefault(personId, -1);

    /// <summary>The must that keeps a person from a shift whatever else the plan holds, or null.</summary>
    public Wish? Barred(int person, int day, int shift) => _barred[person][day * Kinds + shift];

    /// <summary>The shifts a person must work, as musts ask: each a day and a kind.</summary>
    public IReadOnlyList<(Wish Wish, int Day, sbyte Shift)> Wants(int person) => _wants[person];

    /// <summary>Whether a person can't take a shift whatever else the plan holds: a must bars it, or they must work another kind that day.</summary>
    public bool IsClosed(int person, int day, int shift) => _barred[person][day * Kinds + shift] != null || _wants[person].Any(w => w.Day == day && w.Shift != shift);

    /// <summary>How many of the shifts a person must work their row does not hold. The solver counts each as a missing person: a row cannot keep them until it is filled.</summary>
    public int Wanting(int person, sbyte[] row)
    {
        var count = 0;

        foreach (var (_, day, shift) in _wants[person])
        {
            count += row[day] == shift ? 0 : 1;
        }

        return count;
    }

    public double PaidHours(int shift) => _paid[shift];

    /// <summary>How many nights, weekend shifts and shifts in all would be a person's fair share.</summary>
    public (double Nights, double Weekends, double Shifts) FairShare(int person) => (_nightShare[person], _weekendShare[person], _shiftShare[person]);

    public sbyte[][] Empty()
    {
        var rows = new sbyte[People][];

        for (var p = 0; p < People; p++)
        {
            rows[p] = new sbyte[Days];
            Array.Fill(rows[p], Off);
        }

        return rows;
    }

    public static sbyte[][] Copy(sbyte[][] rows) => [.. rows.Select(r => (sbyte[])r.Clone())];

    /// <summary>
    /// Whether a person's row keeps every rule that says what a person may not work: the labour rules and the person's musts. A shift they must work is not among them,
    /// because an empty row would break it: see <see cref="Wanting"/> and <see cref="WantBreaks"/>.
    /// </summary>
    /// <param name="rows">The whole plan, for the musts that keep two people apart.</param>
    /// <param name="into">Gets each rule the row breaks. Without it, the first break ends the check.</param>
    public bool PersonOk(int p, sbyte[] row, sbyte[][] rows, List<Break>? into = null)
    {
        var isOk = true;
        var (last, run, nights, hours) = (-1, 0, 0, 0.0);
        // Where the week's, the run's and the nights' break stands in the list, so that it grows with every further shift
        var (weekAt, runAt, nightsAt) = (-1, -1, -1);
        var name = Team.People[p].Name;

        for (var d = 0; d < Days; d++)
        {
            if (d % 7 == 0)
            {
                (hours, weekAt) = (0, -1);
            }

            int k = row[d];

            if (k < 0)
            {
                (run, nights, runAt, nightsAt) = (0, 0, -1, -1);
                continue;
            }

            if (_barred[p][d * Kinds + k] is { } bar)
            {
                if (into == null)
                {
                    return false;
                }

                isOk = false;
                into.Add(new Break(Rule.Wish, p, d, k, bar.Id, $"{bar.Say(Team)}, and has the {Words.Of((Shift)k)} on {Words.Day(Team, d)}", bar.Say(Team)));
            }

            if (last >= 0 && d - last <= 2 && Labour.RestBetween((Shift)row[last], (Shift)k, d - last) < Labour.RestHours)
            {
                if (into == null)
                {
                    return false;
                }

                isOk = false;
                into.Add(new Break(Rule.Rest, p, d, k, null,
                    $"{name} has {Words.Number(Labour.RestBetween((Shift)row[last], (Shift)k, d - last))} hours of rest before the {Words.Of((Shift)k)} on {Words.Day(Team, d)}. The rule is {Words.Number(Labour.RestHours)}",
                    $"{name} would have {Words.Number(Labour.RestBetween((Shift)row[last], (Shift)k, d - last))} hours of rest before it. The rule is {Words.Number(Labour.RestHours)}",
                    Labour.RestHours - Labour.RestBetween((Shift)row[last], (Shift)k, d - last)));
            }

            last = d;
            var before = hours;
            hours += _paid[k];

            if (hours > Cap[p] + 1e-9 && before <= Cap[p] + 1e-9)
            {
                if (into == null)
                {
                    return false;
                }

                isOk = false;
                weekAt = into.Count;
                into.Add(new Break(Rule.WeekHours, p, d, k, null, $"{name} goes over {Words.Number(Cap[p])} hours in the week of {Words.Day(Team, d - d % 7)} with the {Words.Of((Shift)k)} on {Words.Day(Team, d)}",
                    $"{name} would go over {Words.Number(Cap[p])} paid hours that week", hours - Cap[p]));
            }
            else if (weekAt >= 0)
            {
                into![weekAt] = into[weekAt] with { Size = hours - Cap[p] };
            }

            run++;

            if (run == Labour.MostDaysInARow + 1)
            {
                if (into == null)
                {
                    return false;
                }

                isOk = false;
                runAt = into.Count;
                into.Add(new Break(Rule.DaysInARow, p, d, k, null, $"{name} works more than {Labour.MostDaysInARow} days in a row, from {Words.Day(Team, d - Labour.MostDaysInARow)}", $"{name} would work more than {Labour.MostDaysInARow} days in a row"));
            }
            else if (runAt >= 0)
            {
                into![runAt] = into[runAt] with { Size = run - Labour.MostDaysInARow };
            }

            if (k != Night)
            {
                (nights, nightsAt) = (0, -1);
            }
            else
            {
                nights++;
            }

            if (nights == Labour.MostNightsInARow + 1)
            {
                if (into == null)
                {
                    return false;
                }

                isOk = false;
                nightsAt = into.Count;
                into.Add(new Break(Rule.NightsInARow, p, d, k, null, $"{name} works more than {Labour.MostNightsInARow} nights in a row, from {Words.Day(Team, d - Labour.MostNightsInARow)}", $"{name} would work more than {Labour.MostNightsInARow} nights in a row"));
            }
            else if (nightsAt >= 0)
            {
                into![nightsAt] = into[nightsAt] with { Size = nights - Labour.MostNightsInARow };
            }
        }

        foreach (var wish in _rowMusts[p])
        {
            var at = FirstOver(wish, row);

            if (at >= 0)
            {
                if (into == null)
                {
                    return false;
                }

                isOk = false;
                into.Add(new Break(Rule.Wish, p, at, row[at], wish.Id, $"{wish.Say(Team)}, and has more by {Words.Day(Team, at)}", wish.Say(Team), Over(wish, row)));
            }
        }

        foreach (var (wish, other, isOwner) in _apart[p])
        {
            for (var d = 0; d < Days; d++)
            {
                if (row[d] >= 0 && rows[other][d] == row[d] && (wish.Shift == null || (int)wish.Shift == row[d]))
                {
                    if (into == null)
                    {
                        return false;
                    }

                    isOk = false;

                    // Told once, from the side of the person whose wish it is
                    if (isOwner)
                    {
                        into.Add(new Break(Rule.Wish, p, d, row[d], wish.Id, $"{wish.Say(Team)}, and both have the {Words.Of((Shift)row[d])} on {Words.Day(Team, d)}", wish.Say(Team)));
                    }
                }
            }
        }

        return isOk;
    }

    /// <summary>What a person's row pays in points: the preferences it does not keep, and how far it is from a fair share.</summary>
    /// <param name="into">Gets each thing that is paid for.</param>
    public double PersonCost(int p, sbyte[] row, sbyte[][] rows, List<Term>? into = null)
    {
        var cost = 0.0;
        var (nights, weekends, shifts) = (0, 0, 0);

        for (var d = 0; d < Days; d++)
        {
            if (row[d] < 0)
            {
                continue;
            }

            shifts++;
            nights += row[d] == Night ? 1 : 0;
            weekends += Team.IsWeekend(d) ? 1 : 0;
        }

        foreach (var wish in _soft[p])
        {
            var (count, each) = wish.Kind switch
            {
                WishKind.MaxInARow => (Over(wish, row), Weights.Run),
                WishKind.MaxAWeek => (Over(wish, row), Weights.Week),
                WishKind.WantShift => (row[Team.DayOf(wish.From!.Value)] == (int)wish.Shift! ? 0 : 1, Weights.Want),
                WishKind.DaysOff => (CountBarred(wish, row), Weights.DayOff),
                WishKind.NoWeekday => (CountBarred(wish, row), Weights.Weekday),
                WishKind.NoShift => (CountBarred(wish, row), Weights.NoShift),
                _ => (CountBarred(wish, row), Weights.Prefer),
            };

            if (count > 0)
            {
                cost += count * each;
                into?.Add(new Term($"wish {wish.Id}", $"{wish.Say(Team)}: not kept {(count == 1 ? "once" : Words.Count(count, "time", "times"))}", count * each, wish.Id));
            }
        }

        foreach (var (wish, other) in _pairSoft[p])
        {
            var shared = 0;

            for (var d = 0; d < Days; d++)
            {
                shared += row[d] >= 0 && rows[other][d] == row[d] && (wish.Shift == null || (int)wish.Shift == row[d]) ? 1 : 0;
            }

            if (shared > 0)
            {
                var points = wish.Kind == WishKind.Together ? -shared * Weights.Together : shared * Weights.Apart;
                cost += points;
                into?.Add(new Term($"wish {wish.Id}", $"{wish.Say(Team)}: {Words.Count(shared, "shift", "shifts")} shared", points, wish.Id));
            }
        }

        cost += Unfair(nights, _nightShare[p], Weights.Nights, "nights", "night", p, into);
        cost += Unfair(weekends, _weekendShare[p], Weights.Weekends, "weekend shifts", "weekend", p, into);
        cost += Unfair(shifts, _shiftShare[p], Weights.Shifts, "shifts", "shifts", p, into);

        return cost;
    }

    /// <summary>What a row pays for the cells it changes from the plan before, so that solving again moves as few people as it can. A cell the manager placed by hand costs more. Only the solver counts this: the points on the page are without it.</summary>
    public double ChangeCost(int p, sbyte[] row)
    {
        if (Before is not { } before)
        {
            return 0;
        }

        var cost = 0.0;

        for (var d = 0; d < Days; d++)
        {
            if (row[d] != before[p][d])
            {
                cost += _held != null && _held.Contains(p * Days + d) ? Weights.Held : Weights.Change;
            }
        }

        return cost;
    }

    /// <summary>The shifts a person must work and does not have, as broken rules.</summary>
    public void WantBreaks(int p, sbyte[] row, List<Break> into)
    {
        foreach (var (wish, day, shift) in _wants[p])
        {
            if (row[day] != shift)
            {
                into.Add(new Break(Rule.Wish, p, day, shift, wish.Id, $"{wish.Say(Team)}, and does not have it", wish.Say(Team)));
            }
        }
    }

    /// <summary>Every rule a plan breaks. An empty list is the proof that the plan keeps them all: each shift has the people and the skills it needs, and each person's row keeps the labour rules and every must.</summary>
    public List<Break> Check(sbyte[][] rows)
    {
        var breaks = new List<Break>();

        for (var d = 0; d < Days; d++)
        {
            for (var k = 0; k < Kinds; k++)
            {
                ShiftBreaks(rows, d, k, breaks);
            }
        }

        for (var p = 0; p < People; p++)
        {
            PersonOk(p, rows[p], rows, breaks);
            WantBreaks(p, rows[p], breaks);
        }

        return breaks;
    }

    /// <summary>The rules that some people's rows and some shifts break: what a change to a few cells can have touched.</summary>
    /// <param name="people">Each is checked with the people a must keeps them apart from.</param>
    public List<Break> CheckAround(sbyte[][] rows, IEnumerable<int> people, IEnumerable<(int Day, int Shift)> shifts)
    {
        var breaks = new List<Break>();

        foreach (var (d, k) in shifts.Where(s => s.Shift >= 0).Distinct().Order())
        {
            ShiftBreaks(rows, d, k, breaks);
        }

        foreach (var p in people.SelectMany(p => _apart[p].Select(a => a.Other).Prepend(p)).Distinct().Order())
        {
            PersonOk(p, rows[p], rows, breaks);
            WantBreaks(p, rows[p], breaks);
        }

        return breaks;
    }

    private void ShiftBreaks(sbyte[][] rows, int d, int k, List<Break> into)
    {
        var (count, need) = (0, Need[d][k]);
        Span<int> skilled = stackalloc int[Skills.Length];

        for (var p = 0; p < People; p++)
        {
            if (rows[p][d] != k)
            {
                continue;
            }

            count++;

            for (var s = 0; s < Skills.Length; s++)
            {
                skilled[s] += Has[p][s] ? 1 : 0;
            }
        }

        if (count != need)
        {
            into.Add(new Break(Rule.Cover, -1, d, k, null, string.Create(CultureInfo.InvariantCulture, $"The {Words.Of((Shift)k)} on {Words.Day(Team, d)} has {count} {(count < need ? "of" : "people and needs")} {need}"), "It would have too few people", Math.Abs(count - need)));
        }

        for (var s = 0; s < Skills.Length; s++)
        {
            var needed = Math.Min(SkillNeed[s], need);

            if (skilled[s] < needed)
            {
                into.Add(new Break(Rule.Skill, -1, d, k, Skills[s], string.Create(CultureInfo.InvariantCulture, $"The {Words.Of((Shift)k)} on {Words.Day(Team, d)} has {skilled[s]} of {needed} who can {Skills[s].ToLowerInvariant()}"), $"Nobody on it could {Skills[s].ToLowerInvariant()}", needed - skilled[s]));
            }
        }
    }

    /// <summary>What the whole plan pays, with each thing it pays for.</summary>
    public (double Points, List<Term> Terms) Cost(sbyte[][] rows)
    {
        var terms = new List<Term>();
        var points = 0.0;

        for (var p = 0; p < People; p++)
        {
            points += PersonCost(p, rows[p], rows, terms);
        }

        return (points, terms);
    }

    /// <summary>How many nights, weekend shifts and paid hours a row holds.</summary>
    public (int Nights, int Weekends, int Shifts, double Hours) Tally(sbyte[] row)
    {
        var (nights, weekends, shifts, hours) = (0, 0, 0, 0.0);

        for (var d = 0; d < Days; d++)
        {
            if (row[d] < 0)
            {
                continue;
            }

            shifts++;
            hours += _paid[row[d]];
            nights += row[d] == Night ? 1 : 0;
            weekends += Team.IsWeekend(d) ? 1 : 0;
        }

        return (nights, weekends, shifts, hours);
    }

    private double[] Share(int total, Func<int, bool> takesPart)
    {
        var all = Enumerable.Range(0, People).Where(takesPart).Sum(p => Cap[p]);
        return [.. Enumerable.Range(0, People).Select(p => takesPart(p) && all > 0 ? total * Cap[p] / all : 0)];
    }

    private double Unfair(int count, double share, double weight, string what, string key, int p, List<Term>? into)
    {
        var points = weight * (count - share) * (count - share);

        into?.Add(new Term($"fair {key} {p}", string.Create(CultureInfo.InvariantCulture, $"{Team.People[p].Name}: {count} {what}, fair share {Words.Number(share)}"), points, null));

        return points;
    }

    /// <summary>Whether a wish, taken as a must, keeps its person from a shift whatever else the plan holds.</summary>
    public bool Bars(Wish wish, int day, int shift)
    {
        var date = Team.Date(day);

        return wish.Kind switch
        {
            // The night before a day off would end on its morning
            WishKind.DaysOff => (date >= wish.From && date <= wish.To) || (shift == Night && date.AddDays(1) == wish.From),
            WishKind.NoWeekday => date.DayOfWeek == wish.Weekday && (wish.Shift == null || (int)wish.Shift == shift),
            WishKind.NoShift => (int)wish.Shift! == shift,
            WishKind.PreferShift => (int)wish.Shift! != shift && (wish.Weekday == null || wish.Weekday == date.DayOfWeek),
            _ => false,
        };
    }

    private int CountBarred(Wish wish, sbyte[] row)
    {
        var count = 0;

        for (var d = 0; d < Days; d++)
        {
            count += row[d] >= 0 && Bars(wish, d, row[d]) ? 1 : 0;
        }

        return count;
    }

    /// <returns>The first day on which a row has more than a wish with a number allows. -1 when the row keeps the wish.</returns>
    private int FirstOver(Wish wish, sbyte[] row)
    {
        var count = 0;

        for (var d = 0; d < Days; d++)
        {
            if (wish.Kind == WishKind.MaxAWeek)
            {
                count = d % 7 == 0 ? 0 : count;
                count += row[d] >= 0 ? 1 : 0;
            }
            else
            {
                count = row[d] >= 0 && (wish.Shift == null || (int)wish.Shift == row[d]) ? count + 1 : 0;
            }

            if (count > wish.Count)
            {
                return d;
            }
        }

        return -1;
    }

    /// <returns>By how many shifts or days a row goes over a wish with a number.</returns>
    private int Over(Wish wish, sbyte[] row)
    {
        var (count, over) = (0, 0);

        for (var d = 0; d < Days; d++)
        {
            if (wish.Kind == WishKind.MaxAWeek)
            {
                count = d % 7 == 0 ? 0 : count;
                count += row[d] >= 0 ? 1 : 0;
                over += row[d] >= 0 && count > wish.Count ? 1 : 0;
            }
            else
            {
                count = row[d] >= 0 && (wish.Shift == null || (int)wish.Shift == row[d]) ? count + 1 : 0;
                over += count > wish.Count ? 1 : 0;
            }
        }

        return over;
    }
}

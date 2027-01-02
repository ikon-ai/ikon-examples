/// <summary>Teams and plans for the tests.</summary>
public static class Some
{
    public const string Lead = "Lead";

    public static readonly DateOnly Monday = new(2027, 1, 4);

    /// <summary>A team of people called a, b, c and so on, each on 40 hours, where the first <paramref name="leads"/> can lead.</summary>
    public static Team Team(int people, int days = 14, Cover? cover = null, int leads = 0, int leadsNeeded = 0) => new("Test", Monday, days,
        [.. Enumerable.Range(0, people).Select(i => new Person(((char)('a' + i)).ToString(), ((char)('A' + i)).ToString(), i < leads ? [Lead] : [], 40))],
        cover ?? new Cover(1, 1, 1), cover ?? new Cover(1, 1, 1), leadsNeeded > 0 ? [new SkillNeed(Lead, leadsNeeded)] : []);

    /// <summary>A plan from one line for each person: E, L and N for the shifts and anything else for a day off. A short line is off for the rest.</summary>
    public static sbyte[][] Rows(Model model, params string[] lines)
    {
        var rows = model.Empty();

        for (var p = 0; p < lines.Length; p++)
        {
            for (var d = 0; d < lines[p].Length; d++)
            {
                rows[p][d] = (sbyte)"ELN".IndexOf(lines[p][d], StringComparison.Ordinal);
            }
        }

        return rows;
    }

    public static List<Break> Of(Model model, int person, string line)
    {
        var rows = Rows(model, [.. Enumerable.Range(0, person + 1).Select(i => i == person ? line : "")]);
        var breaks = new List<Break>();
        model.PersonOk(person, rows[person], rows, breaks);
        model.WantBreaks(person, rows[person], breaks);
        return breaks;
    }

    public static Wish Wish(WishKind kind, string person = "a", bool isMust = true, string? other = null, DayOfWeek? weekday = null, Shift? shift = null, int from = -1, int to = -1, int count = 0, string id = "w") =>
        new(id, kind, person, isMust, other, weekday, shift, from < 0 ? null : Monday.AddDays(from), to < 0 ? from < 0 ? null : Monday.AddDays(from) : Monday.AddDays(to), count);

    /// <summary>Enough tries for the example ward's plan, and a fraction of what the app gives it, so that a test that solves it several times stays quick.</summary>
    public const int FewTries = 16_000;

    private static readonly Lazy<(Model Model, Solved Solved)> SolvedWard = new(() =>
    {
        var team = Sample.Ward(Monday);
        var model = new Model(team, Sample.Wishes(team));
        return (model, Solver.Solve(model));
    });

    /// <summary>The example ward with the wishes its plan is solved for, solved once for all tests. Nothing changes its rows.</summary>
    public static (Model Model, Solved Solved) Ward() => SolvedWard.Value;
}

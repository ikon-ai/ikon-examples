/// <summary>
/// The example every visitor meets: an invented hospital ward of fourteen nurses planning two weeks. People wrote it; no model did, and nobody in it is real.
/// It holds one conflict on purpose: four of the six nurses who can take charge asked for the second Saturday off, and three shifts that day each need one of them.
/// </summary>
public static class Sample
{
    public const string Charge = "Take charge";

    /// <summary>The wish that the example's manager turned into a preference to make the second Saturday possible.</summary>
    public const string Softened = "w13";

    /// <summary>Whether an id is one of the invented nurses'. A name typed over one of theirs is a new person: the invented wishes do not pass to them.</summary>
    public static bool IsInvented(string personId) => Ward(default).People.Any(p => p.Id == personId);

    /// <summary>The Monday on or after a day, so that the example's weeks begin as a ward's do.</summary>
    public static DateOnly MondayFrom(DateOnly day) => day.AddDays(((int)DayOfWeek.Monday - (int)day.DayOfWeek + 7) % 7);

    public static Team Ward(DateOnly start) => new("Ward 4B", start, 14,
        [
            new Person("amara", "Amara Okafor", [Charge], 40),
            new Person("ben", "Ben Lindqvist", [], 40),
            new Person("chloe", "Chloe Tanaka", [], 30),
            new Person("daniel", "Daniel Reyes", [Charge], 40),
            new Person("elena", "Elena Petrova", [Charge], 40),
            new Person("farid", "Farid Haddad", [], 40),
            new Person("grace", "Grace Mbeki", [Charge], 40),
            new Person("hannah", "Hannah Weiss", [], 30),
            new Person("imran", "Imran Sheikh", [Charge], 40),
            new Person("julia", "Julia Costa", [], 40),
            new Person("kofi", "Kofi Mensah", [], 30),
            new Person("lena", "Lena Virtanen", [Charge], 40),
            new Person("marcus", "Marcus Dunn", [], 40),
            new Person("nadia", "Nadia Rahman", [], 40),
        ],
        new Cover(4, 3, 2), new Cover(3, 3, 2), [new SkillNeed(Charge, 1)]);

    /// <summary>What a wish's own words were. The page shows them to the manager and to nobody else in the team.</summary>
    public sealed record Asked(Wish Wish, string Words);

    /// <summary>The wishes as the nurses and the ward's manager first gave them. Together they cannot be kept: see <see cref="Softened"/>.</summary>
    public static IReadOnlyList<Asked> AsAsked(Team team)
    {
        var day = team.Date;

        return
        [
            new(new Wish("w1", WishKind.NoWeekday, "ben", true, Weekday: DayOfWeek.Tuesday), "I can't do Tuesdays, I teach an evening class"),
            new(new Wish("w2", WishKind.MaxInARow, "chloe", true, Shift: Shift.Night, Count: 2), "No more than two nights in a row please"),
            new(new Wish("w3", WishKind.NotTogether, "marcus", true, Other: "julia", Shift: Shift.Night), "Marcus and Julia shouldn't do nights together, they are both new"),
            new(new Wish("w4", WishKind.DaysOff, "hannah", true, From: day(10), To: day(10)), $"I need the {Nth(day(10))} off, medical appointment"),
            new(new Wish("w5", WishKind.PreferShift, "farid", false, Shift: Shift.Night), "I like nights best"),
            new(new Wish("w6", WishKind.NoShift, "nadia", true, Shift: Shift.Night), "No nights for me until spring, childcare"),
            new(new Wish("w7", WishKind.Together, "kofi", false, Other: "julia"), "Same shifts as Julia if you can, we share a car"),
            new(new Wish("w8", WishKind.MaxAWeek, "elena", true, Count: 4), "Four shifts a week at most while I study"),
            new(new Wish("w9", WishKind.PreferShift, "imran", false, Shift: Shift.Early), "Earlies suit me"),
            new(new Wish("w10", WishKind.DaysOff, "lena", true, From: day(12), To: day(13)), "Away the second weekend, family wedding"),
            new(new Wish("w11", WishKind.DaysOff, "grace", true, From: day(12), To: day(13)), $"I need the weekend of the {Nth(day(12))} off"),
            new(new Wish("w12", WishKind.DaysOff, "amara", true, From: day(12), To: day(12)), $"Saturday the {Nth(day(12))} off please, moving house"),
            new(new Wish(Softened, WishKind.DaysOff, "daniel", true, From: day(12), To: day(12)), $"Could I have Saturday the {Nth(day(12))} off for the match"),
            new(new Wish("w14", WishKind.WantShift, "daniel", false, From: day(4), Shift: Shift.Night), "Put me on the Friday night of the first week if you can"),
            new(new Wish("w15", WishKind.NoWeekday, "julia", false, Weekday: DayOfWeek.Sunday, Shift: Shift.Early), "I'd rather not do Sunday earlies"),
        ];
    }

    /// <summary>"14th".</summary>
    private static string Nth(DateOnly date) => string.Create(CultureInfo.InvariantCulture, $"{date.Day}{(date.Day is 11 or 12 or 13 ? "th" : (date.Day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" })}");

    /// <summary>The wishes the example's plan is solved for: as asked, with the one the manager softened.</summary>
    public static IReadOnlyList<Wish> Wishes(Team team) => [.. AsAsked(team).Select(a => a.Wish.Id == Softened ? a.Wish with { IsMust = false } : a.Wish)];
}

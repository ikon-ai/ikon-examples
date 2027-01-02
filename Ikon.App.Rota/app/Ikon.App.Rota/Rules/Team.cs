public enum Shift
{
    Early,
    Late,
    Night,
}

/// <param name="Id">Stays the same when the name changes.</param>
/// <param name="Skills">What the person is qualified for, out of the team's skills.</param>
/// <param name="WeeklyHours">The paid hours of their contract.</param>
public sealed record Person(string Id, string Name, string[] Skills, double WeeklyHours);

/// <summary>How many people each shift of a day needs.</summary>
public sealed record Cover(int Early, int Late, int Night)
{
    public int Of(Shift shift) => shift switch
    {
        Shift.Early => Early,
        Shift.Late => Late,
        _ => Night,
    };
}

/// <summary>Every shift needs this many people with the skill.</summary>
public sealed record SkillNeed(string Skill, int Count);

/// <summary>A team and the days it plans: who is in it, and how many people each shift needs.</summary>
/// <param name="Start">The first day of the plan. Weeks are counted from it, seven days each.</param>
public sealed record Team(string Name, DateOnly Start, int Days, IReadOnlyList<Person> People, Cover Weekday, Cover Weekend, IReadOnlyList<SkillNeed> Needs)
{
    public const int MostPeople = 60;
    public const int MostDays = 28;
    public const int LongestName = 40;

    public DateOnly Date(int day) => Start.AddDays(day);

    public bool IsWeekend(int day) => Date(day).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public int Need(int day, Shift shift) => (IsWeekend(day) ? Weekend : Weekday).Of(shift);

    /// <returns>The day's place in the plan, or -1 when the date is outside it.</returns>
    public int DayOf(DateOnly date) => date >= Start && date < Start.AddDays(Days) ? date.DayNumber - Start.DayNumber : -1;
}

/// <summary>Dates and shifts as the pages and the explanations write them, the same on every machine.</summary>
public static class Words
{
    /// <summary>"Tue 14 Jan".</summary>
    public static string Day(DateOnly date) => date.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    public static string Day(Team team, int day) => Day(team.Date(day));

    public static string Of(Shift shift) => shift switch
    {
        Shift.Early => "early",
        Shift.Late => "late",
        _ => "night",
    };

    public static string Plural(Shift shift) => shift switch
    {
        Shift.Early => "earlies",
        Shift.Late => "lates",
        _ => "nights",
    };

    public static string Of(DayOfWeek weekday) => CultureInfo.InvariantCulture.DateTimeFormat.GetDayName(weekday);

    public static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    public static string Count(int count, string one, string many) => string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? one : many)}");
}

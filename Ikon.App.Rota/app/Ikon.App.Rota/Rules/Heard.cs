/// <summary>One rule as a model gave it, in words. Nothing of it is used until <see cref="Heard.ToWish"/> has checked it against the team.</summary>
public sealed record HeardRule(string Kind, string Person, string Other, string Weekday, string Shift, string From, string To, int Count, bool IsMust);

/// <summary>Turns what a model made of somebody's words into a wish, or says why not. The model only picks a kind and fills in its blanks; this decides whether that is a rule the app has.</summary>
public static class Heard
{
    /// <summary>What the model writes for the person who is speaking.</summary>
    public const string Me = "me";

    public const int MostRules = 3;
    public const int LongestWords = 240;

    /// <param name="speaker">The id of the team member who is asking, or null for the manager, who may ask about anybody.</param>
    /// <returns>The wish, or why there is none.</returns>
    public static (Wish? Wish, string? WhyNot) ToWish(HeardRule rule, Team team, string? speaker, string id)
    {
        if (!Enum.TryParse<WishKind>(rule.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind) || int.TryParse(rule.Kind, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            return (null, "This app has no rule for that.");
        }

        var person = Who(rule.Person, team, speaker);

        if (person == null)
        {
            return (null, speaker == null ? "Say who the wish is about, with a name that only one person in the team has." : "The wish has a name that nobody in the team has, or that two people share.");
        }

        var other = string.IsNullOrWhiteSpace(rule.Other) ? null : Who(rule.Other, team, speaker);

        // Somebody who says "don't put me with Jon" and somebody who says "don't put Jon with me" mean the same
        if (speaker != null && person != speaker && other == speaker && kind is WishKind.NotTogether or WishKind.Together)
        {
            (person, other) = (other, person);
        }

        if (speaker != null && person != speaker)
        {
            return (null, "You can only make wishes for yourself. Your manager can make them for other people.");
        }

        // A blank that the kind uses, that the model filled, and that can't be read is no blank: taking it as empty would make the rule wider than what was said
        if (Unread(rule.Weekday, kind is WishKind.NoWeekday or WishKind.PreferShift, Weekday(rule.Weekday) != null)
            || Unread(rule.Shift, kind is not (WishKind.DaysOff or WishKind.MaxAWeek or WishKind.Together), ShiftOf(rule.Shift) != null)
            || Unread(rule.From, kind is WishKind.DaysOff or WishKind.WantShift, Date(rule.From) != null)
            || Unread(rule.To, kind == WishKind.DaysOff, Date(rule.To) != null))
        {
            return (null, "Part of the wish could not be read as a day, a weekday or a kind of shift. Say it again in other words.");
        }

        var (from, to) = (Date(rule.From), Date(rule.To) ?? Date(rule.From));

        // Days off that run past the plan count for the days that are in it, and the sentence shows those days
        if (kind == WishKind.DaysOff && from is { } first && to is { } last && first <= last && last >= team.Start && first <= team.Date(team.Days - 1))
        {
            (from, to) = (first < team.Start ? team.Start : first, last > team.Date(team.Days - 1) ? team.Date(team.Days - 1) : last);
        }

        var wish = new Wish(id, kind, person, rule.IsMust, other, Weekday(rule.Weekday), ShiftOf(rule.Shift), from, to, rule.Count).Tidy();
        return wish.WhyNot(team) is { } whyNot ? (null, whyNot) : (wish, null);
    }

    /// <summary>What somebody typed or said, as it goes to a model and into the database: one line without signs that are no part of a sentence (a null character can't be saved), no longer than the longest wish.</summary>
    public static string Tidy(string words)
    {
        var line = Regex.Replace(words, @"[\p{C}\s]+", " ").Trim();
        return line.Length <= LongestWords ? line : line[..LongestWords];
    }

    private static bool Unread(string? blank, bool isUsed, bool isRead) => isUsed && !string.IsNullOrWhiteSpace(blank) && !isRead;

    /// <summary>The day it is for somebody in a time zone, so that "tomorrow" is their tomorrow. A zone this machine does not know counts as UTC.</summary>
    public static DateOnly Today(DateTimeOffset now, string? zone)
    {
        try
        {
            return DateOnly.FromDateTime(string.IsNullOrWhiteSpace(zone) ? now.UtcDateTime : TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            // The page named a zone that is not on this machine. The sentence the person confirms shows the day, so a wrong day is seen
            return DateOnly.FromDateTime(now.UtcDateTime);
        }
    }

    private static string? Who(string name, Team team, string? speaker)
    {
        var asked = (name ?? "").Trim();

        if (asked.Equals(Me, StringComparison.OrdinalIgnoreCase))
        {
            return speaker;
        }

        if (asked.Length == 0)
        {
            return null;
        }

        var exact = team.People.Where(p => p.Name.Equals(asked, StringComparison.OrdinalIgnoreCase)).ToList();

        if (exact.Count == 1)
        {
            return exact[0].Id;
        }

        // A first name is enough when only one person in the team has it
        var first = team.People.Where(p => p.Name.Split(' ')[0].Equals(asked, StringComparison.OrdinalIgnoreCase)).ToList();
        return first.Count == 1 ? first[0].Id : null;
    }

    private static DayOfWeek? Weekday(string name) => Enum.TryParse<DayOfWeek>((name ?? "").Trim(), ignoreCase: true, out var day) && Enum.IsDefined(day) && !(name ?? "").Trim().Any(char.IsDigit) ? day : null;

    private static Shift? ShiftOf(string name) => (name ?? "").Trim().ToLowerInvariant() switch
    {
        "early" => Shift.Early,
        "late" => Shift.Late,
        "night" => Shift.Night,
        _ => null,
    };

    private static DateOnly? Date(string day) => DateOnly.TryParseExact((day ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}

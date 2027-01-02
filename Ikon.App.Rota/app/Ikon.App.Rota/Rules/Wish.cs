/// <summary>The kinds of rule a wish can become. There are no others: what somebody says either fits one of these or is not taken.</summary>
public enum WishKind
{
    /// <summary>Off from one day to another, both included. The night before is free too, because it would end that morning, and the sentence says so.</summary>
    DaysOff,

    /// <summary>Not on a weekday, for every shift or for one kind.</summary>
    NoWeekday,

    /// <summary>Never one kind of shift.</summary>
    NoShift,

    /// <summary>At most a number of days in a row, of any shift or of one kind.</summary>
    MaxInARow,

    /// <summary>Not on the same shift as somebody else, for every shift or for one kind.</summary>
    NotTogether,

    /// <summary>The same shifts as somebody else. Only ever a preference.</summary>
    Together,

    /// <summary>One kind of shift, always or on a weekday. As a must it means only that kind.</summary>
    PreferShift,

    /// <summary>At most a number of shifts in a week.</summary>
    MaxAWeek,

    /// <summary>One shift on one day.</summary>
    WantShift,
}

/// <summary>One wish as the solver takes it.</summary>
/// <param name="Person">The id of the person it is about.</param>
/// <param name="IsMust">A must is a rule no plan may break. Otherwise it is a preference with a price in <see cref="Weights"/>.</param>
/// <param name="Other">The id of the second person, for the two kinds that have one.</param>
/// <param name="Count">The number, for the two kinds that have one.</param>
public sealed record Wish(string Id, WishKind Kind, string Person, bool IsMust, string? Other = null, DayOfWeek? Weekday = null, Shift? Shift = null, DateOnly? From = null, DateOnly? To = null, int Count = 0)
{
    public const int MostCount = 7;

    /// <summary>Why the wish cannot be taken for this team, or null. Nothing a model gives is used before this has passed.</summary>
    public string? WhyNot(Team team)
    {
        if (team.People.All(p => p.Id != Person))
        {
            return "That person is not in the team.";
        }

        switch (Kind)
        {
            case WishKind.DaysOff:
                if (From is not { } from || To is not { } to || to < from)
                {
                    return "The wish needs a day, or a first and a last day.";
                }

                if (team.DayOf(from) < 0 || team.DayOf(to) < 0)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"This plan runs from {Words.Day(team.Start)} to {Words.Day(team.Date(team.Days - 1))}. That day is outside it.");
                }

                return null;
            case WishKind.NoWeekday:
                return Weekday == null ? "The wish needs a weekday." : null;
            case WishKind.NoShift:
                return Shift == null ? "The wish needs a kind of shift: early, late or night." : null;
            case WishKind.MaxInARow:
            case WishKind.MaxAWeek:
                return Count is < 1 or > MostCount ? string.Create(CultureInfo.InvariantCulture, $"The wish needs a number from 1 to {MostCount}.") : null;
            case WishKind.NotTogether:
            case WishKind.Together:
                return Other == null || Other == Person || team.People.All(p => p.Id != Other) ? "The wish needs a second person from the team." : null;
            case WishKind.PreferShift:
                return Shift == null ? "The wish needs a kind of shift: early, late or night." : null;
            case WishKind.WantShift:
                if (From is not { } day || Shift == null)
                {
                    return "The wish needs a day and a kind of shift.";
                }

                return team.DayOf(day) < 0 ? string.Create(CultureInfo.InvariantCulture, $"This plan runs from {Words.Day(team.Start)} to {Words.Day(team.Date(team.Days - 1))}. That day is outside it.") : null;
            default:
                return "This app has no such rule.";
        }
    }

    /// <summary>The wish as one plain sentence, written by code from the rule itself. This is what a person confirms and what others read: no model writes it.</summary>
    public string Say(Team team)
    {
        var name = NameOf(team, Person);
        var other = Other == null ? "" : NameOf(team, Other);
        var shifts = Shift is { } kind ? Words.Plural(kind) : "shifts";
        var shift = Shift is { } one ? Words.Of(one) : "";
        // A day off also closes the night before, which would end on its morning. The sentence says so, because that is what the person agrees to. A plan that begins on that day has no night before
        var night = Kind == WishKind.DaysOff && From > team.Start ? ", and the night before" : "";

        return Kind switch
        {
            WishKind.DaysOff when From == To => $"{name} {(IsMust ? "is" : "would rather be")} off on {Words.Day(From!.Value)}{night}",
            WishKind.DaysOff => $"{name} {(IsMust ? "is" : "would rather be")} off from {Words.Day(From!.Value)} to {Words.Day(To!.Value)}{night}",
            WishKind.NoWeekday => $"{name} {(IsMust ? "works no" : "would rather work no")} {(Shift == null ? "" : shift + " ")}shifts on {Words.Of(Weekday!.Value)}s",
            WishKind.NoShift => $"{name} {(IsMust ? "works no" : "would rather work no")} {shifts}",
            WishKind.MaxInARow => string.Create(CultureInfo.InvariantCulture, $"{name} {(IsMust ? "works" : "would rather work")} at most {Count} {(Shift == null ? Count == 1 ? "day" : "days" : Count == 1 ? shift : shifts)} in a row"),
            WishKind.MaxAWeek => string.Create(CultureInfo.InvariantCulture, $"{name} {(IsMust ? "works" : "would rather work")} at most {Count} {(Count == 1 ? "shift" : "shifts")} a week"),
            WishKind.NotTogether => $"{name} and {other} {(IsMust ? "are never" : "would rather not be")} on the same {(Shift == null ? "shift" : shift)}",
            WishKind.Together => $"{name} would like the same shifts as {other}",
            WishKind.PreferShift => $"{name} {(IsMust ? "works only" : "prefers")} {shifts}{(Weekday is { } weekday ? " on " + Words.Of(weekday) + "s" : "")}",
            WishKind.WantShift => $"{name} {(IsMust ? "works" : "would like")} the {shift} on {Words.Day(From!.Value)}",
            _ => "",
        };
    }

    /// <summary>The wish with what a kind cannot have taken off, so that two wishes that mean the same are the same.</summary>
    public Wish Tidy() => Kind switch
    {
        WishKind.DaysOff => this with { Other = null, Weekday = null, Shift = null, Count = 0 },
        WishKind.NoWeekday => this with { Other = null, From = null, To = null, Count = 0 },
        WishKind.NoShift => this with { Other = null, Weekday = null, From = null, To = null, Count = 0 },
        WishKind.MaxInARow => this with { Other = null, Weekday = null, From = null, To = null },
        WishKind.MaxAWeek => this with { Other = null, Weekday = null, Shift = null, From = null, To = null },
        WishKind.NotTogether => this with { Weekday = null, From = null, To = null, Count = 0 },
        // Working together can only be a preference: as a must, two people would block each other from every shift the other can't take
        WishKind.Together => this with { IsMust = false, Weekday = null, Shift = null, From = null, To = null, Count = 0 },
        WishKind.PreferShift => this with { Other = null, From = null, To = null, Count = 0 },
        _ => this with { Other = null, Weekday = null, To = null, Count = 0 },
    };

    private static string NameOf(Team team, string id) => team.People.FirstOrDefault(p => p.Id == id)?.Name ?? "Somebody";
}

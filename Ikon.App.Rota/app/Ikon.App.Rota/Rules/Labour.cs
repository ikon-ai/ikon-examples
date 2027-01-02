/// <summary>
/// The working-time rules every plan must keep. These are the app's own example rules, not any country's law: change the numbers to your contract or your law, and the solver,
/// the checks, the explanations and the page follow. No model reads this file.
/// </summary>
public static class Labour
{
    /// <summary>Hours of rest between the end of one shift and the start of the next.</summary>
    public const double RestHours = 11;

    /// <summary>The most paid hours anybody works in a week of the plan. A person's own contract can be lower, never higher.</summary>
    public const double MostHoursAWeek = 40;

    /// <summary>A shift longer than this has a break.</summary>
    public const double BreakAfterHours = 6;

    /// <summary>The break's length. It is not paid, so it does not count toward the week's hours.</summary>
    public const double BreakHours = 0.5;

    /// <summary>The most days in a row with a shift, so every seven days have a day off.</summary>
    public const int MostDaysInARow = 6;

    public const int MostNightsInARow = 4;

    /// <summary>The hour of the day at which a shift starts.</summary>
    public static double Start(Shift shift) => shift switch
    {
        Shift.Early => 7,
        Shift.Late => 15,
        _ => 23,
    };

    /// <summary>Hours from the start of a shift to its end, the break included.</summary>
    public static double Length(Shift shift) => shift switch
    {
        _ => 8,
    };

    /// <summary>The hours of a shift that count toward the week.</summary>
    public static double PaidHours(Shift shift) => Length(shift) > BreakAfterHours ? Length(shift) - BreakHours : Length(shift);

    /// <summary>Hours between the end of a shift and the start of one that begins some days later. A night belongs to the day it starts on.</summary>
    public static double RestBetween(Shift first, Shift next, int daysApart) => daysApart * 24 + Start(next) - (Start(first) + Length(first));

    /// <summary>"07–15".</summary>
    public static string Hours(Shift shift) => string.Create(CultureInfo.InvariantCulture, $"{Start(shift):00}–{(Start(shift) + Length(shift)) % 24:00}");
}

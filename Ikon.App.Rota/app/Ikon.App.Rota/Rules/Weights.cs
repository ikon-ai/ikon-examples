/// <summary>
/// What a plan pays, in points, for each wish it does not keep and for each unfair share. While it searches, the solver adds a price for each cell it changes from the plan before; the points on the page are without that price. The solver looks for the plan with the fewest points among those that keep every rule.
/// Change a number and the plans, the "why me?" answers and the fairness follow.
/// </summary>
public static class Weights
{
    /// <summary>A shift on a day somebody would rather have off.</summary>
    public const double DayOff = 12;

    /// <summary>A shift on a weekday somebody would rather not work.</summary>
    public const double Weekday = 8;

    /// <summary>A shift of a kind somebody would rather not work.</summary>
    public const double NoShift = 6;

    /// <summary>A shift that is not of the kind somebody prefers.</summary>
    public const double Prefer = 3;

    /// <summary>Each day past the run somebody would rather not exceed.</summary>
    public const double Run = 6;

    /// <summary>Each shift past the number somebody would rather work in a week.</summary>
    public const double Week = 6;

    /// <summary>A shift somebody would like and does not get.</summary>
    public const double Want = 8;

    /// <summary>A shift shared by two people who would rather not share one.</summary>
    public const double Apart = 6;

    /// <summary>Taken off for each shift shared by two people who would like to work together.</summary>
    public const double Together = 2;

    /// <summary>Times the square of how far somebody's nights are from their fair share.</summary>
    public const double Nights = 4;

    /// <summary>Times the square of how far somebody's weekend shifts are from their fair share.</summary>
    public const double Weekends = 3;

    /// <summary>Times the square of how far somebody's shifts are from their contract's share.</summary>
    public const double Shifts = 2;

    /// <summary>Each cell that differs from the plan before, so that solving again moves as few people as it can.</summary>
    public const double Change = 1.5;

    /// <summary>Each cell that the manager placed by hand and a new plan changes. As much as a weekday somebody would rather not work, so a small wish does not undo the manager's own moves.</summary>
    public const double Held = 8;
}

/// <summary>A pilot's day. It begins at sunrise when they come, and one minute is one hour.</summary>
public static class Day
{
    public const double Sunrise = 6;
    public const double Sunset = 20;
    private const double HoursPerSecond = 1.0 / 60;

    public static double Hour(DateTimeOffset dawn, DateTimeOffset now) => (Sunrise + Math.Max(0, (now - dawn).TotalSeconds) * HoursPerSecond) % 24;

    public static bool IsDark(double hour) => hour is < Sunrise - 0.6 or > Sunset + 0.6;

    /// <summary>Real minutes until the sun sets, or 0 by night.</summary>
    public static double MinutesOfLight(double hour) => hour is > Sunset or < Sunrise ? 0 : (Sunset - hour) / HoursPerSecond / 60;
}

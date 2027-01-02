/// <summary>
/// How long the AI may run the lights. Each of its calls costs money and it calls at most three times a second, so its
/// seconds are counted: for one switching-on, for the person who switched it on, and for the city in a day (UTC).
/// </summary>
public static class AiAllowance
{
    /// <summary>How long the AI runs each time somebody switches it on. Long enough to see the AI's speed settle beside the timers'.</summary>
    public const int RunSeconds = 180;

    public const int PersonSecondsADay = 900;

    /// <summary>Everybody together. There is one city, so this is the most the app can spend in a day.</summary>
    public const int CitySecondsADay = 7200;

    /// <summary>How often the seconds used are written down and checked.</summary>
    public const int SliceSeconds = 15;

    public const string RunIsOver = "The AI has run for 3 minutes. Switch it on again for more.";

    /// <param name="person">The seconds used today by whoever switched the AI on.</param>
    /// <param name="city">The seconds used today by everybody.</param>
    /// <returns>Why the AI doesn't run on, or null.</returns>
    public static string? WhyNot(int person, int city) =>
        city >= CitySecondsADay ? "The AI has run its two hours for today. The timers run the lights until tomorrow."
        : person >= PersonSecondsADay ? "Whoever switched the AI on has had their 15 minutes of it for today. The timers run the lights."
        : null;
}

/// <summary>One switching-on of the AI: who pays for it, and how many of its seconds are used and written down.</summary>
public sealed class AiRun(string payer)
{
    private double _used;
    private int _counted;
    private bool _hasAsked;
    private bool _hasCalled;

    /// <summary>The user id of the person who switched the AI on.</summary>
    public string Payer => payer;

    public bool IsOver => _used >= AiAllowance.RunSeconds;

    /// <param name="seconds">How long the AI has run the lights since the last call.</param>
    public void Spend(double seconds) => _used += Math.Max(0, seconds);

    /// <summary>The run is about to call the model, which is what costs money.</summary>
    public void Call() => _hasCalled = true;

    /// <summary>
    /// The seconds to write down now, or null when it isn't time yet. The first answer is 0, before the first call
    /// to the model: it asks whether the day has anything left.
    /// </summary>
    /// <param name="isEnding">
    /// The AI was switched off, so what is left is written down however little it is. A run that called the model
    /// counts a begun second as a whole one and at least one second, or switching the AI on and off every second
    /// would call the model all day and count nothing.
    /// </param>
    public int? Due(bool isEnding = false)
    {
        int whole = isEnding && _hasCalled ? Math.Max((int)Math.Ceiling(_used - _counted), _counted == 0 ? 1 : 0) : (int)(_used - _counted);

        if (isEnding ? whole == 0 : _hasAsked && whole < AiAllowance.SliceSeconds)
        {
            return null;
        }

        _hasAsked = true;
        _counted += whole;
        return whole;
    }
}

/// <summary>
/// Holds back new cities. Building one runs it 90 seconds ahead on the loop that moves the cars, so a slider
/// dragged to and fro would stop the city for everybody. Only the size asked for last is built, and not more
/// often than every few seconds.
/// </summary>
public sealed class Rebuilds(double gapSeconds = Rebuilds.GapSeconds)
{
    public const double GapSeconds = 4;

    private double _builtAt = double.NegativeInfinity;
    private int _built;

    /// <param name="wanted">The size asked for last.</param>
    /// <param name="now">Seconds on any clock that only goes forward.</param>
    /// <returns>The size to build now, or null.</returns>
    public int? Next(int wanted, double now)
    {
        if (wanted == _built || now - _builtAt < gapSeconds)
        {
            return null;
        }

        _built = wanted;
        _builtAt = now;
        return wanted;
    }
}

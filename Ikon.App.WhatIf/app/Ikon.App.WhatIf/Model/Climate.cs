/// <summary>The weather of a place, month by month from January on.</summary>
/// <param name="Rain">The share of days with rain.</param>
/// <param name="Warmth">The usual warmest temperature of a day, in °C.</param>
/// <param name="Spread">How much the days of a month differ, in °C.</param>
/// <param name="Lasting">How much a rainy day makes the next one rainy, 0 to 1.</param>
public sealed record Climate(IReadOnlyList<double> Rain, IReadOnlyList<double> Warmth, double Spread, double Lasting, Basis Basis, string Note = "", string Link = "")
{
    /// <summary>A plain guess from how far north or south a place is, until its records arrive.</summary>
    public static Climate Guess(double latitude)
    {
        var far = Math.Min(Math.Abs(latitude), 75);
        var middle = 32 - far * 0.38;
        var swing = far * 0.21;
        var hottest = latitude >= 0 ? 6.5 : 0.5;
        return new Climate(
            [.. Enumerable.Range(0, 12).Select(_ => 0.35)],
            [.. Enumerable.Range(0, 12).Select(m => middle + swing * Math.Cos((m - hottest) / 12 * 2 * Math.PI))],
            3.5, 0.25, Basis.Guess, "from how far the place is from the equator");
    }

    /// <summary>Counts the climate from daily records.</summary>
    /// <returns>Null when a month has too few of them.</returns>
    public static Climate? FromDays(IEnumerable<(DateOnly Day, double Warmth, double Rain)> records, string note, string link)
    {
        var days = records.OrderBy(d => d.Day).ToList();
        var months = days.GroupBy(d => d.Day.Month).ToDictionary(g => g.Key, g => g.ToList());

        if (months.Count < 12 || months.Values.Any(m => m.Count < 50))
        {
            return null;
        }

        var rain = Enumerable.Range(1, 12).Select(m => (double)months[m].Count(IsWet) / months[m].Count).ToList();
        var warmth = Enumerable.Range(1, 12).Select(m => months[m].Average(d => d.Warmth)).ToList();
        var spread = Math.Sqrt(days.Average(d => Math.Pow(d.Warmth - warmth[d.Day.Month - 1], 2)));
        var pairs = days.Zip(days.Skip(1)).Where(p => p.Second.Day.DayNumber == p.First.Day.DayNumber + 1).ToList();
        var usual = rain.Average();
        var together = pairs.Average(p => (IsWet(p.First) ? 1 - usual : -usual) * (IsWet(p.Second) ? 1 - usual : -usual));
        return new Climate(rain, warmth, spread, Math.Clamp(together / Math.Max(0.01, usual * (1 - usual)), 0, 0.8), Basis.Public, note, link);

        // Less than a millimetre keeps nobody at home
        static bool IsWet((DateOnly Day, double Warmth, double Rain) day) => day.Rain >= 1;
    }

    /// <summary>In °C. A day whose warmest temperature is this or lower has snow and no rain.</summary>
    public const double Freezing = 1;

    /// <summary>Whether it usually snows and doesn't rain on these days.</summary>
    public bool IsSnowy(DateOnly from, DateOnly to) => Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Average(i => UsualWarmth(from.AddDays(i))) <= Freezing;

    /// <summary>The usual temperature of a day, without a jump between months.</summary>
    public double UsualWarmth(DateOnly day)
    {
        var at = day.Month - 1 + (day.Day - 15.5) / 30.5;
        var before = (int)Math.Floor(at);
        return Warmth[(before + 12) % 12] + (Warmth[(before + 13) % 12] - Warmth[(before + 12) % 12]) * (at - before);
    }
}

public readonly record struct DayWeather(bool IsRainy, double Warmth, double Unusual);

public static class Weather
{
    private const int Kind = 71;

    // The weather has begun before the season does, so that opening earlier leaves the later days as they were
    private const int Before = 21;

    /// <summary>The weather of every day of a season. The same seed gives the same sky, whatever the business does.</summary>
    public static DayWeather[] Of(Business business, ulong seed)
    {
        var days = new DayWeather[business.DaysLong];
        var climate = business.Climate;
        var wasRainy = false;
        var drift = 0.0;
        var usual = Enumerable.Range(0, days.Length).Average(i => climate.UsualWarmth(business.From.AddDays(i)));

        for (var i = -Before; i < days.Length; i++)
        {
            var date = business.From.AddDays(i);
            var draw = Chance.Mix(Chance.Mix(seed, Kind), date.DayNumber);
            var often = climate.Rain[date.Month - 1];
            var isRainy = Chance.Unit(draw, 1) < often + ((wasRainy ? 1 : 0) - often) * climate.Lasting;
            wasRainy = isRainy;
            drift = drift * 0.6 + Chance.Normal(draw, 2) * 0.8;
            var warmth = climate.UsualWarmth(date) + drift * climate.Spread;

            foreach (var twist in business.Twists)
            {
                if (twist.Covers(date))
                {
                    (isRainy, warmth) = twist.Kind switch
                    {
                        TwistKind.Rain => (true, warmth),
                        TwistKind.Dry => (false, warmth),
                        TwistKind.Warm => (isRainy, warmth + twist.Factor),
                        TwistKind.Cold => (isRainy, warmth - twist.Factor),
                        _ => (isRainy, warmth),
                    };
                }
            }

            if (i >= 0)
            {
                days[i] = new DayWeather(isRainy, warmth, warmth - usual);
            }
        }

        return days;
    }
}

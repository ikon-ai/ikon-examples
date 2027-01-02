/// <summary>
/// Goes through every way the day could have gone, by the rules that players are told: things never lie, and a suspect lies at most once, about where they were.
/// </summary>
public static class Suspicion
{
    /// <param name="Lie">The time they lied about, or null.</param>
    private sealed record Day(int[] Places, int? Lie);

    /// <summary>Everybody who could have done it, when all stories and things are known.</summary>
    /// <param name="caught">Whose lie has been caught. From them, everything is true.</param>
    public static IReadOnlyList<int> WhoCould(Plot plot, IReadOnlySet<int> caught) =>
        [.. Enumerable.Range(0, plot.People).Where(culprit => Fits(plot, caught, culprit, []))];

    private static bool Fits(Plot plot, IReadOnlySet<int> caught, int culprit, IReadOnlyList<Day> days)
    {
        if (days.Count == plot.People)
        {
            return plot.Proofs.All(p => p.Who is { } who ? days[who].Places[p.Time] == p.Place : days.All(d => d.Places[p.Time] != p.Place));
        }

        return DaysOf(plot, caught, days.Count)
            .Where(day => (day.Places[plot.Time] == plot.Scene) == (days.Count == culprit))
            .Where(day => Enumerable.Range(0, days.Count).All(other => Agree(plot, caught, other, days[other], days.Count, day) && Agree(plot, caught, days.Count, day, other, days[other])))
            .Any(day => Fits(plot, caught, culprit, [.. days, day]));
    }

    /// <summary>The day as the suspect tells it, and that day with any one part of it a lie.</summary>
    private static IEnumerable<Day> DaysOf(Plot plot, IReadOnlySet<int> caught, int suspect)
    {
        var told = Enumerable.Range(0, Plot.Times).Select(t => plot.StoryOf(suspect, t, caught.Contains(suspect)).Place).ToArray();
        yield return new Day(told, null);

        if (caught.Contains(suspect))
        {
            yield break;
        }

        for (var time = 0; time < Plot.Times; time++)
        {
            for (var place = 0; place < plot.Places; place++)
            {
                if (place != told[time])
                {
                    var places = told.ToArray();
                    places[time] = place;
                    yield return new Day(places, time);
                }
            }
        }
    }

    /// <summary>Whether what the speaker says about company fits where the other one was.</summary>
    private static bool Agree(Plot plot, IReadOnlySet<int> caught, int speaker, Day day, int other, Day others) =>
        Enumerable.Range(0, Plot.Times).Where(time => time != day.Lie).All(time =>
            plot.StoryOf(speaker, time, caught.Contains(speaker)).With.Contains(other) == (others.Places[time] == day.Places[time]));
}

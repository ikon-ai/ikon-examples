/// <summary>Who comes, and when.</summary>
public static class Crowd
{
    /// <summary>How busy each hour of the day is, from midnight on. Only the proportions matter.</summary>
    private static readonly Dictionary<CrowdShape, double[]> Hours = new()
    {
        [CrowdShape.Even] = [.2, .1, .1, .1, .1, .2, .5, .8, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, .9, .8, .7, .5, .3],
        [CrowdShape.Morning] = [.1, .1, .1, .1, .2, .6, 1.2, 2.6, 2.8, 2.2, 1.7, 1.4, 1.5, 1.2, 1, .9, .8, .7, .5, .4, .3, .2, .2, .1],
        [CrowdShape.Lunch] = [.1, .1, .1, .1, .1, .1, .2, .4, .5, .6, 1.2, 3, 3.6, 2.2, .9, .6, .8, 1.3, 1.4, 1, .6, .4, .3, .2],
        [CrowdShape.Afternoon] = [.1, .1, .1, .1, .1, .1, .1, .2, .3, .5, .8, 1.2, 1.6, 2.2, 2.7, 2.7, 2.2, 1.7, 1.4, 1.1, .8, .5, .3, .2],
        [CrowdShape.AfterWork] = [.1, .1, .1, .1, .1, .1, .3, .6, .7, .8, .9, 1.1, 1.1, .9, 1, 1.4, 2.3, 2.6, 2, 1.2, .7, .4, .2, .1],
        [CrowdShape.Evening] = [1, .5, .2, .1, .1, .1, .1, .1, .2, .3, .4, .7, .9, .7, .6, .7, 1.2, 2, 2.8, 3, 2.8, 2.4, 2, 1.5],
        [CrowdShape.Online] = [.5, .3, .2, .1, .1, .2, .4, .7, 1, 1.1, 1.2, 1.2, 1.3, 1.2, 1.1, 1.1, 1.2, 1.3, 1.5, 1.9, 2.2, 2, 1.5, .9],
    };

    /// <summary>People an hour for each hour from midnight on. Within Opens to Closes they add up to a day's visitors.</summary>
    public static double[] PerHour(CrowdShape shape, double aDay, int opens, int closes)
    {
        var weights = Hours[shape];
        var all = 0.0;

        for (var hour = 0; hour < 48; hour++)
        {
            var open = Math.Clamp(Math.Min(closes, hour * 60 + 60) - Math.Max(opens, hour * 60), 0, 60) / 60.0;
            all += weights[hour % 24] * open;
        }

        return [.. Enumerable.Range(0, 48).Select(h => all > 0 ? aDay * weights[h % 24] / all : 0)];
    }

    /// <summary>
    /// The people who come between two times of one hour. They come as a Poisson process. Each has a level, and is there when
    /// the hour is busier than that. So when a change brings more or fewer people, the ones who were there anyway stay the same.
    /// </summary>
    public static int Fill(ulong hourSeed, double perHour, double from, double to, Span<double> minutes, Span<ulong> people)
    {
        var count = 0;
        var level = 0.0;

        for (var i = 1; count < minutes.Length; i++)
        {
            var person = Chance.Mix(hourSeed, i);
            level += Chance.Exponential(person, Draw.Level);

            if (level >= perHour)
            {
                break;
            }

            // A whole hour is always drawn, so that opening at half past keeps the people of the second half
            var minute = Math.Floor(from / 60) * 60 + Chance.Unit(person, Draw.Minute) * 60;

            if (minute >= from && minute < to)
            {
                minutes[count] = minute;
                people[count++] = person;
            }
        }

        minutes[..count].Sort(people[..count]);
        return count;
    }
}

/// <summary>What each draw of a person decides.</summary>
public static class Draw
{
    public const int Level = 1;
    public const int Minute = 2;
    public const int Patience = 3;
    public const int Service = 4;
    public const int Items = 5;
    public const int Sits = 6;
    public const int Stay = 7;
}

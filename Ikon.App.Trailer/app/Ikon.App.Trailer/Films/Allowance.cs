/// <summary>What costs money and is counted for each person and day.</summary>
public enum Part
{
    /// <summary>One attempt of the writer.</summary>
    Script,
    Picture,

    /// <summary>A line of the narrator.</summary>
    Line,
    Music,

    /// <summary>Four seconds of video, which cost as much as eight pictures.</summary>
    Clip,

    /// <summary>A text, a picture or a clip that is checked before others may see it.</summary>
    Check,
}

/// <summary>
/// How much one person gets in a day (UTC). It is enough for three new trailers, some changes and one trailer filmed, and costs about five
/// credits when somebody uses all of it.
/// </summary>
public static class Allowance
{
    public const string NoMoreTrailers = "That's all the trailers for today. Come back tomorrow for more. The ones you have still play.";
    public const string NoMoreFilming = "That's all the filming for today. The other shots stay pictures until tomorrow.";

    public static int Most(Part part) => part switch
    {
        Part.Script => 5,
        Part.Picture => 21,
        Part.Line => 24,
        Part.Music => 4,
        Part.Clip => 7,
        _ => 100,
    };

    public static string DayOf(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Counts all of <paramref name="wants"/> or none of it, so that the app never begins a trailer it can't finish.</summary>
    /// <param name="used">What the person has used today, by the name of the part.</param>
    /// <returns>What they have used after it, or null when one of the parts is used up.</returns>
    public static IReadOnlyDictionary<string, int>? Take(IReadOnlyDictionary<string, int> used, params (Part What, int Count)[] wants)
    {
        var after = new Dictionary<string, int>(used);

        foreach (var (what, count) in wants)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(wants), count, "Nothing is given back");
            }

            var sum = after.GetValueOrDefault(what.ToString()) + count;

            if (count > 0 && sum > Most(what))
            {
                return null;
            }

            after[what.ToString()] = sum;
        }

        return after;
    }
}

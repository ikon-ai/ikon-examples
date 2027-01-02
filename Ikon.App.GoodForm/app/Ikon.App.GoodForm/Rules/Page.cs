/// <summary>Something the page pressed: a verb, what it is about, and the number of the state it was pressed in.</summary>
public sealed record Press(string Verb, string About, int No)
{
    /// <summary>Reads a press as the page sends it: three parts with colons between them.</summary>
    /// <returns>Null when it is not a press.</returns>
    public static Press? Read(string? what)
    {
        var parts = (what ?? "").Split(':');

        return parts.Length == 3 && parts[0].Length > 0 && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var no)
            ? new Press(parts[0], parts[1], no)
            : null;
    }

    /// <summary>Whether the press was made on the screen the page is on now. One made on an earlier screen was not meant for this one, whatever it asks for.</summary>
    /// <param name="state">The number of the state the page is in.</param>
    public bool IsFor(int state) => No == state;
}

/// <summary>Why a set ends by itself.</summary>
public enum Ended
{
    /// <summary>The person stood still after their reps.</summary>
    Rested,

    /// <summary>Nobody was in the picture, or in position, for a while.</summary>
    Away,

    /// <summary>Nothing was counted in the first minutes.</summary>
    NothingCounted,
    TooLong,
    TooMany,
}

/// <summary>When a set ends without anybody pressing "End set", so that a camera is never left on for a set nobody is doing.</summary>
public static class Ending
{
    /// <summary>A set by camera ends once there is a rep and the person has then been in sight and at rest for this many seconds.</summary>
    public const double RestEnds = 8;

    /// <summary>A set by camera ends when nobody has been in sight, or in position, for this many seconds.</summary>
    public const double AwayEnds = 30;

    /// <summary>A set by camera in which nothing has been counted ends after this many seconds.</summary>
    public const double NothingEnds = 120;

    public const double LongestSet = 600;
    public const int MostReps = 100;

    /// <param name="reps">The reps, or pieces of a hold, counted so far.</param>
    /// <param name="t">Seconds into the set, by the frame that was just judged.</param>
    /// <param name="restingSince">When the person last came to rest (<see cref="Engine.RestingSince"/>). NaN while they move or are not seen.</param>
    /// <param name="hiddenSince">Since when nobody is seen (<see cref="Engine.HiddenSince"/>). NaN while somebody is.</param>
    /// <returns>Why the set is over, or null while it goes on.</returns>
    public static Ended? Of(bool isCamera, int reps, double t, double restingSince, double hiddenSince)
    {
        if (reps >= MostReps)
        {
            return Ended.TooMany;
        }

        if (t >= LongestSet)
        {
            return Ended.TooLong;
        }

        if (!isCamera)
        {
            return null;
        }

        if (reps > 0 && t - restingSince >= RestEnds)
        {
            return Ended.Rested;
        }

        if (t - hiddenSince >= AwayEnds)
        {
            return Ended.Away;
        }

        return reps == 0 && t >= NothingEnds ? Ended.NothingCounted : null;
    }

    /// <summary>What the first screen says when a set ended by itself with nothing to review.</summary>
    public static string Say(Ended ended) => ended switch
    {
        Ended.Away => string.Create(CultureInfo.InvariantCulture, $"I couldn't see you for {AwayEnds:0} seconds, so the set ended and the camera is off."),
        Ended.NothingCounted => string.Create(CultureInfo.InvariantCulture, $"Nothing was counted in {NothingEnds / 60:0} minutes, so the set ended and the camera is off."),
        _ => string.Create(CultureInfo.InvariantCulture, $"The set ended after {LongestSet / 60:0} minutes with nothing to review."),
    };
}

/// <summary>Numbers the coach's lines on one page, and decides which of them are spoken.
/// Making a line into sound takes a moment, so a sound is played only if nothing else was meant to be heard since, in the same set.</summary>
public sealed class Telling
{
    private int _set;
    private int _lines;
    private (int Set, int Line) _toHear;
    private DateTimeOffset _quietAt;

    /// <summary>How many lines the set has had, so that the same thing is not said in the same words every time.</summary>
    public int Turn(int set) => set == _set ? _lines : 0;

    /// <summary>Takes the next line of a set.</summary>
    /// <param name="set">The number of the state the page is in.</param>
    /// <param name="isCount">A count, which is not spoken over a line that is still being said. It is on the page all the same.</param>
    /// <param name="isSilent">The voice is off, or this screen has none.</param>
    /// <returns>The line's number in its set, and whether it is to be spoken.</returns>
    public (int Line, bool IsHeard) Next(int set, string text, bool isCount, bool isSilent, DateTimeOffset now)
    {
        if (set != _set)
        {
            (_set, _lines) = (set, 0);
        }

        var line = ++_lines;
        var isHeard = !isSilent && (!isCount || now >= _quietAt);

        if (isHeard)
        {
            _toHear = (set, line);

            // About how long the line takes to say, until the sound itself is known
            _quietAt = now + TimeSpan.FromSeconds(0.6 + text.Length * 0.06);
        }

        return (line, isHeard);
    }

    /// <summary>Whether the sound of a line may still be played: the page is in the same set, and no later line was meant to be heard.
    /// A count that was kept quiet does not stand in the way of the correction before it.</summary>
    /// <param name="nowSet">The number of the state the page is in now.</param>
    public bool MayPlay(int set, int line, int nowSet) => set == nowSet && _toHear == (set, line);

    /// <summary>A sound begins that lasts this long.</summary>
    public void Plays(DateTimeOffset now, double seconds) => _quietAt = now + TimeSpan.FromSeconds(seconds);
}

/// <summary>Ids as the log and the table of deletions may have them.</summary>
public static class Ids
{
    /// <summary>A set's id opens its shared page, so the log gets only the beginning of its hash.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();

    /// <summary>A user id as the table of deletions has it, so that the table holds nobody's id after they are deleted.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"goodform deleted {userId}"))).ToLowerInvariant();
}

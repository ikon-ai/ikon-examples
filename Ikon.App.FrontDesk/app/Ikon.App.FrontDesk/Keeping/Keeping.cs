/// <summary>What the desk remembers of a person between calls.</summary>
public sealed record Memory(string Name, IReadOnlyList<string> Notes);

/// <summary>What the hotel keeps of a person.</summary>
public sealed record Guest(IReadOnlyList<Booking> Bookings, Memory? Memory, string Language = "en-GB")
{
    public static Guest New { get; } = new([], null);

    /// <summary>Nothing is known of this person.</summary>
    [JsonIgnore]
    public bool IsNew => Bookings.Count == 0 && Memory == null && Language == New.Language;
}

/// <summary>How much one person can use in a day, and how long the hotel keeps what they leave.</summary>
public static class Limits
{
    /// <summary>A minute of a call costs about 0.2 credits at the most: two language models, a recognizer and a voice.</summary>
    public const int CallMinutesPerDay = 15;

    public const int LongestText = 1000;
    public const int MostNotes = 4;
    public const int DaysKept = 90;
}

/// <summary>What somebody has used today (UTC). It is saved for the person, so a new page or "Start over" doesn't begin it again.</summary>
public sealed record Allowance(DateOnly Day, int CallMinutes = 0)
{
    public Allowance On(DateOnly today) => today == Day ? this : new Allowance(today);

    public string? WhyNotCall => CallMinutes >= Limits.CallMinutesPerDay ? "The reception has closed for today. Call again tomorrow." : null;

    public Allowance WithMinute() => this with { CallMinutes = CallMinutes + 1 };
}

public static class Keeping
{
    /// <summary>A stay that is over is no longer kept.</summary>
    public static Guest Fresh(Guest guest, DateOnly today) => guest.Bookings.All(b => b.Leaves >= today) ? guest : guest with { Bookings = [.. guest.Bookings.Where(b => b.Leaves >= today)] };

    /// <summary>What is left after "Start over" and "Delete my data": no booking, no name and no note. The language of the call is a setting, and stays.</summary>
    public static Guest Emptied(Guest guest) => Guest.New with { Language = guest.Language };

    /// <summary>What the desk knows after a call: the name it heard, or else the one it knew, and a few short notes.</summary>
    public static Memory Remembered(Memory? before, string name, IEnumerable<string> notes) =>
        new(Typed.Cut(name) is { Length: > 0 } heard ? heard : before?.Name ?? "", [.. notes.Select(Typed.Cut).Where(n => n.Length > 0).Take(Limits.MostNotes)]);
}

/// <summary>
/// Counts a person's deletions, so that nothing from before one is kept after it. A call that began before a deletion may still be
/// booking a room or writing its notes when the person deletes their data.
/// </summary>
public sealed class Deletions
{
    private readonly Lock _lock = new();
    private int _count;

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _count;
            }
        }
    }

    /// <summary>Counts a deletion and empties what is in memory, with no change from before it in between.</summary>
    public void Add(Action empty)
    {
        lock (_lock)
        {
            _count++;
            empty();
        }
    }

    /// <summary>Makes a change that began when the count was <paramref name="began"/>, unless the person has deleted their data since. Says whether it was made.</summary>
    public bool IfNoneSince(int began, Action change)
    {
        lock (_lock)
        {
            if (began != _count)
            {
                return false;
            }

            change();
            return true;
        }
    }
}

public static class Typed
{
    /// <summary>Removes the spaces around what a person typed and cuts it to <see cref="Limits.LongestText"/>.</summary>
    public static string Cut(string text) => text.Trim() is { Length: > Limits.LongestText } trimmed ? trimmed[..Limits.LongestText] : text.Trim();
}

/// <summary>A closed case, which the agent knows about the next time.</summary>
public sealed record CaseNote(DateOnly Day, string Wrong, string Helped);

/// <summary>How much one person can use in a day, and how long the app keeps what they leave.</summary>
public static class Limits
{
    /// <summary>A minute of a call costs about 0.2 credits at the most: two language models, a recognizer and a voice.</summary>
    public const int CallMinutesPerDay = 15;

    /// <summary>Answers in the chat: to what the person wrote, and to what they did to the machine. One costs about 0.01 credits.</summary>
    public const int AnswersPerDay = 100;

    public const int LongestText = 1000;
    public const int MostNotes = 10;
    public const int DaysKept = 90;
}

/// <summary>What somebody has used today (UTC). It is saved for the person, so a new page or a new case doesn't begin it again.</summary>
public sealed record Allowance(DateOnly Day, int CallMinutes = 0, int Answers = 0)
{
    public Allowance On(DateOnly today) => today == Day ? this : new Allowance(today);

    public string? WhyNotCall => CallMinutes >= Limits.CallMinutesPerDay ? "Ines has no more time for calls today. Call again tomorrow." : null;

    public string? WhyNotAnswer => Answers >= Limits.AnswersPerDay ? "Ines has answered enough for today. Write again tomorrow." : null;

    public Allowance WithMinute() => this with { CallMinutes = CallMinutes + 1 };

    public Allowance WithAnswer() => this with { Answers = Answers + 1 };
}

/// <summary>The notes of closed cases: how many are kept, and for how long.</summary>
public static class Notes
{
    public static IReadOnlyList<CaseNote> Fresh(IReadOnlyList<CaseNote> notes, DateOnly today) => [.. notes.Where(n => n.Day.AddDays(Limits.DaysKept) >= today)];

    public static IReadOnlyList<CaseNote> With(IReadOnlyList<CaseNote> notes, CaseNote note) => [.. notes.TakeLast(Limits.MostNotes - 1), note];
}

/// <summary>
/// Counts a person's deletions, so that nothing from before one is kept after it. An answer that began before a deletion may still be
/// closing its case when the person deletes their data.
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

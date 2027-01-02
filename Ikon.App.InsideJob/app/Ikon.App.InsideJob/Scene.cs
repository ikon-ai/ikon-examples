/// <summary>A line in a talk.</summary>
public sealed record TalkLine(bool IsGuard, string Words);

/// <summary>A talk between the sneaker and a guard, as the screens show it.</summary>
/// <param name="Ending">How it ended, or null while it goes on.</param>
public sealed record Talk(int Guard, ImmutableList<TalkLine> Lines, bool IsThinking = false, Outcome? Ending = null);

public sealed record RadioLine(int Number, string Guard, string Coat, string Words);

/// <summary>Something said into the sneaker's ear by the crew.</summary>
public sealed record Whisper(int Number, string From, string Words);

/// <summary>Everything the screens draw of a job, except what moves. It changes only when something happens.</summary>
/// <param name="Number">Which job of this room it is. Messages name it too.</param>
public sealed record Scene(int Number, Blueprint Blueprint)
{
    public bool HasBegun { get; init; }
    public bool IsOver { get; init; }
    public bool IsDone { get; init; }
    public bool IsGoalMet { get; init; }
    public bool HasThing { get; init; }
    public string? Holding { get; init; }
    public int TimesWalkedOut { get; init; }
    public Talk? Talk { get; init; }
    public ImmutableList<RadioLine> Radio { get; init; } = [];
    public Whisper? Whisper { get; init; }

    /// <summary>The wish for a new building that is being drawn, empty until the wish has been checked, or null.</summary>
    public string? Drawing { get; init; }

    /// <summary>A building that was finished while this job was played, and waits for the crew.</summary>
    public Blueprint? Ready { get; init; }
    public Replay? Replay { get; init; }
}

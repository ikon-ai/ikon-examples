/// <summary>Where a page is.</summary>
public enum Stage
{
    /// <summary>The first screen: a sample set plays over and over.</summary>
    Home,

    /// <summary>A set is going on, by camera or as a sample.</summary>
    Set,
    Review,
    History,
}

/// <summary>One counted rep with the frames of its replay.</summary>
public sealed record KeptRep(Rep Rep, byte[] Clip);

/// <summary>A review a page is looking at.</summary>
/// <param name="Id">The id of the saved set, or of this one showing when it is not saved.</param>
/// <param name="Owner">The user whose set it is. Empty for a sample.</param>
/// <param name="Saved">"no" for a set that is not kept, "saving", "yes" or "failed".</param>
/// <param name="WordsState">"none", "writing", "ready", "spent" (the day's allowance is used up) or "failed".</param>
public sealed record ShownSet(
    string Id, string Owner, SetReview Review, byte[] Best, byte[] Worst, bool IsMine, bool IsShared, bool IsSample, string Saved, string WordsState, Debrief? Words,
    DateTimeOffset At, DateTimeOffset BegunAt, string Trimmed = "");

/// <summary>A saved set in the list of past ones.</summary>
public sealed record PastSet(string Id, Movement Movement, DateTimeOffset At, int Reps, int Score, double Held);

/// <summary>Everything about one open page. It is gone when the page closes.</summary>
public sealed class Session(int client, string userId)
{
    public Lock Gate { get; } = new();

    public int Client { get; } = client;

    public string UserId { get; } = userId;

    public Stage Stage { get; set; } = Stage.Home;

    /// <summary>Counts up whenever the page moves on: a new set, a review, the list. A press, a frame or an answer of a model that was made for an earlier number is dropped.</summary>
    public int No { get; set; } = 1;

    public Movement Movement { get; set; } = Movement.Squat;

    public Sample? Sample { get; set; }

    public bool IsCamera { get; set; }

    public Engine? Engine { get; set; }

    public Coach? Coach { get; set; }

    public CueSheet? Sheet { get; set; }

    /// <summary>The model's lines may be used for this set: the day's allowance covered it.</summary>
    public bool MayWord { get; set; }

    /// <summary>Why the model's lines may not be used: "spent" when the day's allowance is used up, "failed" when it could not be counted.</summary>
    public string NoWords { get; set; } = "";

    public List<KeptRep> Reps { get; } = [];

    public (string Text, int No, string Tone)? Cue { get; set; }

    public string Note { get; set; } = "";

    public string Problem { get; set; } = "";

    public bool HasAgreed { get; set; }

    public bool IsMuted { get; set; }

    /// <summary>"Stop if anything hurts" has been said on this page.</summary>
    public bool HasWarned { get; set; }

    public DateTimeOffset BegunAt { get; set; }

    /// <summary>Numbers the coach's lines and decides which are spoken.</summary>
    public Telling Telling { get; } = new();

    /// <summary>The person has not signed in: what they keep is tied to this browser.</summary>
    public bool IsGuest { get; init; }

    public ShownSet? Shown { get; set; }

    public IReadOnlyList<PastSet> Past { get; set; } = [];

    /// <summary>The second the last frame came in, and how many came in it.</summary>
    public long FrameSecond { get; set; }

    public int FramesInSecond { get; set; }

    public int Heard { get; set; }
}

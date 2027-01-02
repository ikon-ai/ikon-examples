/// <summary>The two sides of a quarrel. The claim is the side of whoever brought the case.</summary>
public enum Side
{
    Claim,
    Defence,
}

public enum Phase
{
    /// <summary>No case has been filed.</summary>
    Empty,

    /// <summary>A case is filed, and people take their seats.</summary>
    Lobby,
    Running,
    Done,
}

public enum StepKind
{
    /// <summary>The judge says what comes next.</summary>
    Call,
    Opening,

    /// <summary>A side puts in a sentence or a photo.</summary>
    Evidence,

    /// <summary>The side's lawyer makes the most of it.</summary>
    Present,

    /// <summary>A lawyer asks the other side one question.</summary>
    Question,

    /// <summary>The other side answers aloud.</summary>
    Answer,
    Retort,

    /// <summary>Each side has one more sentence before the lawyers close.</summary>
    LastWord,
    Closing,

    /// <summary>The judge sums up for the jury.</summary>
    Summing,
    Vote,
    Verdict,
}

/// <param name="Side">Whose lawyer speaks, or who puts something in. In a question and its retort it is the side of the lawyer who asks, and in an answer the side that answers.</param>
/// <param name="Seconds">The longest it may take.</param>
public sealed record Step(StepKind Kind, Side Side, int Seconds)
{
    /// <summary>A person has to say something, and the court waits for it.</summary>
    public bool IsForPerson => Kind is StepKind.Evidence or StepKind.Answer or StepKind.LastWord;

    public bool IsLawyerLine => Kind is StepKind.Opening or StepKind.Present or StepKind.Question or StepKind.Retort or StepKind.Closing;
}

/// <summary>A quarrel that the court has agreed to hear.</summary>
/// <param name="Title">The name of the case, such as "The Matter of the Last Slice".</param>
/// <param name="Claim">What the side that brought it says, in a few words.</param>
/// <param name="Defence">What the other side says.</param>
/// <param name="Names">The people it names. Each has to be in the room before the trial starts.</param>
/// <param name="Words">The sentence as it was brought, for the lawyers.</param>
/// <param name="Language">The language it was brought in, as a short code such as "en", "fi" or "es".</param>
public sealed record Case(string Title, string Claim, string Defence, IReadOnlyList<string> Names, string Words, string Language = "en")
{
    public string PositionOf(Side side) => side == Side.Claim ? Claim : Defence;
}

/// <param name="UserId">Empty for a character of the house.</param>
public sealed record Party(string UserId, string Name)
{
    public bool IsHouse => UserId.Length == 0;
}

/// <param name="Id">The user id, or the character's name.</param>
public sealed record Juror(string Id, string Name, bool IsCharacter, Side? Vote = null);

/// <summary>What the court does about the turn of somebody it waits for.</summary>
public enum Turn
{
    Wait,

    /// <summary>They have held the microphone past the end of their turn: it is closed now, and what was heard so far is waited for.</summary>
    Cut,
    Over,
}

public enum Speaker
{
    Judge,
    Lawyer,
    Party,
}

/// <summary>One thing that was said, as the court reporter typed it.</summary>
/// <param name="Side">Null for the judge.</param>
/// <param name="IsReady">One of the court's own lines, which say nothing about the case.</param>
/// <param name="IsStruck">An objection to it was sustained.</param>
/// <param name="Exhibit">The number of the photo that came with it, or 0.</param>
/// <param name="IsUnkind">Whoever checked it found that it calls somebody names. It may stand, and an objection to it is sustained.</param>
public sealed record Entry(int Id, Speaker By, Side? Side, StepKind Kind, string Words, bool IsReady = false, bool IsStruck = false, int Exhibit = 0, bool IsUnkind = false);

public enum Ground
{
    None,
    Insult,
    Repetition,
    Relevance,
}

/// <param name="Entry">What was objected to.</param>
/// <param name="By">The user id of whoever pressed the button.</param>
/// <param name="Side">Their side, or null for a juror.</param>
/// <param name="Ground">Why it was sustained, or None when it was overruled.</param>
public sealed record Objection(int Entry, string By, Side? Side, Ground Ground)
{
    public bool IsSustained => Ground != Ground.None;
}

/// <param name="Chore">What the loser does, beginning with a verb: "makes tea for Sam for a week".</param>
/// <param name="BestLine">The entry that the judge liked best, or -1.</param>
/// <param name="ByJudge">The jury was split, and the judge decided.</param>
public sealed record Verdict(Side Winner, int ForClaim, int ForDefence, bool ByJudge, string Chore, int BestLine);

/// <summary>Everything about one trial. Rules.cs makes the next one from it.</summary>
/// <param name="Number">Goes up with every case in the room, so that what belongs to an earlier one can be told apart.</param>
/// <param name="At">The step that is open, as a place in Rules.Order, or -1.</param>
/// <param name="Ends">When the open step ends at the latest.</param>
/// <param name="IsDone">The open step has what it waits for.</param>
/// <param name="Seed">Decides how the characters in the jury vote.</param>
/// <param name="IsHeardOut">Whoever the open step waits for has begun: they have typed, sent something or picked up the microphone. The judge no longer hurries them.</param>
/// <param name="IsSpeaking">Whoever the open step waits for holds the microphone now.</param>
/// <param name="IsCut">The court has closed the microphone of whoever held it past the end of their turn, and waits for what was heard.</param>
/// <param name="Latest">When the open step ends whatever the person it waits for does. Only the judge's ruling on an objection moves it.</param>
public sealed record Trial(
    int Number = 0,
    Phase Phase = Phase.Empty,
    Case? Case = null,
    Party? Claimant = null,
    Party? Defendant = null,
    IReadOnlyList<Juror>? Jurors = null,
    int At = -1,
    DateTimeOffset Began = default,
    DateTimeOffset Ends = default,
    bool IsDone = false,
    IReadOnlyList<Entry>? Entries = null,
    IReadOnlyList<Objection>? Raised = null,
    Verdict? Verdict = null,
    int Seed = 0,
    bool IsHeardOut = false,
    bool IsSpeaking = false,
    bool IsCut = false,
    DateTimeOffset Latest = default)
{
    public IReadOnlyList<Juror> Jury => Jurors ?? [];

    public IReadOnlyList<Entry> Record => Entries ?? [];

    public IReadOnlyList<Objection> Objections => Raised ?? [];

    public Step? Step => Phase == Phase.Running && At >= 0 && At < Rules.Order.Count ? Rules.Order[At] : null;

    public Party? PartyOf(Side side) => side == Side.Claim ? Claimant : Defendant;

    /// <returns>The side that a person is a party of, or null for a juror and for somebody who only watches.</returns>
    public Side? SideOf(string userId) =>
        userId.Length == 0 ? null : Claimant?.UserId == userId ? Side.Claim : Defendant?.UserId == userId ? Side.Defence : null;

    public Juror? JurorOf(string userId) => Jury.FirstOrDefault(j => !j.IsCharacter && j.Id == userId);

    public bool IsSeated(string userId) => SideOf(userId) != null || JurorOf(userId) != null;

    public IEnumerable<string> SeatedNames => new[] { Claimant, Defendant }.OfType<Party>().Where(p => !p.IsHouse).Select(p => p.Name).Concat(Jury.Where(j => !j.IsCharacter).Select(j => j.Name));
}

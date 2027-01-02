/// <summary>The numbers that decide how a job feels. A remixer changes these first.</summary>
public static class Feel
{
    /// <summary>Metres a second. Tiptoeing is silent.</summary>
    public const float Tiptoe = 2.5f;
    public const float Run = 4.7f;

    /// <summary>How far a guard hears running and whistling, in metres.</summary>
    public const float RunIsHeard = 6;
    public const float WhistleIsHeard = 10;
    public const float LiftIsHeard = 11;
    public const float MeowIsHeard = 7;
    public const float LockIsHeard = 3.5f;

    public const float GuardWalks = 1.25f;
    public const float GuardHurries = 2;
    public const float GuardRuns = 4.05f;
    public const float GuardTurns = 3.4f;

    /// <summary>How far a guard sees somebody in the dark and in full light.</summary>
    public const float SeesInDark = 2.1f;
    public const float SeesInLight = 8.2f;

    /// <summary>Half of the angle that a guard sees, in radians.</summary>
    public const float HalfCone = 0.62f;

    /// <summary>A guard notices somebody within this many metres from any side.</summary>
    public const float Bumps = 0.85f;

    /// <summary>What a second in plain sight adds to being noticed, far away and close by. At 1 the guard has seen the sneaker.</summary>
    public const float NoticesFar = 0.4f;
    public const float NoticesClose = 2.1f;
    public const float Forgets = 0.22f;
    public const float Wonders = 0.4f;

    /// <summary>How fast the rest of the night goes by during a talk.</summary>
    public const float TalkSlows = 0.08f;

    public const float SecondsToAnswer = 50;
    public const float SecondsToPick = 4;
    public const float SecondsOnStairs = 1.1f;
    public const float SecondsInLift = 2.4f;
    public const float SecondsOfDarkness = 14;

    /// <summary>Seconds until a guard's radio call reaches the others.</summary>
    public const float RadioTakes = 7;

    /// <summary>A guard who believed a story leaves the sneaker alone this long.</summary>
    public const float Pass = 40;
    public const float CrewWaits = 5;
    public const int WalksToTheDoor = 3;
}

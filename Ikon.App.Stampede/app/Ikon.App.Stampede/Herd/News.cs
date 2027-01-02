/// <summary>Something that happened in the game, which the commentator may talk about. The rules find these, and no AI does.</summary>
public enum What
{
    /// <summary>A: animals in the herd.</summary>
    HerdGrew,

    /// <summary>A: the kind of round. B: its number, from 1.</summary>
    RoundOpens,

    /// <summary>A: the number of the gate, from 1. B: how many in a row.</summary>
    GatePassed,

    /// <summary>A: the number of the gate, from 1.</summary>
    GateMissed,

    /// <summary>A: gates passed. B: gates in all.</summary>
    RunDone,

    /// <summary>A: the side that is ahead now.</summary>
    RopeLead,

    /// <summary>A: the side that has nearly won.</summary>
    RopeNear,

    /// <summary>A: the side. B: seconds it took.</summary>
    RopeWon,

    RopeDraw,

    /// <summary>A: per cent of the herd on the beat so far.</summary>
    BeatTogether,

    BeatDark,

    /// <summary>A: per cent of the herd that kept the beat without hearing it.</summary>
    BeatBack,

    /// <summary>A: per cent of the herd on the beat over the round. B: the best team.</summary>
    BeatDone,

    /// <summary>A: the team. B: its place, from 1. C: seconds it took.</summary>
    MusterLocked,

    /// <summary>A: teams that came together.</summary>
    MusterDone,

    /// <summary>A: the team in front. B: by how many points. C: rounds left.</summary>
    Standings,

    /// <summary>A: the team that won, or -1 when two share the top. B: by how many points.</summary>
    Winner,
}

/// <param name="A">See <see cref="What"/> for the numbers of each kind.</param>
public readonly record struct News(What What, int A = 0, int B = 0, int C = 0);

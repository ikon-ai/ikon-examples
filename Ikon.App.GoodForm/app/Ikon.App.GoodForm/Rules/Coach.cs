public enum CueKind
{
    /// <summary>The body is in the picture: reps count from now.</summary>
    Ready,

    /// <summary>The body is in the picture again.</summary>
    Back,

    /// <summary>A rep without anything to say about it. Its number is said.</summary>
    Count,

    /// <summary>One thing to change.</summary>
    Fix,

    /// <summary>What was asked for has been changed.</summary>
    Fixed,
    NotCounted,
    Lost,
    Hidden,
    HoldStart,

    /// <summary>A stretch of a hold without anything to say about it. The seconds are said.</summary>
    HoldTime,
}

/// <param name="Number">The rep, or the whole seconds a hold has lasted.</param>
public sealed record Cue(CueKind Kind, Fault? Fault = null, int Number = 0);

/// <summary>Chooses what the coach says: one thing at a time, and the same thing not rep after rep.</summary>
public sealed class Coach
{
    /// <summary>A fault this bad is said again at once.</summary>
    public const double TooBadToWait = 0.7;

    private readonly bool _isHold;
    private Fault? _asked;
    private bool _hasWaited;
    private double _held;

    public Coach(Movement movement)
    {
        _isHold = MoveRules.Of(movement).IsHold;
    }

    public Cue? On(Happened happened) => happened switch
    {
        GotReady ready => new Cue(ready.IsFirst ? CueKind.Ready : CueKind.Back),
        NotCounted => new Cue(CueKind.NotCounted),
        LostRep => new Cue(CueKind.Lost),
        WentHidden => new Cue(CueKind.Hidden),
        HoldBegan => new Cue(CueKind.HoldStart),
        RepDone done => AfterRep(done.Rep),
        _ => null,
    };

    private Cue AfterRep(Rep rep)
    {
        // A hold is told the seconds it has lasted, in whole seconds as the page counts them. Its last piece may be a short one
        _held += rep.Seconds;
        var number = _isHold ? (int)Math.Floor(_held + 0.001) : rep.No;
        var quiet = new Cue(_isHold ? CueKind.HoldTime : CueKind.Count, Number: number);

        if (rep.Faults.Count == 0)
        {
            var wasAsked = _asked != null;
            (_asked, _hasWaited) = (null, false);
            return wasAsked ? new Cue(CueKind.Fixed, Number: number) : quiet;
        }

        // The first fault of a rep is the one that matters most
        var top = rep.Faults[0];

        // Somebody who was just told gets one rep to work on it before they hear it again
        if (top.Fault == _asked && !_hasWaited && top.Severity < TooBadToWait)
        {
            _hasWaited = true;
            return quiet;
        }

        (_asked, _hasWaited) = (top.Fault, false);
        return new Cue(CueKind.Fix, top.Fault, number);
    }
}

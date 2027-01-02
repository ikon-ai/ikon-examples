/// <summary>Chooses when to say something on the way down: soon after something has to change, never on top of the last words, and not about what the pilot is doing already.</summary>
public sealed class Coach(Landing landing)
{
    private const double BetweenWords = 3.4;
    private const double BetweenPraise = 8;
    private const double BetweenSame = 6.5;

    // Words reach the pilot this many seconds after they are chosen, so they have to suit where the aeroplane is then
    private const float Voice = 2.5f;

    // At this many degrees a second somebody is turning
    private const float Turning = 4;

    private Step? _said;
    private double _saidAt = double.NegativeInfinity;
    private bool _isFinal;
    private Fix? _before;

    public Landing Landing { get; } = landing;

    /// <summary>The newest step, said or not.</summary>
    public Step? Now { get; private set; }

    /// <returns>What to say now, or null to stay quiet.</returns>
    public Step? Watch(Fix fix, double now)
    {
        if (_before is { } before && fix.At <= before.At)
        {
            return null;
        }

        var rate = _before is { } last ? Geo.Turn(last.Yaw, fix.Yaw) / (float)Math.Max(0.01, fix.At - last.At) : 0;
        _before = fix;
        var isTurning = Now is { } then && MathF.Abs(rate) > Turning && MathF.Sign(rate) == MathF.Sign(Geo.Turn(fix.Yaw, then.Heading));
        var step = Approach.Next(Ahead(fix), Landing, _isFinal, isTurning);
        _isFinal = step.IsFinal;
        Now = step;
        var since = now - _saidAt;

        // The last metres are short, so these words come at once
        if (step.Advice is Advice.LiftNose or Advice.GoAround or Advice.Higher && _said?.Advice != step.Advice && since > 1.2)
        {
            return Say(step, now);
        }

        if (since < BetweenWords || step.ToGo < 60 && step.Advice != Advice.Turn)
        {
            return null;
        }

        var isDoingIt = step.Advice switch
        {
            Advice.Turn => MathF.Abs(rate) > Turning && MathF.Sign(rate) == MathF.Sign(Geo.Turn(fix.Yaw, step.Heading)),
            Advice.Lower => fix.Climb < -5,
            Advice.Higher => fix.Climb > 1.5f,
            Advice.Slower => fix.Throttle < 0.3f,
            _ => false,
        };

        var isSame = _said is { } said && said.Advice == step.Advice && MathF.Abs(Geo.Turn(said.Heading, step.Heading)) < 15;

        // "Higher" near the runway holds only until it has helped, and the pilot climbs on until somebody says so
        var isEnough = step.IsFinal && step.Advice == Advice.Good && _said?.Advice == Advice.Higher;
        var wait = isEnough ? BetweenWords : step.Advice is Advice.Good or Advice.Straight ? BetweenPraise : isSame ? BetweenSame : BetweenWords;
        return isDoingIt || (isSame || step.Advice is Advice.Good or Advice.Straight) && since < wait ? null : Say(step, now);
    }

    private static Fix Ahead(Fix fix)
    {
        var (x, z) = Geo.Ahead(fix.X, fix.Z, fix.Yaw, fix.Speed * Voice);
        return fix with { X = x, Z = z, Y = fix.Y + fix.Climb * Voice };
    }

    private Step Say(Step step, double now)
    {
        (_said, _saidAt) = (step, now);
        return step;
    }
}

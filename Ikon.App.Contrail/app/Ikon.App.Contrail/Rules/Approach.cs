/// <summary>What a pilot should do next on the way to a runway.</summary>
public enum Advice
{
    Turn,
    Straight,
    Lower,
    Higher,
    Slower,
    Good,
    LiftNose,
    GoAround,
}

/// <param name="Heading">The way to fly now, for <see cref="Advice.Turn"/> and <see cref="Advice.Straight"/>.</param>
/// <param name="ToGo">Metres to the runway.</param>
public readonly record struct Step(Advice Advice, float Heading, float ToGo, bool IsFinal);

/// <summary>Talks somebody down: from where they really are to the one thing to do next.</summary>
public static class Approach
{
    public const float GateDistance = 1500;

    // Metres down for each metre forward. Steeper than a real approach, because the way is short
    private const float Slope = 0.09f;

    // The way down ends this far along the runway, so that somebody who is a little low still reaches it
    private const float Inside = 140;

    private const float FinalSpeed = 47;

    // Somebody who comes to the beginning of the way down lower and slower than this has time to look at the runway
    private const float GateHeight = 175;
    private const float GateSpeed = 50;

    /// <param name="isTurning">The pilot is turning the right way already, so there is time for the next word.</param>
    /// <param name="wasFinal">Whether the last step was on the straight way down, so that a small swerve does not send somebody back to its beginning.</param>
    public static Step Next(Fix fix, Landing landing, bool wasFinal, bool isTurning = false)
    {
        var (along, beside) = landing.Airfield.From(fix.X, fix.Z, landing.Heading);
        var toGo = -along - landing.Airfield.Length / 2;
        var height = fix.Y - landing.Airfield.Height;
        var wide = wasFinal ? 0.8f : 0.42f;
        // Somebody who floats low over the runway is about to land, however far along they are
        var isAhead = toGo > -landing.Airfield.Length * (height < 14 ? 1f : 0.7f);
        var isFinal = isAhead && toGo < GateDistance * (wasFinal ? 2f : 1.25f) && MathF.Abs(beside) < 60 + MathF.Max(0, toGo) * wide && MathF.Abs(Geo.Turn(fix.Yaw, landing.Heading)) < (wasFinal ? 80 : 60);

        if (!isFinal)
        {
            return ToGate(fix, landing, toGo, beside, isTurning);
        }

        // Too high over the runway to come down on it
        if (toGo < 350 && height > 65 + MathF.Max(0, toGo) * 0.3f)
        {
            return new Step(Advice.GoAround, landing.Heading, toGo, false);
        }

        // Steers towards the middle line, more sharply near the runway
        var aim = Geo.Whole(landing.Heading - Math.Clamp(beside * (toGo > 700 ? 0.14f : 0.3f), -32, 32));
        var turn = Geo.Turn(fix.Yaw, aim);

        if (MathF.Abs(turn) > (toGo > 500 ? 11 : 7) && height > 6)
        {
            return new Step(Advice.Turn, aim, toGo, true);
        }

        if (toGo < 90 && height < 16)
        {
            return new Step(Advice.LiftNose, landing.Heading, toGo, true);
        }

        var ideal = (MathF.Max(0, toGo) + Inside) * Slope;
        var isFast = fix.Speed > FinalSpeed && toGo < 1100;

        // Coming down already, so the next thing is the speed
        if (isFast && fix.Climb < -5)
        {
            return new Step(Advice.Slower, aim, toGo, true);
        }
        return height > ideal * 1.3f + 8 ? new Step(Advice.Lower, aim, toGo, true)
            : height < ideal * 0.65f - 3 ? new Step(Advice.Higher, aim, toGo, true)
            : isFast ? new Step(Advice.Slower, aim, toGo, true)
            : new Step(Advice.Good, aim, toGo, true);
    }

    /// <summary>First to where the straight way down begins, and around the runway for somebody who comes from the wrong side.</summary>
    private static Step ToGate(Fix fix, Landing landing, float toGo, float beside, bool isTurning)
    {
        var (x, z) = landing.Gate;
        var toGate = fix.DistanceTo(x, z);
        float heading;

        if (toGo > 750 && MathF.Abs(beside) < 520)
        {
            // Out here and near the middle line it is time to turn in, whichever way the nose points
            heading = Geo.Whole(landing.Heading - Math.Clamp(beside * 0.13f, -60, 60));
        }
        else if (toGo < GateDistance * 0.55f)
        {
            // Past the runway or beside it: back along its side first, far enough out for the turn
            var side = beside >= 0 ? 1 : -1;
            (x, z) = Geo.Ahead(x, z, landing.Heading + 90, side * 700);
            heading = Geo.Bearing(fix.X, fix.Z, x, z);
            toGate = fix.DistanceTo(x, z);
        }
        else
        {
            heading = Geo.Bearing(fix.X, fix.Z, x, z);
        }

        var turn = Geo.Turn(fix.Yaw, heading);
        var isHigh = fix.Y - landing.Airfield.Height > GateHeight + toGate * 0.05f;
        var isFast = toGate < 1300 && fix.Speed > GateSpeed;
        var advice = MathF.Abs(turn) > 14 && !(isTurning && (isHigh || isFast)) ? Advice.Turn
            : isHigh ? Advice.Lower
            : isFast ? Advice.Slower
            : Advice.Straight;
        return new Step(advice, heading, toGate + GateDistance, false);
    }
}

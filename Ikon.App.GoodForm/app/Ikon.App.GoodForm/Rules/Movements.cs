public enum Movement
{
    Squat,
    Lunge,
    PushUp,
    Plank,
    Reach,
}

/// <summary>What can be wrong with a rep. The names are kept with saved sets, so a name is never given a new meaning.</summary>
public enum Fault
{
    /// <summary>The rep counted, but did not go as far as a full one.</summary>
    Shallow,
    KneesIn,
    ChestDown,
    KneeForward,
    HipsSag,
    HipsHigh,
    ElbowsOut,
    ElbowsBent,
    BackArch,
    Uneven,
}

/// <summary>From where a thing can be judged. Depth is what a single camera knows least about, so what happens toward the camera is not judged.</summary>
public enum Plane
{
    Any,

    /// <summary>Across the body, such as knees moving toward each other. The person must be turned toward the camera at least a little.</summary>
    Across,

    /// <summary>Forward and backward, such as leaning. The person must be turned at least a little to the side.</summary>
    Along,
}

/// <summary>Over which part of a rep a thing is measured.</summary>
public enum Zone
{
    /// <summary>The deepest part: the frames within 15% of the rep's farthest point.</summary>
    Deep,

    /// <summary>The whole rep: the mean of the worst fifth of its frames.</summary>
    Whole,
}

/// <summary>One thing the rules look for in a rep.</summary>
/// <param name="Weight">Points a rep loses for it at its worst. Half of them are lost as soon as it is there.</param>
/// <param name="Limit">The measure from which it is a fault.</param>
/// <param name="Full">The measure at which it costs its full weight.</param>
/// <param name="Measure">The measure in one frame, given that frame and the last frame at rest before the rep. Null when it can't be seen.</param>
/// <param name="Marks">The joints the page colours while it happens.</param>
public sealed record Check(Fault Fault, double Weight, double Limit, double Full, Zone Zone, Plane Plane, Func<Pose, Pose, double?> Measure, Joint[] Marks)
{
    /// <summary>How bad a measure is, from 0 (fine) to 1.</summary>
    public double Severity(double measure) => Math.Clamp((measure - Limit) / (Full - Limit), 0, 1);

    /// <summary>Whether it can be judged with the person turned as they are. With one side of the body hidden they are taken to be side-on.</summary>
    public bool CanJudge(double? facing) => Plane switch
    {
        Plane.Across => facing >= MoveRules.TurnedEnough,
        Plane.Along => facing is null || facing <= MoveRules.FacingTooMuch,
        _ => true,
    };
}

/// <summary>An angle the page draws on the body. The joints are those of the left side, and the right side is drawn the same way.</summary>
/// <param name="Warns">The faults that colour it.</param>
public sealed record ShownAngle(string Name, Joint A, Joint At, Joint C, Fault[] Warns);

/// <summary>Everything about one movement.</summary>
/// <param name="Travel">How far into the movement a pose is, in degrees: 0 at rest.</param>
/// <param name="Begin">The travel at which a rep has begun.</param>
/// <param name="Back">The travel under which the rep is over.</param>
/// <param name="Counts">The farthest point a rep must reach to count.</param>
/// <param name="Clean">The farthest point of a full rep.</param>
/// <param name="IsHold">It is held and timed, not repeated.</param>
/// <param name="Stands">It starts standing upright, which shows the rules which way is up.</param>
public sealed record MoveSpec(
    Movement Movement, string Name, Func<Pose, double?> Travel, double Begin, double Back, double Counts, double Clean,
    IReadOnlyList<Check> Checks, IReadOnlyList<ShownAngle> Angles, bool IsHold = false, bool Stands = true)
{
    /// <summary>The most points lost for a rep that counted without being a full one. Half of them are lost as soon as it falls short.</summary>
    public const double ShallowWeight = 15;

    public Check? CheckOf(Fault fault) => Checks.FirstOrDefault(c => c.Fault == fault);

    /// <summary>The faults in the order they matter when two are equally bad: what can hurt comes before what only makes the rep easier.</summary>
    public IEnumerable<Fault> Faults => Checks.Select(c => c.Fault).Append(Fault.Shallow).Where(f => !IsHold || f != Fault.Shallow);
}

/// <summary>
/// The rules of each movement. This is the place to tune them.
/// The pose model bends a deep knee less than the body does: on a recording of squats to thighs level, seen from the side, it gave about 113 degrees
/// at the knee where the picture showed 98. The depths a rep must reach are set for what the model gives, not for what a protractor would.
/// Its foot points are too unsteady to tell a lifted heel from a flat one (flat feet read as lifted on the same recording), so heels are not judged.
/// </summary>
public static class MoveRules
{
    /// <summary>Turned toward the camera at least this much (the cosine of 60 degrees), things across the body are judged.</summary>
    public const double TurnedEnough = 0.5;

    /// <summary>Facing the camera more squarely than this (the cosine of 30 degrees), leaning forward and back is not judged.</summary>
    public const double FacingTooMuch = 0.87;

    /// <summary>A hold is cut into pieces of this many seconds, and each is judged like a rep.</summary>
    public const double HoldPiece = 5;

    private static readonly Joint[] Knees = [Joint.LKnee, Joint.RKnee];
    private static readonly Joint[] Chest = [Joint.LShoulder, Joint.RShoulder, Joint.LHip, Joint.RHip];
    private static readonly Joint[] HipJoints = [Joint.LHip, Joint.RHip];
    private static readonly Joint[] Elbows = [Joint.LElbow, Joint.RElbow];

    private static readonly MoveSpec Squat = new(
        Movement.Squat, "Squat",
        Travel: p => 180 - Pose.Mean(p.KneeAngle),
        Begin: 35, Back: 25, Counts: 55, Clean: 64,
        Checks:
        [
            new Check(Fault.KneesIn, 30, 0.10, 0.30, Zone.Deep, Plane.Across, (p, _) => Pose.Worst(p.KneeInward), Knees),
            new Check(Fault.ChestDown, 20, 50, 70, Zone.Deep, Plane.Along, (p, _) => p.Lean, Chest),
        ],
        Angles:
        [
            new ShownAngle("Knee", Joint.LHip, Joint.LKnee, Joint.LAnkle, [Fault.Shallow, Fault.KneesIn]),
            new ShownAngle("Hip", Joint.LShoulder, Joint.LHip, Joint.LKnee, [Fault.ChestDown]),
        ]);

    private static readonly MoveSpec Lunge = new(
        Movement.Lunge, "Lunge",
        Travel: p => 180 - Pose.Mean(p.KneeAngle),
        Begin: 30, Back: 22, Counts: 55, Clean: 66,
        Checks:
        [
            new Check(Fault.KneesIn, 30, 0.10, 0.30, Zone.Deep, Plane.Across, (p, _) => FrontLeg(p) is { } front ? p.KneeInward(front) : null, Knees),
            new Check(Fault.KneeForward, 20, 0.10, 0.40, Zone.Deep, Plane.Along, (p, _) => FrontLeg(p) is { } front ? p.KneePastToes(front) : null, Knees),
            new Check(Fault.ChestDown, 20, 25, 45, Zone.Deep, Plane.Along, (p, _) => p.Lean, Chest),
        ],
        Angles:
        [
            new ShownAngle("Knee", Joint.LHip, Joint.LKnee, Joint.LAnkle, [Fault.Shallow, Fault.KneesIn, Fault.KneeForward]),
            new ShownAngle("Hip", Joint.LShoulder, Joint.LHip, Joint.LKnee, [Fault.ChestDown]),
        ]);

    private static readonly MoveSpec PushUp = new(
        Movement.PushUp, "Push-up",
        Travel: p => InPlank(p, isOnHands: true) ? 180 - Pose.Mean(p.ElbowAngle) : null,
        Begin: 30, Back: 22, Counts: 58, Clean: 70,
        Checks:
        [
            new Check(Fault.HipsSag, 30, 12, 30, Zone.Whole, Plane.Along, (p, _) => p.Sag, HipJoints),
            new Check(Fault.HipsHigh, 20, 14, 32, Zone.Whole, Plane.Along, (p, _) => -p.Sag, HipJoints),
            new Check(Fault.ElbowsOut, 20, 65, 88, Zone.Deep, Plane.Across, (p, _) => Pose.Worst(p.ArmFromBody), Elbows),
        ],
        Angles:
        [
            new ShownAngle("Elbow", Joint.LShoulder, Joint.LElbow, Joint.LWrist, [Fault.Shallow, Fault.ElbowsOut]),
            new ShownAngle("Body", Joint.LShoulder, Joint.LHip, Joint.LAnkle, [Fault.HipsSag, Fault.HipsHigh]),
        ],
        Stands: false);

    private static readonly MoveSpec Plank = new(
        Movement.Plank, "Plank",
        Travel: p => InPlank(p, isOnHands: false) ? 0 : null,
        Begin: 0, Back: 0, Counts: 0, Clean: 0,
        Checks:
        [
            new Check(Fault.HipsSag, 35, 10, 28, Zone.Whole, Plane.Along, (p, _) => p.Sag, HipJoints),
            new Check(Fault.HipsHigh, 25, 12, 30, Zone.Whole, Plane.Along, (p, _) => -p.Sag, HipJoints),
        ],
        Angles:
        [
            new ShownAngle("Body", Joint.LShoulder, Joint.LHip, Joint.LAnkle, [Fault.HipsSag, Fault.HipsHigh]),
            new ShownAngle("Shoulder", Joint.LHip, Joint.LShoulder, Joint.LElbow, []),
        ],
        IsHold: true, Stands: false);

    private static readonly MoveSpec Reach = new(
        Movement.Reach, "Overhead reach",
        Travel: p => Pose.Mean(p.ArmRaise),
        Begin: 50, Back: 35, Counts: 145, Clean: 158,
        Checks:
        [
            new Check(Fault.BackArch, 30, 7, 18, Zone.Deep, Plane.Along, (p, rest) => p.LeanBack - rest.LeanBack, Chest),
            new Check(Fault.ElbowsBent, 20, 25, 60, Zone.Deep, Plane.Any, (p, _) => Pose.Worst(s => 180 - p.ElbowAngle(s)), Elbows),
            new Check(Fault.Uneven, 20, 12, 30, Zone.Deep, Plane.Any, (p, _) => p.ArmRaise(Side.Left) is { } left && p.ArmRaise(Side.Right) is { } right ? Math.Abs(left - right) : null, [Joint.LWrist, Joint.RWrist]),
        ],
        Angles:
        [
            new ShownAngle("Shoulder", Joint.LHip, Joint.LShoulder, Joint.LWrist, [Fault.Shallow, Fault.Uneven, Fault.BackArch]),
            new ShownAngle("Elbow", Joint.LShoulder, Joint.LElbow, Joint.LWrist, [Fault.ElbowsBent]),
        ]);

    public static IReadOnlyList<MoveSpec> All { get; } = [Squat, Lunge, PushUp, Plank, Reach];

    public static MoveSpec Of(Movement movement) => All.First(m => m.Movement == movement);

    /// <summary>Whether somebody stands upright with straight legs, which is when the rules learn which way is up.</summary>
    public static bool IsTall(Pose pose) =>
        Pose.Mean(pose.KneeAngle) > 165 && Pose.Mean(s => pose.Angle(Pose.Shoulder(s), Pose.Hip(s), Pose.Knee(s))) > 160;

    private static Side? FrontLeg(Pose pose) => pose.RearLeg is { } rear ? (rear == Side.Left ? Side.Right : Side.Left) : null;

    /// <summary>Whether the body is in the position of a plank or a push-up: nearly level, legs straight, and the arms under the shoulders. Standing with the arms held out is not it.</summary>
    /// <param name="isOnHands">On the hands, as in a push-up, where the hips may bend more on the way.</param>
    private static bool InPlank(Pose pose, bool isOnHands)
    {
        if (pose.Trunk is not { } trunk || Pose.Mean(pose.KneeAngle) is not { } knees || Pose.Mean(pose.BodyLine) is not { } line || Pose.Mean(pose.ArmFromBody) is not { } arms)
        {
            return false;
        }

        // The trunk of somebody on the floor points along it. The camera may be tipped, so this is loose
        var isLevel = Math.Abs(trunk.Dot(Vec3.PictureUp)) < 0.7;
        return isLevel && knees > 140 && line > (isOnHands ? 125 : 135) && arms is > 20 and < 130;
    }
}

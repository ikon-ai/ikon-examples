/// <summary>One rep of a made-up body. Each fault is given from 0 (not there) to 1 (plainly there).</summary>
/// <param name="Depth">How far it goes: 1 is a full rep, 0.5 half of one.</param>
/// <param name="Seconds">How long it takes from start to back at rest.</param>
public sealed record RepPlan(
    double Depth = 1, double Seconds = 2.6, double KneesIn = 0, double ChestDown = 0, double KneeForward = 0,
    double HipsSag = 0, double HipsHigh = 0, double ElbowsOut = 0, double ElbowsBent = 0, double BackArch = 0, double Uneven = 0);

/// <summary>How the made-up camera sees the made-up body.</summary>
/// <param name="Turn">Degrees the person is turned away from the usual view: facing the camera for a standing movement, side-on for one on the floor.</param>
/// <param name="Tip">Degrees the camera is tipped back, as a phone leaning on a wall is.</param>
/// <param name="Noise">The tracker's jitter in millimetres. It is twice as large toward the camera, where a tracker knows least.</param>
/// <param name="HidesFar">The far side's joints count as hidden, as when somebody stands exactly side-on.</param>
public sealed record FigureView(double Turn = 35, double Tip = 0, double Noise = 5, int Seed = 1, bool HidesFar = false);

/// <summary>
/// A body made of sticks of an adult's lengths that does the five movements, for the sample sets and for the tests of the rules.
/// It is drawn up from joint angles, not recorded from a person: the limbs keep their lengths and the feet stay on the floor, and nothing else about it is real.
/// </summary>
public static class Figure
{
    public const double Fps = 30;

    private const double Shin = 0.43;
    private const double Thigh = 0.45;
    private const double Leg = Shin + Thigh;
    private const double TrunkLength = 0.50;
    private const double UpperArm = 0.30;
    private const double Forearm = 0.27;
    private const double HipHalf = 0.12;
    private const double ShoulderHalf = 0.19;
    private const double AnkleHeight = 0.08;
    private const double ToeAhead = 0.17;
    private const double HeelBehind = 0.06;

    // The made-up world: X to the person's left when they face the camera, Y up, Z toward the camera
    private static readonly Vec3 X = new(1, 0, 0);
    private static readonly Vec3 Y = new(0, 1, 0);
    private static readonly Vec3 Z = new(0, 0, 1);

    /// <summary>A whole set: a moment at rest, the reps with a breath between them, and a moment at rest.</summary>
    public static List<Frame> Set(Movement movement, IEnumerable<RepPlan> reps, FigureView? view = null, double restBefore = 1.2, double restBetween = 0.7, double restAfter = 1.0)
    {
        view ??= Usual(movement);
        var poses = new List<Vec3[]>();
        var count = 0;
        Rest(poses, movement, restBefore);

        foreach (var rep in reps)
        {
            var frames = (int)Math.Round(rep.Seconds * Fps);

            for (var i = 0; i < frames; i++)
            {
                poses.Add(Build(movement, rep, Course(i / (double)frames) * rep.Depth, count % 2 == 0));
            }

            count++;
            Rest(poses, movement, restBetween);
        }

        Rest(poses, movement, restAfter - restBetween);
        return Seen(poses, view);
    }

    /// <summary>A hold of some seconds, after getting into position.</summary>
    /// <param name="at">The faults at each second of the hold.</param>
    public static List<Frame> Hold(double seconds, Func<double, RepPlan> at, FigureView? view = null)
    {
        view ??= Usual(Movement.Plank);
        var poses = new List<Vec3[]>();

        for (var i = 0; i < seconds * Fps; i++)
        {
            poses.Add(Build(Movement.Plank, at(i / Fps), 0, true));
        }

        return Seen(poses, view);
    }

    /// <summary>The view the sample sets are seen from: turned so that both what happens across the body and what happens along it can be judged.</summary>
    public static FigureView Usual(Movement movement) => new(Turn: MoveRules.Of(movement).Stands ? 35 : 40);

    /// <summary>How far into a rep the body is at each share of its time: down, a short stop, and up in the same time as down.</summary>
    private static double Course(double share)
    {
        const double Down = 0.46;
        const double Stop = 0.08;
        var u = share < Down ? share / Down : share < Down + Stop ? 1 : 1 - (share - Down - Stop) / (1 - Down - Stop);
        return u * u * (3 - 2 * u);
    }

    private static void Rest(List<Vec3[]> poses, Movement movement, double seconds)
    {
        for (var i = 0; i < seconds * Fps; i++)
        {
            poses.Add(Build(movement, new RepPlan(), 0, true));
        }
    }

    private static Vec3[] Build(Movement movement, RepPlan rep, double u, bool isLeftFirst) => movement switch
    {
        Movement.Squat => Squat(rep, u),
        Movement.Lunge => Lunge(rep, u, isLeftFirst),
        Movement.PushUp => OnFloor(rep, u, isOnHands: true),
        Movement.Plank => OnFloor(rep, 0, isOnHands: false),
        _ => Reach(rep, u),
    };

    private static double Rad(double degrees) => degrees * Math.PI / 180;

    /// <summary>The joint between two bones, given both ends and the way it points.</summary>
    private static Vec3 Bend(Vec3 from, Vec3 to, double first, double second, Vec3 toward)
    {
        var along = (to - from).Unit;
        var reach = Math.Clamp((to - from).Length, Math.Abs(first - second) + 1e-6, first + second - 1e-6);
        var x = (first * first - second * second + reach * reach) / (2 * reach);
        var h = Math.Sqrt(Math.Max(0, first * first - x * x));
        var out_ = (toward - along * toward.Dot(along)).Unit;
        return from + along * x + out_ * h;
    }

    private static void Set(Vec3[] joints, Joint joint, Vec3 at) => joints[(int)joint] = at;

    /// <summary>A foot whose toes stay where they are while the heel lifts.</summary>
    private static void Foot(Vec3[] joints, Side side, Vec3 toe, Vec3 ahead, double liftDegrees)
    {
        var (c, s) = (Math.Cos(Rad(liftDegrees)), Math.Sin(Rad(liftDegrees)));
        var heelBack = ToeAhead + HeelBehind;
        Set(joints, Pose.Toe(side), toe);
        Set(joints, Pose.Heel(side), toe - ahead * (heelBack * c) + Y * (heelBack * s));
        Set(joints, Pose.Ankle(side), toe - ahead * (ToeAhead * c - AnkleHeight * s) + Y * (AnkleHeight * c + ToeAhead * s));
    }

    private static void TrunkAndHead(Vec3[] joints, Vec3 hips, Vec3 trunk, Vec3 left, Vec3 front)
    {
        var shoulders = hips + trunk * TrunkLength;
        Set(joints, Joint.LHip, hips + left * HipHalf);
        Set(joints, Joint.RHip, hips - left * HipHalf);
        Set(joints, Joint.LShoulder, shoulders + left * ShoulderHalf);
        Set(joints, Joint.RShoulder, shoulders - left * ShoulderHalf);
        Set(joints, Joint.Nose, shoulders + trunk * 0.2 + front * 0.09);
    }

    private static void Arm(Vec3[] joints, Side side, Vec3 wrist, Vec3 elbowToward)
    {
        var shoulder = joints[(int)Pose.Shoulder(side)];
        Set(joints, Pose.Wrist(side), wrist);
        Set(joints, Pose.Elbow(side), Bend(shoulder, wrist, UpperArm, Forearm, elbowToward));
    }

    private static Vec3[] Squat(RepPlan rep, double u)
    {
        var joints = new Vec3[Frame.Count];
        var flex = 97 * u;
        var shinTilt = Math.Min(0.36 * flex, 34);
        var thighTilt = flex - shinTilt;

        foreach (var side in new[] { Side.Left, Side.Right })
        {
            var outward = side == Side.Left ? X : X * -1;
            var ahead = (Z * Math.Cos(Rad(12)) + outward * Math.Sin(Rad(12))).Unit;
            Foot(joints, side, outward * 0.19 + ahead * ToeAhead, ahead, 0);
        }

        var ankles = (joints[(int)Joint.LAnkle] + joints[(int)Joint.RAnkle]) / 2;
        var hips = new Vec3(0, ankles.Y + Shin * Math.Cos(Rad(shinTilt)) + Thigh * Math.Cos(Rad(thighTilt)), ankles.Z + Shin * Math.Sin(Rad(shinTilt)) - Thigh * Math.Sin(Rad(thighTilt)));
        var lean = Rad(0.8 * shinTilt + 4 * u + 34 * rep.ChestDown * u);
        var trunk = Z * Math.Sin(lean) + Y * Math.Cos(lean);
        TrunkAndHead(joints, hips, trunk, X, Z);

        foreach (var side in new[] { Side.Left, Side.Right })
        {
            var outward = side == Side.Left ? X : X * -1;

            // A knee that falls inward points across the body and not over the foot
            var points = Rad(12 - 55 * rep.KneesIn * u);
            Set(joints, Pose.Knee(side), Bend(joints[(int)Pose.Hip(side)], joints[(int)Pose.Ankle(side)], Thigh, Shin, Z * Math.Cos(points) + outward * Math.Sin(points)));
            var raise = Rad(15 + 65 * u);
            Arm(joints, side, joints[(int)Pose.Shoulder(side)] + (Y * -Math.Cos(raise) + Z * Math.Sin(raise)) * 0.55, Y * -1);
        }

        return joints;
    }

    private static Vec3[] Lunge(RepPlan rep, double u, bool isLeftFront)
    {
        var joints = new Vec3[Frame.Count];
        var (front, rear) = isLeftFront ? (Side.Left, Side.Right) : (Side.Right, Side.Left);

        // Knees bend fastest at the start of a drop, so the hips sink slowly at first and the knees bend evenly over the rep
        var v = u * u;

        // Too short a step puts the knee out over the toes
        var step = 1.0 - 0.40 * rep.KneeForward;
        var hips = new Vec3(0, AnkleHeight + Leg - 0.001 - 0.44 * v, v * (0.58 - 0.04 * rep.KneeForward));
        var lean = Rad(4 + 4 * u + 40 * rep.ChestDown * u);
        TrunkAndHead(joints, hips, Z * Math.Sin(lean) + Y * Math.Cos(lean), X, Z);

        foreach (var side in new[] { front, rear })
        {
            var outward = side == Side.Left ? X : X * -1;
            var isFront = side == front;
            var toe = outward * 0.11 + Z * (isFront ? ToeAhead + step * v : ToeAhead);
            Foot(joints, side, toe, Z, isFront ? 0 : 62 * v);
            var points = isFront ? Rad(-50 * rep.KneesIn * u) : 0;
            Set(joints, Pose.Knee(side), Bend(joints[(int)Pose.Hip(side)], joints[(int)Pose.Ankle(side)], Thigh, Shin, Z * Math.Cos(points) + outward * Math.Sin(points)));

            // Hands on the hips
            Arm(joints, side, joints[(int)Pose.Hip(side)] + outward * 0.06 + Z * 0.04, outward - Z);
        }

        return joints;
    }

    /// <summary>A push-up or a plank on the forearms, with the head toward X.</summary>
    private static Vec3[] OnFloor(RepPlan rep, double u, bool isOnHands)
    {
        var joints = new Vec3[Frame.Count];
        var elbow = 172 - 92 * u;
        var arm = isOnHands ? Math.Sqrt(UpperArm * UpperArm + Forearm * Forearm - 2 * UpperArm * Forearm * Math.Cos(Rad(elbow))) : UpperArm;
        var bend = 26 * rep.HipsSag - 30 * rep.HipsHigh;
        var ankle = new Vec3(0.02, 0.12, 0);
        var reach = Math.Sqrt(Leg * Leg + TrunkLength * TrunkLength + 2 * Leg * TrunkLength * Math.Cos(Rad(bend)));
        var height = 0.02 + arm;
        var shoulders = new Vec3(ankle.X + Math.Sqrt(reach * reach - (height - ankle.Y) * (height - ankle.Y)), height, 0);
        var hips = Math.Abs(bend) < 0.01 ? ankle + (shoulders - ankle) * (Leg / (Leg + TrunkLength)) : Bend(ankle, shoulders, Leg, TrunkLength, bend > 0 ? Y * -1 : Y);
        var trunk = (shoulders - hips).Unit;

        // Lying face down with the head toward X, the left side is away from the camera
        var left = Z * -1;
        var chest = trunk.Cross(left * -1).Unit;
        TrunkAndHead(joints, hips, trunk, left, chest);

        foreach (var side in new[] { Side.Left, Side.Right })
        {
            var outward = side == Side.Left ? left : left * -1;
            var away = outward * (HipHalf - 0.02);
            Set(joints, Pose.Ankle(side), ankle + away);
            Set(joints, Pose.Toe(side), new Vec3(0.05, 0, 0) + away);
            Set(joints, Pose.Heel(side), new Vec3(-0.03, 0.17, 0) + away);
            Set(joints, Pose.Knee(side), ankle + (hips - ankle) * (Shin / Leg) + away);
            var shoulder = joints[(int)Pose.Shoulder(side)];

            if (isOnHands)
            {
                var flare = Rad(30 + 55 * rep.ElbowsOut);
                var hand = new Vec3(shoulder.X, 0.02, shoulder.Z) + outward * (0.12 * rep.ElbowsOut);
                Arm(joints, side, hand, X * -Math.Cos(flare) + outward * Math.Sin(flare));
            }
            else
            {
                Set(joints, Pose.Elbow(side), new Vec3(shoulder.X, 0.02, shoulder.Z));
                Set(joints, Pose.Wrist(side), new Vec3(shoulder.X + Forearm, 0.02, shoulder.Z) - outward * 0.08);
            }
        }

        return joints;
    }

    private static Vec3[] Reach(RepPlan rep, double u)
    {
        var joints = new Vec3[Frame.Count];

        foreach (var side in new[] { Side.Left, Side.Right })
        {
            var outward = side == Side.Left ? X : X * -1;
            Foot(joints, side, outward * 0.12 + Z * ToeAhead, Z, 0);
            Set(joints, Pose.Knee(side), joints[(int)Pose.Ankle(side)] + Y * Shin + outward * 0.005);
        }

        var hips = new Vec3(0, AnkleHeight + Leg, 0);
        var back = Rad(16 * rep.BackArch * u);
        var trunk = Y * Math.Cos(back) - Z * Math.Sin(back);
        var chest = Z * Math.Cos(back) + Y * Math.Sin(back);
        TrunkAndHead(joints, hips, trunk, X, chest);

        foreach (var side in new[] { Side.Left, Side.Right })
        {
            var raise = 12 + 170 * u - (side == Side.Right ? 34 * rep.Uneven * u : 0);
            var half = (4 + 46 * rep.ElbowsBent * u) / 2;
            Vec3 Way(double degrees) => trunk * -Math.Cos(Rad(degrees)) + chest * Math.Sin(Rad(degrees));
            var shoulder = joints[(int)Pose.Shoulder(side)];
            var elbow = shoulder + Way(raise - half) * UpperArm;
            Set(joints, Pose.Elbow(side), elbow);
            Set(joints, Pose.Wrist(side), elbow + Way(raise + half) * Forearm);
        }

        return joints;
    }

    /// <summary>Turns the made-up world into what a tracker gives: seen by a camera, measured from the middle of the hips, and jittering.</summary>
    private static List<Frame> Seen(List<Vec3[]> poses, FigureView view)
    {
        var noise = new Jitter(view.Seed);
        var (turn, tip) = (Rad(view.Turn), Rad(view.Tip));
        var frames = new List<Frame>(poses.Count);

        for (var i = 0; i < poses.Count; i++)
        {
            var seen = new Vec3[Frame.Count];
            var sure = new double[Frame.Count];

            for (var j = 0; j < Frame.Count; j++)
            {
                var p = poses[i][j];

                // Turned about the upright, then seen by a camera that is tipped back
                p = new Vec3(p.X * Math.Cos(turn) + p.Z * Math.Sin(turn), p.Y, -p.X * Math.Sin(turn) + p.Z * Math.Cos(turn));
                p = new Vec3(p.X, p.Y * Math.Cos(tip) - p.Z * Math.Sin(tip), p.Y * Math.Sin(tip) + p.Z * Math.Cos(tip));

                // The camera's own directions: Y down, Z away from it
                seen[j] = new Vec3(p.X, -p.Y, -p.Z) + new Vec3(noise.Next(), noise.Next(), noise.Next() * 2) * (view.Noise / 1000);
                sure[j] = 1;
            }

            var middle = (seen[(int)Joint.LHip] + seen[(int)Joint.RHip]) / 2;

            for (var j = 0; j < Frame.Count; j++)
            {
                seen[j] -= middle;
            }

            if (view.HidesFar)
            {
                var isLeftFar = seen[(int)Joint.LShoulder].Z > seen[(int)Joint.RShoulder].Z;

                for (var j = 1; j < Frame.Count; j++)
                {
                    sure[j] = j % 2 == 1 == isLeftFar ? 0.1 : 1;
                }
            }

            frames.Add(new Frame(i / Fps, seen, sure));
        }

        return frames;
    }

    /// <summary>Random numbers that are the same on every machine, shaped like a bell around zero with a spread of one.</summary>
    private sealed class Jitter(int seed)
    {
        private ulong _state = (ulong)seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL;

        public double Next()
        {
            var (a, b) = (Uniform(), Uniform());
            return Math.Sqrt(-2 * Math.Log(a)) * Math.Cos(2 * Math.PI * b);
        }

        private double Uniform()
        {
            _state ^= _state << 13;
            _state ^= _state >> 7;
            _state ^= _state << 17;
            return ((_state >> 11) + 1) / (double)(1UL << 53);
        }
    }
}

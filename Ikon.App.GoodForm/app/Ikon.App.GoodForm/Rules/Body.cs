/// <summary>A point or a direction, in metres. X is to the right of the picture, Y is down, Z is away from the camera.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Zero = new(0, 0, 0);

    /// <summary>Up in a picture taken with the camera held level.</summary>
    public static readonly Vec3 PictureUp = new(0, -1, 0);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>The same direction with length one. A vector without length stays as it is.</summary>
    public Vec3 Unit => Length < 1e-9 ? this : this / Length;

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);

    public static Vec3 operator /(Vec3 a, double k) => new(a.X / k, a.Y / k, a.Z / k);

    public double Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;

    public Vec3 Cross(Vec3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    /// <summary>The angle between two directions in degrees, from 0 to 180.</summary>
    public static double Between(Vec3 a, Vec3 b)
    {
        var lengths = a.Length * b.Length;
        return lengths < 1e-12 ? 0 : Math.Acos(Math.Clamp(a.Dot(b) / lengths, -1, 1)) * 180 / Math.PI;
    }

    /// <summary>The angle at b between the lines to a and to c, in degrees. A straight limb is 180.</summary>
    public static double Angle(Vec3 a, Vec3 b, Vec3 c) => Between(a - b, c - b);
}

/// <summary>The points of the body the rules use. The order is the order on the wire, and the browser has the same list (body/joints.ts).</summary>
public enum Joint
{
    Nose,
    LShoulder,
    RShoulder,
    LElbow,
    RElbow,
    LWrist,
    RWrist,
    LHip,
    RHip,
    LKnee,
    RKnee,
    LAnkle,
    RAnkle,
    LHeel,
    RHeel,
    LToe,
    RToe,
}

public enum Side
{
    Left,
    Right,
}

/// <summary>Where the joints were at one moment.</summary>
/// <param name="T">Seconds since the set began.</param>
/// <param name="Joints">One point for each <see cref="Joint"/>.</param>
/// <param name="Seen">How sure the tracker is that each joint is in the picture and not hidden, from 0 to 1.</param>
public sealed record Frame(double T, Vec3[] Joints, double[] Seen)
{
    public const int Count = 17;

    /// <summary>A joint counts as seen from here on.</summary>
    public const double SeenEnough = 0.5;
}

/// <summary>A row of frames as bytes: for each frame the milliseconds since the one before (16 bits), 17 points of three 16-bit millimetres, and 17 bytes of how well each was seen.</summary>
public static class Track
{
    public const int PointBytes = Frame.Count * 6 + Frame.Count;
    public const int FrameBytes = 2 + PointBytes;

    public static byte[] Encode(IReadOnlyList<Frame> frames)
    {
        var bytes = new byte[frames.Count * FrameBytes];
        var last = frames.Count > 0 ? frames[0].T : 0;

        for (var i = 0; i < frames.Count; i++)
        {
            var at = bytes.AsSpan(i * FrameBytes);
            BinaryPrimitives.WriteUInt16LittleEndian(at, (ushort)Math.Clamp(Math.Round((frames[i].T - last) * 1000), 0, ushort.MaxValue));
            last = frames[i].T;
            WritePoints(frames[i], at[2..]);
        }

        return bytes;
    }

    /// <returns>The frames, with time starting at zero. Null when the bytes are not whole frames.</returns>
    public static List<Frame>? Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length % FrameBytes != 0)
        {
            return null;
        }

        var frames = new List<Frame>(bytes.Length / FrameBytes);
        var t = 0.0;

        for (var at = 0; at < bytes.Length; at += FrameBytes)
        {
            t += BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]) / 1000.0;
            frames.Add(ReadPoints(t, bytes.Slice(at + 2, PointBytes))!);
        }

        return frames;
    }

    public static void WritePoints(Frame frame, Span<byte> to)
    {
        for (var j = 0; j < Frame.Count; j++)
        {
            var p = frame.Joints[j];
            BinaryPrimitives.WriteInt16LittleEndian(to[(j * 6)..], Millimetres(p.X));
            BinaryPrimitives.WriteInt16LittleEndian(to[(j * 6 + 2)..], Millimetres(p.Y));
            BinaryPrimitives.WriteInt16LittleEndian(to[(j * 6 + 4)..], Millimetres(p.Z));
            to[Frame.Count * 6 + j] = (byte)Math.Clamp(Math.Round(frame.Seen[j] * 255), 0, 255);
        }
    }

    /// <returns>Null when the bytes are not the points of one frame.</returns>
    public static Frame? ReadPoints(double t, ReadOnlySpan<byte> from)
    {
        if (from.Length != PointBytes)
        {
            return null;
        }

        var joints = new Vec3[Frame.Count];
        var seen = new double[Frame.Count];

        for (var j = 0; j < Frame.Count; j++)
        {
            joints[j] = new Vec3(
                BinaryPrimitives.ReadInt16LittleEndian(from[(j * 6)..]) / 1000.0,
                BinaryPrimitives.ReadInt16LittleEndian(from[(j * 6 + 2)..]) / 1000.0,
                BinaryPrimitives.ReadInt16LittleEndian(from[(j * 6 + 4)..]) / 1000.0);
            seen[j] = from[Frame.Count * 6 + j] / 255.0;
        }

        return new Frame(t, joints, seen);
    }

    private static short Millimetres(double metres) => (short)Math.Clamp(Math.Round(metres * 1000), short.MinValue, short.MaxValue);
}

/// <summary>A body at one moment, with the directions and angles the rules ask for. Every answer is null when a joint it needs is not seen.</summary>
public sealed class Pose
{
    private readonly Vec3[] _joints;
    private readonly double[] _seen;

    /// <param name="up">Which way is up for this person, as their standing showed. The picture's own up until then.</param>
    public Pose(double t, Vec3[] joints, double[] seen, Vec3 up)
    {
        (T, _joints, _seen, Up) = (t, joints, seen, up);
    }

    public double T { get; }

    public Vec3 Up { get; }

    public Vec3 this[Joint joint] => _joints[(int)joint];

    public bool Sees(params Joint[] joints) => joints.All(j => _seen[(int)j] >= Frame.SeenEnough);

    public static Joint Shoulder(Side side) => side == Side.Left ? Joint.LShoulder : Joint.RShoulder;

    public static Joint Elbow(Side side) => side == Side.Left ? Joint.LElbow : Joint.RElbow;

    public static Joint Wrist(Side side) => side == Side.Left ? Joint.LWrist : Joint.RWrist;

    public static Joint Hip(Side side) => side == Side.Left ? Joint.LHip : Joint.RHip;

    public static Joint Knee(Side side) => side == Side.Left ? Joint.LKnee : Joint.RKnee;

    public static Joint Ankle(Side side) => side == Side.Left ? Joint.LAnkle : Joint.RAnkle;

    public static Joint Heel(Side side) => side == Side.Left ? Joint.LHeel : Joint.RHeel;

    public static Joint Toe(Side side) => side == Side.Left ? Joint.LToe : Joint.RToe;

    /// <summary>The angle at the middle joint, when all three are seen.</summary>
    public double? Angle(Joint a, Joint b, Joint c) => Sees(a, b, c) ? Vec3.Angle(this[a], this[b], this[c]) : null;

    public double? KneeAngle(Side side) => Angle(Hip(side), Knee(side), Ankle(side));

    public double? ElbowAngle(Side side) => Angle(Shoulder(side), Elbow(side), Wrist(side));

    /// <summary>Shoulder, hip and ankle: 180 when the body is one straight line.</summary>
    public double? BodyLine(Side side) => Angle(Shoulder(side), Hip(side), Ankle(side));

    /// <summary>How far the arm is lifted away from the side of the body: 0 hanging down, 180 straight overhead.</summary>
    public double? ArmRaise(Side side) => Angle(Hip(side), Shoulder(side), Wrist(side));

    /// <summary>The angle between the upper arm and the side of the body.</summary>
    public double? ArmFromBody(Side side) => Angle(Hip(side), Shoulder(side), Elbow(side));

    /// <summary>The mean over the sides that are seen.</summary>
    public static double? Mean(Func<Side, double?> of)
    {
        var (left, right) = (of(Side.Left), of(Side.Right));
        return left is { } l && right is { } r ? (l + r) / 2 : left ?? right;
    }

    /// <summary>The larger over the sides that are seen.</summary>
    public static double? Worst(Func<Side, double?> of)
    {
        var (left, right) = (of(Side.Left), of(Side.Right));
        return left is { } l && right is { } r ? Math.Max(l, r) : left ?? right;
    }

    /// <summary>The middle of a pair of joints, or the one of them that is seen.</summary>
    private Vec3? Middle(Joint a, Joint b) => Sees(a, b) ? (this[a] + this[b]) / 2 : Sees(a) ? this[a] : Sees(b) ? this[b] : null;

    public Vec3? Hips => Middle(Joint.LHip, Joint.RHip);

    public Vec3? Shoulders => Middle(Joint.LShoulder, Joint.RShoulder);

    /// <summary>From the hips to the shoulders. Seen from the side, the near hip and shoulder are enough.</summary>
    public Vec3? Trunk
    {
        get
        {
            if (Sees(Joint.LHip, Joint.RHip, Joint.LShoulder, Joint.RShoulder))
            {
                return ((this[Joint.LShoulder] + this[Joint.RShoulder]) / 2 - (this[Joint.LHip] + this[Joint.RHip]) / 2).Unit;
            }

            return Sees(Joint.LHip, Joint.LShoulder) ? (this[Joint.LShoulder] - this[Joint.LHip]).Unit
                : Sees(Joint.RHip, Joint.RShoulder) ? (this[Joint.RShoulder] - this[Joint.RHip]).Unit
                : null;
        }
    }

    /// <summary>From the person's left to their right, across hips and shoulders.</summary>
    public Vec3? Across
    {
        get
        {
            if (!Sees(Joint.LHip, Joint.RHip, Joint.LShoulder, Joint.RShoulder))
            {
                return null;
            }

            return (this[Joint.RHip] - this[Joint.LHip] + this[Joint.RShoulder] - this[Joint.LShoulder]).Unit;
        }
    }

    /// <summary>The way the chest faces.</summary>
    public Vec3? Front => Trunk is { } trunk && Across is { } across ? trunk.Cross(across).Unit : null;

    /// <summary>How much the person is turned to face the camera: 1 facing it or with their back to it, 0 seen exactly from the side.</summary>
    public double? Facing => Across is { } across ? Math.Abs(across.X) : null;

    /// <summary>How far the trunk tips from upright, in degrees. Backward is negative when both sides of the body are seen; with one side hidden, the way it tips can't be told and the answer is never negative.</summary>
    public double? Lean
    {
        get
        {
            if (Trunk is not { } trunk)
            {
                return null;
            }

            var tilt = Vec3.Between(trunk, Up);

            if (Front is not { } front)
            {
                return tilt;
            }

            // The chest's direction drops as the trunk tips, so forward is judged along the floor
            var ahead = front - Up * front.Dot(Up);
            return trunk.Dot(ahead) >= 0 ? tilt : -tilt;
        }
    }

    /// <summary>How far the trunk tips backward from upright, in degrees. Null when one side of the body is hidden, because backward can't be told from forward then.</summary>
    public double? LeanBack => Front is null ? null : -Lean;

    /// <summary>How far a knee has moved toward the other leg, away from the line from its hip to its ankle, as a share of the thigh's length.</summary>
    public double? KneeInward(Side side)
    {
        if (Across is not { } across || !Sees(Hip(side), Knee(side), Ankle(side)))
        {
            return null;
        }

        var (hip, knee, ankle) = (this[Hip(side)], this[Knee(side)], this[Ankle(side)]);
        var line = (ankle - hip).Unit;
        var off = knee - hip - line * (knee - hip).Dot(line);
        var inward = side == Side.Left ? across : across * -1;
        return off.Dot(inward) / Math.Max(0.05, (knee - hip).Length);
    }

    /// <summary>How far a knee is ahead of the tip of its foot, along the foot, as a share of the shin's length. Negative while the knee is behind the toes.</summary>
    public double? KneePastToes(Side side)
    {
        if (!Sees(Knee(side), Ankle(side), Heel(side), Toe(side)))
        {
            return null;
        }

        var along = this[Toe(side)] - this[Heel(side)];
        along = (along - Up * along.Dot(Up)).Unit;
        return (this[Knee(side)] - this[Toe(side)]).Dot(along) / Math.Max(0.05, (this[Knee(side)] - this[Ankle(side)]).Length);
    }

    /// <summary>How far the hips are out of the line from shoulders to ankles, in degrees: positive when they hang toward the chest's side, negative when they are pushed the other way. With one side of the body hidden, the chest is taken to face the floor.</summary>
    public double? Sag
    {
        get
        {
            if (Hips is not { } hips || Shoulders is not { } shoulders || Middle(Joint.LAnkle, Joint.RAnkle) is not { } feet)
            {
                return null;
            }

            var chest = Front ?? Up * -1;
            var line = (feet - shoulders).Unit;
            var off = hips - shoulders - line * (hips - shoulders).Dot(line);
            var bend = 180 - Vec3.Angle(shoulders, hips, feet);
            return off.Dot(chest) >= 0 ? bend : -bend;
        }
    }

    /// <summary>The side whose knee is lower: in a lunge that is the leg behind.</summary>
    public Side? RearLeg => Sees(Joint.LKnee, Joint.RKnee) ? (this[Joint.LKnee].Dot(Up) < this[Joint.RKnee].Dot(Up) ? Side.Left : Side.Right) : null;
}

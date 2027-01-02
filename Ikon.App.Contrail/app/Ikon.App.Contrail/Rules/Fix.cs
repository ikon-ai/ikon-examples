/// <summary>Where one aeroplane is at one moment.</summary>
/// <param name="At">Seconds on the server's clock.</param>
/// <param name="Y">Metres above the sea.</param>
/// <param name="Climb">Metres a second upwards.</param>
public readonly record struct Fix(double At, float X, float Y, float Z, float Yaw, float Pitch, float Roll, float Speed, float Climb, float Throttle, FixFlags Flags)
{
    public bool IsOnGround => Flags.HasFlag(FixFlags.Ground);

    public bool IsInSea => Flags.HasFlag(FixFlags.Sea);

    public float DistanceTo(float x, float z) => Geo.Distance(X, Z, x, z);

    public float DistanceTo(Fix other) => MathF.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y) + (Z - other.Z) * (Z - other.Z));
}

[Flags]
public enum FixFlags
{
    None = 0,
    Ground = 1,
    Trail = 2,
    Wave = 4,
    Sea = 8,
    FromPage = Ground | Trail | Wave | Sea,

    /// <summary>Only from the server: what this pilot draws now is held back until it is checked, so other pages don't draw it.</summary>
    Held = 16,

    /// <summary>Only from the server: the trail is taken out of the sky.</summary>
    Refused = 32,
}

/// <summary>What an aeroplane can do. The page flies it, and the server believes only what is possible.</summary>
public static class FlightRules
{
    public const float Fastest = 95;
    public const float Highest = 3000;

    // A page that slept sends its next place late, and a quick message may overtake a slow one
    private const float Slack = 60;

    public static bool CouldFly(Fix from, Fix to)
    {
        float[] all = [to.X, to.Y, to.Z, to.Yaw, to.Pitch, to.Roll, to.Speed, to.Climb, to.Throttle];

        if (!all.All(float.IsFinite) || MathF.Abs(to.X) > World.Half * 1.2f || MathF.Abs(to.Z) > World.Half * 1.2f || to.Y is < -5 or > Highest || to.Speed is < 0 or > Fastest + 15)
        {
            return false;
        }

        return from.DistanceTo(to) <= Fastest * Math.Clamp(to.At - from.At, 0, 60) + Slack;
    }

    /// <summary>Two bytes for an angle and quarters of a metre for a place, as schema/SkyPlanes.tp says.</summary>
    public static void Pack(Span<byte> to, int pilot, Fix fix)
    {
        BinaryPrimitives.WriteInt32LittleEndian(to, pilot);
        BinaryPrimitives.WriteInt32LittleEndian(to[4..], (int)(fix.At * 1000));
        PackPlace(to[8..], fix.X, fix.Y, fix.Z);
        BinaryPrimitives.WriteInt16LittleEndian(to[14..], (short)(Geo.Turn(0, fix.Yaw) * 100));
        BinaryPrimitives.WriteInt16LittleEndian(to[16..], (short)(Geo.Turn(0, fix.Pitch) * 100));
        BinaryPrimitives.WriteInt16LittleEndian(to[18..], (short)(Geo.Turn(0, fix.Roll) * 100));
        to[20] = (byte)Math.Clamp(fix.Speed * 2, 0, 255);
        to[21] = (byte)Math.Clamp(fix.Throttle * 100, 0, 255);
        to[22] = (byte)fix.Flags;
    }

    public const int PackedSize = 23;

    public static void PackPlace(Span<byte> to, float x, float y, float z)
    {
        BinaryPrimitives.WriteInt16LittleEndian(to, Quarter(x));
        BinaryPrimitives.WriteInt16LittleEndian(to[2..], Quarter(y));
        BinaryPrimitives.WriteInt16LittleEndian(to[4..], Quarter(z));
    }

    private static short Quarter(float metres) => (short)Math.Clamp(metres * 4, short.MinValue, short.MaxValue);
}

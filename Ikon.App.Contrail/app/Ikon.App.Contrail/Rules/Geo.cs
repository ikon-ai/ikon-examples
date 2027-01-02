/// <summary>Directions as a pilot says them: degrees, 0 is north, clockwise. X grows to the east and Z to the south.</summary>
public static class Geo
{
    public static float Bearing(float fromX, float fromZ, float toX, float toZ) => Whole(MathF.Atan2(toX - fromX, fromZ - toZ) * 180 / MathF.PI);

    public static float Distance(float fromX, float fromZ, float toX, float toZ) => MathF.Sqrt((toX - fromX) * (toX - fromX) + (toZ - fromZ) * (toZ - fromZ));

    /// <summary>The shortest turn from one heading to another: -180 to 180, positive to the right.</summary>
    public static float Turn(float from, float to) => MathF.IEEERemainder(to - from, 360);

    public static float Whole(float degrees) => (degrees % 360 + 360) % 360;

    public static (float X, float Z) Ahead(float x, float z, float heading, float metres)
    {
        var (sin, cos) = MathF.SinCos(heading * MathF.PI / 180);
        return (x + sin * metres, z - cos * metres);
    }

    /// <summary>A heading as it is said on the radio: in tens, and 360 for north.</summary>
    public static int Spoken(float heading)
    {
        var tens = (int)MathF.Round(Whole(heading) / 10) * 10;
        return tens is 0 ? 360 : tens;
    }
}

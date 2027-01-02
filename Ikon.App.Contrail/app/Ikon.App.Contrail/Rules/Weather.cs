/// <summary>The weather at one moment. It moves slowly and is the same for everybody.</summary>
/// <param name="WindFrom">Where the wind comes from.</param>
/// <param name="WindSpeed">Metres a second.</param>
/// <param name="Clouds">0 is a clear sky and 1 is full of clouds.</param>
/// <param name="Rain">How hard it rains in the middle of the shower, 0 to 1.</param>
public sealed record Weather(float WindFrom, float WindSpeed, float Clouds, float ShowerX, float ShowerZ, float Rain)
{
    /// <summary>How wide the shower is, from its middle.</summary>
    public const float ShowerSize = 1500;

    public int Knots => (int)MathF.Round(WindSpeed * 1.944f);

    /// <param name="seconds">Any clock that goes on when the server starts again.</param>
    public static Weather At(double seconds)
    {
        float Wave(double minutes, double start) => (float)Math.Sin(seconds / 60 / minutes * Math.Tau + start);

        // The shower crosses the archipelago from west to east in 26 minutes, and then it is dry for a while
        var crossing = seconds / 60 % 38 / 26;
        var from = Geo.Whole(235 + 55 * Wave(47, 1) + 25 * Wave(13, 4));
        var speed = 4.2f + 2.6f * Wave(29, 2) + 1.2f * Wave(7, 0);
        var clouds = 0.46f + 0.2f * Wave(34, 5) + 0.1f * Wave(11, 1);
        var rain = (float)Math.Max(0, Math.Sin(Math.Min(1, crossing) * Math.PI));
        return new Weather(from, MathF.Max(0.6f, speed), Math.Clamp(clouds, 0.12f, 0.85f), (float)(-9500 + 19000 * Math.Min(1.05, crossing)), 1800 * Wave(38 * 3, 2), rain);
    }

    public bool IsRainingAt(float x, float z) => Rain > 0.25f && Geo.Distance(x, z, ShowerX, ShowerZ) < ShowerSize;
}

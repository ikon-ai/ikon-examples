/// <summary>What moves in the world by itself and is the same for everybody: the lost balloon and the whales.</summary>
public sealed record Wildlife(float BalloonX, float BalloonY, float BalloonZ, float WhalesX, float WhalesZ, float WhalesYaw, double WhalesUp)
{
    /// <summary>The whales come up this often, and stay up this long.</summary>
    public const double Between = 40;
    public const double StayUp = 24;

    public bool AreWhalesUp => WhalesUp < StayUp;

    /// <param name="seconds">Any clock that goes on when the server starts again.</param>
    public static Wildlife At(double seconds, World world)
    {
        var drift = seconds / 60 / 31 * Math.Tau;
        var (bx, bz) = ((float)(1700 * Math.Sin(drift) + 900), (float)(1500 * Math.Cos(drift * 0.7) - 300));

        // Two slow circles that stay in the open sea in the south
        var swim = seconds / 60 / 24 * Math.Tau;
        (float X, float Z) Whales(double at) => ((float)(-300 + 1500 * Math.Sin(at)), (float)(4350 + 420 * Math.Sin(at * 2)));
        var (wx, wz) = Whales(swim);
        var (nx, nz) = Whales(swim + 0.01);
        return new Wildlife(bx, world.Ground(bx, bz) + 260 + (float)(70 * Math.Sin(drift * 5)), bz, wx, wz, Geo.Bearing(wx, wz, nx, nz), seconds % Between);
    }
}

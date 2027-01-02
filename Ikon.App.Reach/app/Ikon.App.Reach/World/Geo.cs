/// <summary>Latitude and longitude to ETRS-TM35FIN (EPSG:3067), Finland's national grid, whose distances are true metres.</summary>
/// <remarks>Transverse Mercator on GRS80 by the Krüger series to n³: central meridian 27°E, scale 0.9996, false easting 500 km.</remarks>
public static class Geo
{
    private const double F = 1 / 298.257222101;
    private const double N = F / (2 - F);
    private const double Radius = 6378137.0 / (1 + N) * (1 + N * N / 4 + N * N * N * N / 64);
    private static readonly double[] Alpha = [N / 2 - 2.0 / 3 * N * N + 5.0 / 16 * N * N * N, 13.0 / 48 * N * N - 3.0 / 5 * N * N * N, 61.0 / 240 * N * N * N];

    public static (double X, double Y) ToGrid(double lat, double lon)
    {
        var phi = lat * Math.PI / 180;
        var east = (lon - 27) * Math.PI / 180;
        var c = 2 * Math.Sqrt(N) / (1 + N);
        var t = Math.Sinh(Math.Atanh(Math.Sin(phi)) - c * Math.Atanh(c * Math.Sin(phi)));
        var xi = Math.Atan(t / Math.Cos(east));
        var eta = Math.Atanh(Math.Sin(east) / Math.Sqrt(1 + t * t));
        var (x, y) = (eta, xi);

        for (var j = 1; j <= 3; j++)
        {
            x += Alpha[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
            y += Alpha[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
        }

        return (500000 + 0.9996 * Radius * x, 0.9996 * Radius * y);
    }
}

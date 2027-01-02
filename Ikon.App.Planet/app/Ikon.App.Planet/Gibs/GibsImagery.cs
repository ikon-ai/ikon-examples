using System.Collections.Concurrent;
using System.Net.Http;

namespace Planet.Gibs;

// Finds the newest day a daily layer has imagery for over a given place.
//
// Some products run a day or more late, and the globe is empty for a day that has not arrived.
// So the day is probed: one tile at zoom 3, where a real frame is tens of kilobytes and an empty one a
// couple of hundred bytes, walking back until a day has something in it.
public sealed class GibsImagery(HttpClient http)
{
    // Beyond this the imagery is old enough that showing it unlabelled would be a lie, and the
    // spoken age says which day it is anyway. A daily product missing five days running is an
    // outage, not a gap in today's swaths.
    private const int MaxDaysBack = 5;

    // The zoom the probe asks at. Low enough that any real frame spans cloud and land and weighs
    // tens of kilobytes, so the empty/populated gap is three orders of magnitude and needs no
    // tuning. A probe at the zoom being viewed would have to tell missing imagery apart from open
    // ocean at night, which is genuinely black and genuinely correct.
    private const int ProbeZoom = 3;

    // Anything under this is an empty tile. The two populations measured are ~200 bytes and
    // ~20,000; this sits far from both, and a sliver of a frame's edge — a partial swath at around
    // 1.6 kB — is still not something to point a wall at.
    private const int EmptyTileBytes = 2500;

    // A frame does not become populated more than once, so a hit is good for as long as the day is.
    // A miss is re-asked because the swath being waited for lands during the wall's own day.
    private static readonly TimeSpan MissLifetime = TimeSpan.FromMinutes(12);

    // Shared by every room this process serves: which day NASA has a picture for is the same for
    // everybody, so one room's probe answers the next room's question.
    private static readonly ConcurrentDictionary<string, (DateTimeOffset? Day, DateTimeOffset CheckedUtc)> s_resolved = new();

    // Far more than one day of layers and tiles. The key carries the day, so old days only take room.
    private const int MostResolved = 4000;

    // The day to show, or null to leave it to GIBS. Null means either the layer is not daily — a
    // geostationary product is continuous and "default" is right for it — or nothing was found in
    // the whole window, in which case the newest frame is as good an answer as any.
    public async Task<DateTimeOffset?> NewestWithImageryAsync(
        GibsLayer layer,
        double latitude,
        double longitude,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        if (layer.Cadence != GibsCadence.Daily)
        {
            return null;
        }

        var (x, y) = TileOf(latitude, longitude, ProbeZoom);
        var newest = GibsTime.NewestWholeDay(utcNow);
        var key = $"{layer.Id}/{newest:yyyyMMdd}/{x}/{y}";

        if (s_resolved.TryGetValue(key, out var cached) &&
            (cached.Day != null || utcNow - cached.CheckedUtc < MissLifetime))
        {
            return cached.Day;
        }

        DateTimeOffset? found = null;

        for (var back = 0; back <= MaxDaysBack; back++)
        {
            var day = newest.AddDays(-back);

            if (await HasImageryAsync(layer, day, x, y, cancellationToken))
            {
                found = day;
                break;
            }
        }

        if (s_resolved.Count >= MostResolved)
        {
            s_resolved.Clear();
        }

        s_resolved[key] = (found, utcNow);

        return found;
    }

    private async Task<bool> HasImageryAsync(GibsLayer layer, DateTimeOffset day, int x, int y, CancellationToken cancellationToken)
    {
        var url = $"{GibsCatalog.Endpoint}/{layer.Id}/default/{day.ToString("yyyy'-'MM'-'dd", CultureInfo.InvariantCulture)}/" +
                  $"{layer.TileMatrixSet}/{ProbeZoom}/{y}/{x}.{layer.Extension}";

        try
        {
            using var response = await http.GetAsync(url, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            return (await response.Content.ReadAsByteArrayAsync(cancellationToken)).Length >= EmptyTileBytes;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // An unreachable probe must not be read as "this day is empty" — that would walk the
            // wall back five days over one dropped connection. Treated as unknown, and the caller
            // falls through to the next day and ultimately to GIBS's own newest frame.
            Log.Instance.Debug($"GIBS probe failed for {layer.Id} on {day:yyyy-MM-dd}: {ex.Message}");
            return false;
        }
    }

    // Standard Web Mercator tile indices, which is what every GoogleMapsCompatible matrix set is.
    public static (int X, int Y) TileOf(double latitude, double longitude, int zoom)
    {
        var n = 1 << zoom;
        var clampedLatitude = Math.Clamp(latitude, -85.05, 85.05);
        var radians = clampedLatitude * Math.PI / 180.0;

        var x = (int)Math.Floor((longitude + 180.0) / 360.0 * n);
        var y = (int)Math.Floor((1 - Math.Log(Math.Tan(radians) + 1 / Math.Cos(radians)) / Math.PI) / 2 * n);

        return (Math.Clamp(x, 0, n - 1), Math.Clamp(y, 0, n - 1));
    }
}

using Planet.Gibs;

namespace Planet.Voice;

// What the map says it is currently showing. Reported back by the client on every settled move, so
// the server never has to guess where the camera is before resolving a relative command.
public readonly record struct Viewport(
    double Latitude,
    double Longitude,
    double Zoom,
    double SouthLatitude,
    double WestLongitude,
    double NorthLatitude,
    double EastLongitude)
{
    public static Viewport World { get; } = new(20, 10, 3, -60, -80, 80, 100);

    public bool Contains(double latitude, double longitude)
    {
        if (latitude < SouthLatitude || latitude > NorthLatitude)
        {
            return false;
        }

        // A viewport spanning the antimeridian reports a west edge greater than its east edge.
        if (WestLongitude <= EastLongitude)
        {
            return longitude >= WestLongitude && longitude <= EastLongitude;
        }

        return longitude >= WestLongitude || longitude <= EastLongitude;
    }
}

// Where the camera is being sent. `Key` is what makes the move fire on the client: the same
// coordinates re-sent with a new key animate again, which is how "show me that again" works.
public sealed record CameraTarget(double Latitude, double Longitude, double Zoom, string Key, double DurationSeconds);

public enum VoiceMagnitude
{
    Slight,
    Normal,
    Large,
    Full,
}

public enum PanDirection
{
    None,
    North,
    South,
    East,
    West,
}

public static class Camera
{
    // The whole globe. The client decides what zoom that is for its own screen, so anything at or
    // below this means "all of it".
    public const double MinZoom = 2.0;

    // Nominal wall width in CSS pixels, used only to turn "this place is about 400 km across" into
    // a zoom level. Being wrong by a factor under two costs one zoom step, which is why it is a
    // constant and not a per-client measurement.
    private const double NominalWidthPixels = 1600.0;

    private const double EquatorMetresPerPixelAtZoom0 = 156543.03392;

    public static double ZoomStep(VoiceMagnitude magnitude)
    {
        return magnitude switch
        {
            VoiceMagnitude.Slight => 1.0,
            VoiceMagnitude.Normal => 2.0,
            VoiceMagnitude.Large => 4.0,
            VoiceMagnitude.Full => 12.0,
            _ => 2.0,
        };
    }

    public static double Clamp(double zoom, GibsLayer layer)
    {
        return Math.Clamp(zoom, MinZoom, layer.MaxZoom);
    }

    // A relative zoom, resolved against what the map is actually showing. Returns the clamped zoom
    // and whether the clamp swallowed the request, so the wall can say "this is as close as the
    // imagery goes" instead of moving nothing and looking broken.
    public static (double Zoom, bool Clamped) Zoom(Viewport current, double delta, GibsLayer layer)
    {
        var wanted = current.Zoom + delta;
        var clamped = Clamp(wanted, layer);

        return (clamped, Math.Abs(clamped - wanted) > 0.01);
    }

    // Zoom that fits a place of roughly this width across the wall. Longitude degrees shrink with
    // latitude, so a 400 km span over Svalbard needs a different zoom than the same span over Kenya.
    public static double ZoomForSpan(double spanKilometres, double latitude)
    {
        if (spanKilometres <= 0)
        {
            return 6.0;
        }

        var cosine = Math.Max(0.08, Math.Cos(latitude * Math.PI / 180.0));
        var metresPerPixel = spanKilometres * 1000.0 / NominalWidthPixels;
        var zoom = Math.Log2(EquatorMetresPerPixelAtZoom0 * cosine / metresPerPixel);

        // The sharpest imagery there is; MoveCamera clamps further to what the active layer serves.
        return Math.Round(Math.Clamp(zoom, MinZoom, 9.0), 1);
    }

    // A story is framed wide enough to recognise where on Earth it is. The imagery is 250 metres a
    // pixel, so framing a small fire at its own size shows a blur.
    private const double NarrowestStoryKilometres = 1400;

    public static double ZoomForStory(double spanKilometres, double latitude)
    {
        return ZoomForSpan(Math.Max(spanKilometres, NarrowestStoryKilometres), latitude);
    }

    // Pan by a fraction of the current view. The fraction is deliberately under one — a move that
    // replaces the whole frame loses the viewer, who then asks to go back.
    public static (double Latitude, double Longitude) Pan(Viewport current, PanDirection direction, VoiceMagnitude magnitude)
    {
        var fraction = magnitude switch
        {
            VoiceMagnitude.Slight => 0.3,
            VoiceMagnitude.Normal => 0.6,
            VoiceMagnitude.Large => 1.2,
            VoiceMagnitude.Full => 2.0,
            _ => 0.6,
        };

        // Capped, because a view of the whole globe spans everything and a fraction of that lands on
        // the far side.
        var latitudeSpan = Math.Min(80, Math.Abs(current.NorthLatitude - current.SouthLatitude));
        var longitudeSpan = Math.Min(100, Math.Abs(current.EastLongitude - current.WestLongitude));

        var latitude = current.Latitude;
        var longitude = current.Longitude;

        switch (direction)
        {
            case PanDirection.North:
                latitude += latitudeSpan * fraction;
                break;
            case PanDirection.South:
                latitude -= latitudeSpan * fraction;
                break;
            case PanDirection.East:
                longitude += longitudeSpan * fraction;
                break;
            case PanDirection.West:
                longitude -= longitudeSpan * fraction;
                break;
        }

        return (Math.Clamp(latitude, -82, 82), WrapLongitude(longitude));
    }

    public static double WrapLongitude(double longitude)
    {
        var wrapped = (longitude + 180.0) % 360.0;

        if (wrapped < 0)
        {
            wrapped += 360.0;
        }

        return wrapped - 180.0;
    }

    // Great-circle distance, used to decide whether two signals belong to the same story and
    // whether a place is already on screen.
    public static double DistanceKilometres(double latitudeA, double longitudeA, double latitudeB, double longitudeB)
    {
        const double earthRadiusKm = 6371.0088;

        var dLat = (latitudeB - latitudeA) * Math.PI / 180.0;
        var dLon = (longitudeB - longitudeA) * Math.PI / 180.0;
        var latA = latitudeA * Math.PI / 180.0;
        var latB = latitudeB * Math.PI / 180.0;

        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(latA) * Math.Cos(latB) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        return 2 * earthRadiusKm * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }
}

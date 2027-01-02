namespace Planet.Gibs;

// How often a layer publishes a new frame. It decides the shape of the time segment in the tile
// URL — a date for daily layers, a full timestamp for the geostationary ones, nothing at all for
// the layers that never change.
public enum GibsCadence
{
    Static,
    Daily,
    TenMinute,
    ThirtyMinute,
}

public enum GibsCategory
{
    BaseImagery,
    Fire,
    Night,
    Weather,
    Ocean,
    Atmosphere,
    Land,
    Reference,
}

// One GIBS visualisation, as the EPSG:3857 "best" endpoint actually serves it. Every field here was
// read off the service's own WMTSCapabilities and confirmed against live tiles; none of it is
// inferred from the layer name.
public sealed record GibsLayer
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    // One line the wall can say out loud when it switches to this layer. Written to be spoken, not
    // read — no parentheses, no instrument acronyms the listener has to decode.
    public required string Spoken { get; init; }

    public required GibsCategory Category { get; init; }

    public required string TileMatrixSet { get; init; }

    // The deepest zoom the endpoint serves. Beyond it GIBS answers 400, not an empty tile, so the
    // camera clamps here rather than letting the map ask for something that can never arrive.
    public required int MaxZoom { get; init; }

    public required string Extension { get; init; }

    public required GibsCadence Cadence { get; init; }

    // How far behind wall-clock the newest usable frame typically runs. Near-real-time products are
    // processed per swath, so "now" is always partly empty and the honest default is a little older.
    public TimeSpan Lag { get; init; } = TimeSpan.Zero;

    // Words a listener is likely to use for this layer. Matched case-insensitively against a spoken
    // request before the model is asked to choose, so the common cases never cost a round trip.
    public IReadOnlyList<string> Aliases { get; init; } = [];

    // Overlays composite on top of the base imagery; base layers replace each other.
    public bool IsOverlay { get; init; }

    public double Opacity { get; init; } = 1.0;

    // Where this layer has any data at all. Null means the whole globe, which is true of every
    // polar-orbiting product here. A geostationary satellite sees one disc and nothing outside it,
    // so pointing the camera at the far side of the world while one of those is selected is a black
    // screen — not an error, not a 404, just nothing, which looks exactly like a broken app.
    public GibsCoverage? Coverage { get; init; }

    public bool Covers(double latitude, double longitude)
    {
        return Coverage?.Contains(latitude, longitude) ?? true;
    }
}

// A longitude range and a latitude range. The longitude range may wrap the antimeridian, which
// GOES-West's does — it reaches from the eastern Pacific across to the far side of the date line.
public readonly record struct GibsCoverage(double WestLongitude, double EastLongitude, double SouthLatitude, double NorthLatitude)
{
    public bool Contains(double latitude, double longitude)
    {
        if (latitude < SouthLatitude || latitude > NorthLatitude)
        {
            return false;
        }

        return WestLongitude <= EastLongitude
            ? longitude >= WestLongitude && longitude <= EastLongitude
            : longitude >= WestLongitude || longitude <= EastLongitude;
    }
}

using System.Net.Http;

namespace Planet.Feeds;

// NASA's Earth Observatory Natural Event Tracker. Free, keyless, and already curated — a human at
// NASA decided each of these is an event.
// Events carry a track rather than a position: a hurricane is fifty points over ten days, and the
// last one is where it is now.
public sealed class EonetClient(HttpClient http)
{
    public const string Endpoint = "https://eonet.gsfc.nasa.gov/api/v3/events";

    private readonly HttpClient _http = http;

    public async Task<IReadOnlyList<Signal>> FetchOpenAsync(int days, int limit, CancellationToken cancellationToken)
    {
        var url = $"{Endpoint}?status=open&days={days}&limit={limit}";
        var json = await _http.GetStringAsync(url, cancellationToken);

        return Parse(json);
    }

    public static IReadOnlyList<Signal> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var signals = new List<Signal>();

        foreach (var element in events.EnumerateArray())
        {
            var signal = ParseEvent(element);

            if (signal != null)
            {
                signals.Add(signal);
            }
        }

        return signals;
    }

    private static Signal? ParseEvent(JsonElement element)
    {
        var id = element.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
        var title = element.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null;

        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
        {
            return null;
        }

        // Planned burns are routine land management, and there are dozens of them open at any time.
        if (title.StartsWith("Prescribed Fire", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var latest = LatestGeometry(element);

        if (latest == null)
        {
            return null;
        }

        var (latitude, longitude, observed, magnitudeValue, magnitudeUnit) = latest.Value;

        return new Signal
        {
            Id = $"eonet:{id}",
            Source = SignalSource.Eonet,
            Kind = MapCategory(element),
            Title = title,
            Latitude = latitude,
            Longitude = longitude,
            ObservedUtc = observed,
            Url = element.TryGetProperty("link", out var link) ? link.GetString() : null,
            Publisher = FirstSourceId(element),
            MagnitudeValue = magnitudeValue,
            MagnitudeUnit = magnitudeUnit,
            Detail = element.TryGetProperty("description", out var description) && description.ValueKind == JsonValueKind.String
                ? description.GetString()
                : null,
        };
    }

    // The newest point on the track. EONET orders geometry oldest-first, but a feed that ever stops
    // doing so would silently park hurricanes where they made landfall a week ago, so this picks by
    // date rather than by position in the array.
    private static (double Latitude, double Longitude, DateTimeOffset Observed, double? Magnitude, string? Unit)? LatestGeometry(JsonElement element)
    {
        if (!element.TryGetProperty("geometry", out var geometry) || geometry.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        (double Latitude, double Longitude, DateTimeOffset Observed, double? Magnitude, string? Unit)? best = null;

        foreach (var point in geometry.EnumerateArray())
        {
            var position = ReadPosition(point);

            if (position == null)
            {
                continue;
            }

            var observed = point.TryGetProperty("date", out var date) && date.ValueKind == JsonValueKind.String &&
                           DateTimeOffset.TryParse(date.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : DateTimeOffset.MinValue;

            if (best != null && observed <= best.Value.Observed)
            {
                continue;
            }

            double? magnitude = point.TryGetProperty("magnitudeValue", out var magnitudeElement) && magnitudeElement.ValueKind == JsonValueKind.Number
                ? magnitudeElement.GetDouble()
                : null;

            var unit = point.TryGetProperty("magnitudeUnit", out var unitElement) && unitElement.ValueKind == JsonValueKind.String
                ? unitElement.GetString()
                : null;

            best = (position.Value.Latitude, position.Value.Longitude, observed, magnitude, unit);
        }

        return best;
    }

    // GeoJSON orders a position longitude-first. Polygons arrive as a ring of those, and the wall
    // only ever needs somewhere to point the camera, so the ring collapses to its mean.
    private static (double Latitude, double Longitude)? ReadPosition(JsonElement point)
    {
        if (!point.TryGetProperty("coordinates", out var coordinates) || coordinates.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var type = point.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : "Point";

        if (type == "Point")
        {
            var pair = coordinates.EnumerateArray().ToArray();

            if (pair.Length < 2 || pair[0].ValueKind != JsonValueKind.Number || pair[1].ValueKind != JsonValueKind.Number)
            {
                return null;
            }

            return (pair[1].GetDouble(), pair[0].GetDouble());
        }

        var vertices = new List<(double Latitude, double Longitude)>();
        CollectVertices(coordinates, vertices);

        if (vertices.Count == 0)
        {
            return null;
        }

        return (vertices.Average(v => v.Latitude), vertices.Average(v => v.Longitude));
    }

    private static void CollectVertices(JsonElement element, List<(double Latitude, double Longitude)> into)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var items = element.EnumerateArray().ToArray();

        if (items.Length >= 2 && items[0].ValueKind == JsonValueKind.Number && items[1].ValueKind == JsonValueKind.Number)
        {
            into.Add((items[1].GetDouble(), items[0].GetDouble()));
            return;
        }

        foreach (var item in items)
        {
            CollectVertices(item, into);
        }
    }

    private static string? FirstSourceId(JsonElement element)
    {
        if (!element.TryGetProperty("sources", out var sources) || sources.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var source in sources.EnumerateArray())
        {
            if (source.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
            {
                return id.GetString();
            }
        }

        return null;
    }

    private static SignalKind MapCategory(JsonElement element)
    {
        if (!element.TryGetProperty("categories", out var categories) || categories.ValueKind != JsonValueKind.Array)
        {
            return SignalKind.Unknown;
        }

        foreach (var category in categories.EnumerateArray())
        {
            var id = category.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;

            var kind = id switch
            {
                "wildfires" => SignalKind.Wildfire,
                "severeStorms" => SignalKind.SevereStorm,
                "volcanoes" => SignalKind.Volcano,
                "floods" => SignalKind.Flood,
                "earthquakes" => SignalKind.Earthquake,
                "seaLakeIce" => SignalKind.SeaIce,
                "drought" => SignalKind.Drought,
                "dustHaze" => SignalKind.DustHaze,
                "landslides" => SignalKind.Landslide,
                "snow" => SignalKind.Snow,
                "tempExtremes" => SignalKind.TemperatureExtreme,
                "waterColor" => SignalKind.WaterColour,
                "manmade" => SignalKind.ManMade,
                _ => SignalKind.Unknown,
            };

            if (kind != SignalKind.Unknown)
            {
                return kind;
            }
        }

        return SignalKind.Unknown;
    }
}

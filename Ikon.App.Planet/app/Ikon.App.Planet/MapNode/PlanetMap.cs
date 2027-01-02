using System.Runtime.CompilerServices;

namespace Planet.MapNode;

// What the client says the map is showing, sent on every settled move. This is the only reason a
// relative instruction like "a bit closer" can mean anything on the server.
public sealed record ViewportReport(
    double Latitude,
    double Longitude,
    double Zoom,
    double SouthLatitude,
    double WestLongitude,
    double NorthLatitude,
    double EastLongitude);

public sealed record MarkerClick(string Id);

// One raster layer the map stacks. The base layer replaces the previous one on change; overlays
// composite above it in the order given. `HasGaps` marks imagery that is black where nothing was seen.
public sealed record MapTileLayer(string Id, string UrlTemplate, int MaxZoom, double Opacity, bool HasGaps);

// `Kind` is "story", "shown" for the one on screen, or "place" for somewhere its reporting named.
public sealed record MapMarker(string Id, double Latitude, double Longitude, string Kind, string Label);

public static class PlanetMapExtensions
{
    internal const string NodeType = "planet-map";

    public static void PlanetMap(
        this UIView view,
        MapTileLayer backdrop,
        MapTileLayer baseLayer,
        IReadOnlyList<MapTileLayer> overlays,
        IReadOnlyList<MapMarker> markers,
        double initialLatitude,
        double initialLongitude,
        string? camera = null,
        Func<ViewportReport, Task>? onViewport = null,
        Func<MarkerClick, Task>? onMarkerClick = null,
        string[]? style = null,
        string? key = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        string? onViewportId = null;
        string? onMarkerClickId = null;

        if (onViewport != null)
        {
            onViewportId = view.CreateAction<ViewportReport>(args => onViewport(args.Value));
        }

        if (onMarkerClick != null)
        {
            onMarkerClickId = view.CreateAction<MarkerClick>(args => onMarkerClick(args.Value));
        }

        // Collections travel as JSON strings rather than as prop arrays: the client applies them by
        // diffing against what it already drew, and a single string is one prop to compare instead of
        // a structure the renderer would walk on every frame.
        view.AddNode(
            NodeType,
            new Dictionary<string, object?>
            {
                ["backdrop"] = PlanetJson.Serialize(backdrop),
                ["baseLayer"] = PlanetJson.Serialize(baseLayer),
                ["overlays"] = PlanetJson.Serialize(overlays),
                ["markers"] = PlanetJson.Serialize(markers),
                ["initialLatitude"] = initialLatitude,
                ["initialLongitude"] = initialLongitude,
                ["camera"] = camera,
                ["onViewportId"] = onViewportId,
                ["onMarkerClickId"] = onMarkerClickId,
            },
            key: key,
            style: style,
            file: file,
            line: line);
    }
}

/// <summary>What one drag changed, sent when it ends. A part the drag left alone is null.</summary>
public sealed record WindowChanged(double At = 0, double? Centre = null, double? Cross = null, double? Zoom = null);

public static class CropPlayerExtensions
{
    /// <summary>
    /// The video with the crop window over it, beside the cropped result. Both are drawn in the browser, so
    /// a change shows at once with nothing rendered on the server.
    /// </summary>
    internal static void CropPlayer(this UIView view, string src, Film film, CropWindow window, Shape shape,
        Func<ActionArgs<WindowChanged>, Task> onWindowChanged,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        view.AddNode("app.crop-player",
            new Dictionary<string, object?>
            {
                ["src"] = src,
                ["width"] = film.Width,
                ["height"] = film.Height,
                ["duration"] = film.Duration,
                ["slidesX"] = window.SlidesX,
                ["windowWidth"] = window.Width,
                ["windowHeight"] = window.Height,
                ["zoom"] = film.Zoom,
                ["cross"] = film.Cross,
                ["shape"] = shape.Ratio,
                ["cuts"] = film.Cuts ?? [],
                ["keys"] = (film.Keys ?? []).Select(key => new Dictionary<string, object?>
                {
                    ["at"] = key.At,
                    ["centre"] = key.Centre,
                    ["cut"] = key.Cut,
                }).ToList(),
                ["content"] = $"{film.Title} cropped to {film.Shape}, {film.Keys?.Count ?? 0} positions, {film.Cuts?.Count ?? 0} scene changes",
                ["onWindowChanged"] = view.CreateAction(onWindowChanged),
            },
            // A new video starts a new player; a changed crop must not restart it
            key: $"player-{film.Id}",
            style: ["w-full"],
            file: file,
            line: line);
    }
}

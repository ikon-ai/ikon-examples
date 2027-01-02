/// <summary>The screen the trailer plays on, drawn in the browser by frontend-node/src/lib/trailer.</summary>
public static class TrailerNodes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <param name="film">From <see cref="ToScreen"/>.</param>
    /// <param name="play">Plays the film from its start each time this changes. Null waits for the person.</param>
    public static void TrailerScreen(this UIView view, string film, string? play, string[]? style = null, string? key = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode("trailer-screen", new Dictionary<string, object?> { ["film"] = film, ["play"] = play }, key: key, style: style, file: file, line: lineNumber);

    public static string ToScreen(Film film)
    {
        var cut = Cut.Of(film);
        return JsonSerializer.Serialize(new
        {
            film.Id,
            film.Script.Title,
            film.Script.Tagline,
            film.Script.Release,
            film.Script.Letters,
            Music = film.Music?.Url,
            cut.Seconds,
            cut.TitleAt,
            Shots = film.Shots.Select(s => new { Picture = s.Picture?.Url, Clip = s.Clip?.Url }),
            Pieces = cut.Pieces.Select(p => new { Kind = p.Kind.ToString().ToLowerInvariant(), p.Start, p.Seconds, p.Shot, p.Words }),
            Voices = cut.Voices.Select(v => new { Url = film.Shots[v.Shot].Voice?.Url, v.At, v.Seconds }),
        }, Json);
    }
}

/// <summary>The table seen from above, drawn in the browser by frontend-node/src/lib/parley.</summary>
public static class TableNode
{
    /// <param name="free">The plate that waits for the reader, or null.</param>
    /// <param name="talking">The seats of the people who are saying something right now.</param>
    /// <param name="saying">What the reader is saying right now. Nobody else's unchecked words are drawn.</param>
    /// <param name="now">The line that is being heard, or null.</param>
    /// <param name="said">Newest last, each in the reader's language.</param>
    /// <param name="tagOf">What a page gets in place of a seat's id, which for a person is their user id.</param>
    public static void Table(this UIView view, IReadOnlyList<Seat> seats, string? you, string? free, IReadOnlyCollection<string> talking, string? saying, IReadOnlyList<Line> said, Line? now, string language, string guestLabel, Func<string, string> tagOf,
        [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "parley-table",
            new Dictionary<string, object?>
            {
                ["seats"] = seats.Select(s => new Dictionary<string, object?>
                {
                    ["id"] = tagOf(s.Id),
                    ["name"] = s.Name,
                    ["language"] = Languages.Of(s.Language).Name,
                    ["lang"] = s.Language,
                    ["plate"] = s.Plate,
                    ["words"] = s.Id == you && saying is { Length: > 0 } ? saying : said.LastOrDefault(l => l.SeatId == s.Id)?.Original ?? "",
                    ["isTalking"] = talking.Contains(s.Id) || now?.SeatId == s.Id,
                    ["isYou"] = s.Id == you,
                    ["label"] = s.IsGuest ? guestLabel : "",
                }).ToList(),
                ["lines"] = said.TakeLast(12).Select(l => new Dictionary<string, object?>
                {
                    ["number"] = l.Number,
                    ["name"] = l.Name,
                    ["text"] = l.For(language)!.Text,
                    ["note"] = l.For(language)!.Note ?? "",
                    ["original"] = l.Language == language ? "" : l.Original,
                    ["lang"] = l.Language,
                }).ToList(),
                ["language"] = language,
                ["free"] = free ?? "",
                ["content"] = string.Join("\n", said.TakeLast(12).Select(l => $"{l.Name}: {l.For(language)!.Text}")),
            },
            file: file,
            line: lineNumber);
}

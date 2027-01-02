/// <summary>A place in a piece for something that nobody has said yet.</summary>
/// <param name="Index">Which gap of the piece it is, counted through all its words.</param>
public sealed record Gap(string PieceId, int Index, string Question);

/// <summary>Finds and fills the gaps, which are written in the words of a piece as "[Which day?]".</summary>
public static partial class Gaps
{
    [GeneratedRegex(@"\[([^\[\]\n]{1,80})\]")]
    public static partial Regex Pattern();

    public static IEnumerable<Gap> Of(Piece piece) =>
        piece.Words.SelectMany(w => Pattern().Matches(w)).Select((m, i) => new Gap(piece.Id, i, m.Groups[1].Value.Trim()));

    /// <summary>How many gaps a piece has before one of its <see cref="Piece.Words"/>. The gaps are numbered through the whole piece, so the page counts on from here.</summary>
    /// <param name="field">The place in <see cref="Piece.Words"/>.</param>
    public static int Before(Piece piece, int field) => piece.Words.Take(field).Sum(w => Pattern().Count(w));

    /// <summary>The piece with a person's words in one of its gaps.</summary>
    public static Piece Fill(Piece piece, int index, string answer)
    {
        var at = 0;
        return piece.With((words, _) => Pattern().Replace(words, m => at++ == index ? answer : m.Value));
    }
}

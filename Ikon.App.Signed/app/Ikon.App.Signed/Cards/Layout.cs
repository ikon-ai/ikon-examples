/// <summary>Where a signature lies on the card.</summary>
/// <param name="Page">From 0. Page 0 is the inside of the front.</param>
/// <param name="Width">How wide its paper is on the page.</param>
/// <param name="Turn">In radians.</param>
public sealed record Spot(string Id, int Page, double X, double Y, double Width, double Turn);

/// <summary>Finds a place for everybody. The card gets more pages when it needs them.</summary>
public static class Layout
{
    public const double PageWidth = 1000;
    public const double PageHeight = 1400;

    /// <summary>The paper of a signature is this wide in its own units.</summary>
    public const double PieceWidth = 460;

    /// <summary>Up to this many people write large, in one column on each page. More people write in two.</summary>
    public const int MostLarge = 6;

    private const double LargeWidth = 800;
    private const double Edge = 50;
    private const double Gap = 30;
    private const double MostSpare = 120;
    // A line of handwriting takes about this much
    private const int LettersOnLine = 22;
    private const double LineHeight = 40;
    private const double MostTurn = 0.016;

    /// <summary>The order on the pages: as people came, or as they are sung, so that the pages turn only forward during the song.</summary>
    public static IReadOnlyList<Signature> Order(Card card)
    {
        var sung = card.Song?.Sung.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i) ?? [];
        return [.. card.Signatures.OrderBy(s => sung.GetValueOrDefault(s.Id, int.MaxValue)).ThenBy(s => s.Number)];
    }

    /// <summary>About how high the paper for some words is. The browser of whoever writes them measures it exactly a moment later.</summary>
    public static double HeightFor(string words) => Math.Clamp((words.Length / LettersOnLine + 2.5) * LineHeight, CardRules.LowestPiece, CardRules.HighestPiece);

    /// <summary>
    /// People go to the columns of two facing pages by turns. So the card fills evenly, and somebody who grows or comes later doesn't move the others to another column.
    /// </summary>
    /// <param name="pieces">Each signature and how high its paper is, in the order they should have.</param>
    public static IReadOnlyList<Spot> Arrange(IReadOnlyList<(string Id, double Height)> pieces)
    {
        var isLarge = pieces.Count <= MostLarge;
        var width = isLarge ? LargeWidth : PieceWidth - 10;
        double[] lefts = isLarge ? [(PageWidth - LargeWidth) / 2] : [30, PageWidth - 30 - width];
        var spots = new List<Spot>();
        var columns = NewSpread();
        var (firstPage, turn) = (0, 0);

        foreach (var (id, height) in pieces)
        {
            var high = Math.Clamp(height, CardRules.LowestPiece, CardRules.HighestPiece) * width / PieceWidth;
            var column = Enumerable.Range(0, columns.Count).Select(i => (turn + i) % columns.Count).Cast<int?>().FirstOrDefault(c => HeightOf(columns[c!.Value]) + high <= PageHeight - 2 * Edge);

            if (column == null)
            {
                Lay();
                (columns, firstPage, turn, column) = (NewSpread(), firstPage + 2, 0, 0);
            }

            columns[column.Value].Add((id, high));
            turn++;
        }

        Lay();
        return spots;

        List<List<(string Id, double High)>> NewSpread() => [.. Enumerable.Range(0, 2 * lefts.Length).Select(_ => new List<(string, double)>())];

        void Lay()
        {
            for (var c = 0; c < columns.Count; c++)
            {
                // What is left of a column goes between its papers, but not so much that they look lost
                var spare = Math.Min(MostSpare, (PageHeight - 2 * Edge - HeightOf(columns[c])) / (columns[c].Count + 1));
                var y = Edge + spare;

                foreach (var (id, high) in columns[c])
                {
                    // Papers that people laid down by hand are never quite straight
                    spots.Add(new Spot(id, firstPage + c / lefts.Length, lefts[c % lefts.Length], y, width, ((StableHash(id) % 201) / 100.0 - 1) * MostTurn));
                    y += high + Gap + spare;
                }
            }
        }
    }

    private static double HeightOf(List<(string Id, double High)> column) => column.Sum(p => p.High) + Gap * column.Count;

    /// <summary>The same for the same text on every run, which <see cref="string.GetHashCode()"/> isn't.</summary>
    private static int StableHash(string text) => text.Aggregate(17, (h, c) => unchecked(((h * 31) + c) & 0x7fffffff));
}

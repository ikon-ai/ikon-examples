/// <summary>What a printed page holds.</summary>
public enum PieceKind
{
    Cover,
    TitlePage,
    ChapterTitle,
    Text,
    Quote,
    TimelineTitle,
    TimelineRow,
    Colophon,
}

/// <param name="Text">The words of the piece. For a row of the timeline, the sentence.</param>
/// <param name="Label">For a row of the timeline, the year and the place.</param>
/// <param name="Lines">How many lines of the page it takes.</param>
public sealed record Piece(PieceKind Kind, string Text, string Label, int Lines);

/// <param name="Number">The number printed on it, or 0 for a page without one.</param>
public sealed record Leaf(int Number, IReadOnlyList<Piece> Pieces);

/// <summary>
/// Lays a book out as pages of a fixed size, for printing. The size of a page is counted in lines of a fixed number of letters,
/// and the print page draws its type in proportion to the paper, so that a line here is a line there.
/// </summary>
public static class Pages
{
    public const int LinesOnPage = 27;
    public const int LettersOnLine = 48;

    /// <summary>A pull quote is set larger, so its line holds fewer letters.</summary>
    public const int LettersOnQuoteLine = 32;

    private const int TitleLines = 7;

    public static int LinesOf(string text, int letters = LettersOnLine)
    {
        // Words wrap whole, so a line holds a little less than its width
        var lines = 1;
        var used = 0;

        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (used > 0 && used + 1 + word.Length > letters)
            {
                lines++;
                used = 0;
            }

            used += (used > 0 ? 1 : 0) + word.Length;
        }

        return lines;
    }

    /// <param name="colophon">What the last page says about how the book was made.</param>
    /// <param name="years">The title of the timeline, in the book's language.</param>
    public static IReadOnlyList<Leaf> Lay(BookView book, string colophon, string years = "The years")
    {
        var pages = new List<Leaf> { new(0, [new Piece(PieceKind.Cover, book.Title, "", LinesOnPage)]), new(0, [new Piece(PieceKind.TitlePage, book.Title, "", LinesOnPage)]) };
        var page = new List<Piece>();
        var used = 0;
        var number = 3;

        void Turn()
        {
            if (page.Count > 0)
            {
                pages.Add(new Leaf(number++, page));
                (page, used) = ([], 0);
            }
        }

        void Put(Piece piece)
        {
            if (used + piece.Lines > LinesOnPage)
            {
                Turn();
            }

            page.Add(piece);
            used += piece.Lines;
        }

        foreach (var chapter in book.Chapters)
        {
            Turn();
            Put(new Piece(PieceKind.ChapterTitle, chapter.Title, "", TitleLines));

            for (var p = 0; p < chapter.Paragraphs.Count; p++)
            {
                // A paragraph that does not fit goes on over the page, a sentence at a time
                var rest = chapter.Paragraphs[p].Select(l => l.Text).ToList();

                while (rest.Count > 0)
                {
                    var count = rest.Count;

                    while (count > 1 && used + 1 + LinesOf(string.Join(' ', rest.Take(count))) > LinesOnPage)
                    {
                        count--;
                    }

                    // Not even the first sentence fits under what the page already holds: the page is turned and the paragraph measured again,
                    // so that it is not split after one sentence when all of it fits on the new page
                    if (count == 1 && used > 0 && used + 1 + LinesOf(rest[0]) > LinesOnPage)
                    {
                        Turn();
                        continue;
                    }

                    // No single line is left to stand alone at the top of the next page: one more sentence goes over with it,
                    // or the whole paragraph does when it has only the one to give
                    if (count < rest.Count && LinesOf(string.Join(' ', rest.Skip(count))) <= 1)
                    {
                        if (count > 1)
                        {
                            count--;
                        }
                        else if (used > 0 && LinesOf(string.Join(' ', rest)) + 1 <= LinesOnPage)
                        {
                            Turn();
                            continue;
                        }
                    }

                    var text = string.Join(' ', rest.Take(count));
                    Put(new Piece(PieceKind.Text, text, "", LinesOf(text) + 1));
                    rest.RemoveRange(0, count);
                }

                // The pull quote stands after the first paragraph, where a reader has met the voice
                if (p == 0 && chapter.Quote is { } quote)
                {
                    // A line of a quote is one and a half lines high, and it has a line of space above and below
                    Put(new Piece(PieceKind.Quote, quote, "", (LinesOf(quote, LettersOnQuoteLine) * 3 + 1) / 2 + 2));
                }
            }
        }

        if (book.Timeline.Count > 0)
        {
            Turn();
            Put(new Piece(PieceKind.TimelineTitle, years, "", TitleLines));

            var rows = book.Timeline.Select(entry => new Piece(PieceKind.TimelineRow, entry.Text, entry.Place is { } place ? $"{entry.Year.ToString(CultureInfo.InvariantCulture)} · {place}" : entry.Year.ToString(CultureInfo.InvariantCulture), LinesOf(entry.Text) + 2)).ToList();

            for (var i = 0; i < rows.Count; i++)
            {
                // The last year does not stand alone on a page: when it would, the one before goes over with it
                if (i == rows.Count - 2 && page.Count > 1 && used + rows[i].Lines <= LinesOnPage && used + rows[i].Lines + rows[i + 1].Lines > LinesOnPage)
                {
                    Turn();
                }

                Put(rows[i]);
            }
        }

        Turn();
        pages.Add(new Leaf(0, [new Piece(PieceKind.Colophon, colophon, "", LinesOnPage)]));
        return pages;
    }
}

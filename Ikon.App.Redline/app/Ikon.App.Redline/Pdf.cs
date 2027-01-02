using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

/// <summary>Takes the words out of a PDF, page by page, on this server. No service reads the file.</summary>
public static class Pdf
{
    // A full page of small print has a few thousand letters. A page with more than this is not text to read
    private const int MostLettersOnAPage = 60_000;

    /// <returns>The text of each page as lines.</returns>
    /// <param name="stop">Ends the reading between two pages. A page that is being read is read to its end.</param>
    public static IReadOnlyList<string> Pages(byte[] file, SourceLimits limits, CancellationToken stop = default)
    {
        // Before the reader unpacks anything: a small file can hold a part that unpacks to gigabytes
        if (Packed.WhyNot(file, stop) is { } whyNot)
        {
            throw new SourceException(whyNot);
        }

        try
        {
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(file);

            if (pdf.NumberOfPages > limits.Pages)
            {
                throw new SourceException($"This version has {pdf.NumberOfPages} pages. The most is {limits.Pages}.");
            }

            var pages = new List<string>();
            var chars = 0;

            for (var number = 1; number <= pdf.NumberOfPages; number++)
            {
                stop.ThrowIfCancellationRequested();
                var page = pdf.GetPage(number);

                if (page.Letters.Count > MostLettersOnAPage)
                {
                    throw new SourceException($"Page {number} of the PDF has more on it than a page of text has. Redline doesn't read it.");
                }

                var text = ContentOrderTextExtractor.GetText(page);
                chars += text.Length;

                // The layout counts again and says it in its own words. This stops the reading of a file that is far too long
                if (chars > limits.RawChars)
                {
                    throw new SourceException($"This version is longer than {limits.Chars / 1000},000 characters, the most a version can have.");
                }

                pages.Add(text);
            }

            return pages;
        }
        catch (Exception e) when (e is not SourceException and not OperationCanceledException)
        {
            throw new SourceException("This PDF can't be read. It may be damaged or locked with a password.");
        }
    }
}

/// <summary>Which pictures and files the server opens at all, and how many a report holds. The page states these numbers.</summary>
public static class Picture
{
    public const int Smallest = 200;

    /// <summary>The page makes a picture at most 1600 pixels on its longer side before sending it. A file of a few bytes can claim to be 20,000 pixels wide, and decoding such a file would take all of the server's memory.</summary>
    public const int Largest = 3200;

    /// <summary>The longest side of the picture that is kept and that a model reads.</summary>
    public const int Kept = 1280;

    /// <summary>The most receipts in one report.</summary>
    public const int MostInReport = 12;

    /// <summary>The most reports one person keeps.</summary>
    public const int MostReports = 8;

    /// <summary>The largest PDF, in bytes.</summary>
    public const int LargestPdf = 2 * 1024 * 1024;

    /// <summary>The largest picture as it arrives, in bytes.</summary>
    public const int LargestPicture = 3 * 1024 * 1024;

    /// <returns>Why a picture of this size is not opened, or null.</returns>
    public static string? WhyNot(int width, int height) => width < Smallest || height < Smallest ? "That picture is too small to read. Take it closer."
        : width > Largest || height > Largest ? "That picture is too large. Try again."
        : null;

    /// <summary>The most pages a PDF may have. A model is paid for each page, and a receipt or an invoice is short.</summary>
    public const int MostPdfPages = 5;

    /// <summary>The most bytes that are unpacked from a PDF to count its pages.</summary>
    private const int MostUnpacked = 8 * 1024 * 1024;

    /// <summary>Whether the bytes begin as a PDF does.</summary>
    public static bool IsPdf(ReadOnlySpan<byte> bytes) => bytes.Length > 5 && bytes[..5].SequenceEqual("%PDF-"u8);

    /// <summary>
    /// Counts a PDF's pages without opening it as a document: its page objects, and the largest count a page tree states, whichever is more. Newer PDFs pack their objects into compressed streams, which are unpacked and searched too.
    /// The count can be too high, because bookmarks state counts too.
    /// </summary>
    /// <returns>The pages, or null when they can't be counted: no page was found, or a packed stream could not be unpacked.</returns>
    public static int? PdfPages(ReadOnlySpan<byte> pdf)
    {
        var pages = PageObjects(pdf);
        var stated = LargestCount(pdf);
        var unpacked = 0;

        for (var rest = pdf; rest.IndexOf("/ObjStm"u8) is >= 0 and var found;)
        {
            rest = rest[(found + 7)..];

            if (rest.IndexOf("stream"u8) is not (>= 0 and var start))
            {
                return null;
            }

            var body = rest[(start + 6)..];
            body = body.StartsWith("\r\n"u8) ? body[2..] : body.StartsWith("\n"u8) ? body[1..] : body;

            if (body.IndexOf("endstream"u8) is not (>= 0 and var end) || Unpack(body[..end], MostUnpacked - unpacked) is not { } objects)
            {
                return null;
            }

            unpacked += objects.Length;
            pages += PageObjects(objects);
            stated = Math.Max(stated, LargestCount(objects));
            rest = body[end..];
        }

        return Math.Max(pages, stated) is > 0 and var most ? most : null;
    }

    /// <returns>Why a PDF of this many pages is not read, or null.</returns>
    public static string? WhyNotPdf(int? pages) =>
        pages == null ? "This PDF's pages can't be counted, so it is not read. Add a picture of the receipt instead."
        : pages > MostPdfPages ? string.Create(CultureInfo.InvariantCulture, $"That PDF has {pages} pages. A PDF can have {MostPdfPages}.")
        : null;

    private static byte[]? Unpack(ReadOnlySpan<byte> packed, int most)
    {
        try
        {
            using var from = new System.IO.Compression.ZLibStream(new MemoryStream(packed.ToArray()), System.IO.Compression.CompressionMode.Decompress);
            using var to = new MemoryStream();
            var buffer = new byte[16 * 1024];

            while (from.Read(buffer) is > 0 and var read)
            {
                to.Write(buffer, 0, read);

                // A few bytes can unpack to gigabytes
                if (to.Length > most)
                {
                    return null;
                }
            }

            return to.ToArray();
        }
        catch (InvalidDataException)
        {
            // Not packed this way, or damaged: the pages can't be counted, and the caller refuses the file
            return null;
        }
    }

    private static int PageObjects(ReadOnlySpan<byte> data)
    {
        var pages = 0;

        while (data.IndexOf("/Type"u8) is >= 0 and var found)
        {
            data = data[(found + 5)..];
            var name = data.TrimStart(" \r\n\t"u8);

            // "/Pages" is the tree that holds the pages
            if (name.StartsWith("/Page"u8) && !name.StartsWith("/Pages"u8))
            {
                pages++;
            }
        }

        return pages;
    }

    private static int LargestCount(ReadOnlySpan<byte> data)
    {
        var largest = 0;

        while (data.IndexOf("/Count"u8) is >= 0 and var found)
        {
            data = data[(found + 6)..];
            var digits = data.TrimStart(" \r\n\t"u8);
            var (value, length) = (0, 0);

            while (length < digits.Length && length < 7 && digits[length] is >= (byte)'0' and <= (byte)'9')
            {
                value = value * 10 + (digits[length] - '0');
                length++;
            }

            largest = Math.Max(largest, value);
        }

        return largest;
    }
}

using System.IO.Compression;
using System.Xml;

/// <summary>Takes the words out of a Word file (.docx) on this server. A .docx is a zip of XML, and both can be built to hurt whoever opens them, so every step has a limit:
/// only the parts with text are unpacked (the body, the notes, the headers and the footers), together only up to a size, and their XML is read with no DTD, no entities of its own, no fetching of anything
/// and no deeper than a document nests.</summary>
public static class Docx
{
    /// <summary>The most that the parts with text may unpack to, together.</summary>
    public const long MostUnpacked = 24L * 1024 * 1024;

    /// <summary>A real document has a few dozen parts. An archive with more than this is not opened.</summary>
    public const int MostParts = 2000;

    /// <summary>A document nests its elements a few dozen deep. A file that nests them deeper is built to fill the reader's memory.</summary>
    public const int DeepestElement = 256;

    private const string Body = "word/document.xml";
    private const string Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    // "All prices exclude VAT" often stands in a footer, and a fee in a footnote. They are read after the body, each once
    private static readonly string[] Notes = ["word/footnotes.xml", "word/endnotes.xml"];

    private static bool IsEdge(string name) => (name.StartsWith("word/header", StringComparison.Ordinal) || name.StartsWith("word/footer", StringComparison.Ordinal)) && name.EndsWith(".xml", StringComparison.Ordinal) && !name.AsSpan(5).Contains('/');

    /// <returns>The text, a line for each paragraph and each row of a table, with a form feed where a page begins.</returns>
    /// <param name="mostUnpacked">The most bytes that are unpacked. The size that the archive states for the part is not believed: the bytes are counted as they come.</param>
    public static string Text(byte[] file, DocLimits limits, CancellationToken stop = default, long mostUnpacked = MostUnpacked)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);

            if (zip.Entries.Count > MostParts)
            {
                throw new DocException("This Word file has far more parts than a document has. Shortlist doesn't read it.");
            }

            if (zip.Entries.FirstOrDefault(e => e.FullName.Equals(Body, StringComparison.Ordinal)) is not { } part)
            {
                throw new DocException("This is not a Word document (.docx). An older .doc can be saved as .docx or PDF.");
            }

            // One count for all parts: the bytes are counted as they come out, so the size that the archive states is never believed
            var count = new Count(mostUnpacked);
            var text = new StringBuilder(ReadPart(part, count, limits, stop, 0));
            var said = new HashSet<string>(StringComparer.Ordinal);

            foreach (var other in zip.Entries.Where(e => Notes.Contains(e.FullName) || IsEdge(e.FullName)).OrderBy(e => Notes.Contains(e.FullName) ? 0 : 1).ThenBy(e => e.FullName, StringComparer.Ordinal))
            {
                // A header that every section repeats is said once
                foreach (var line in ReadPart(other, count, limits, stop, text.Length).Replace('\f', '\n').Split('\n').Select(l => l.Trim()).Where(l => l.Any(char.IsLetterOrDigit) && said.Add(l)))
                {
                    text.Append("\n\n").Append(line);
                }
            }

            return text.ToString();
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or TooMuchException or NotSupportedException or EndOfStreamException)
        {
            throw new DocException(e is TooMuchException ? "This Word file unpacks to far more than its size. Shortlist doesn't read it." : "The Word file can't be read. It may be damaged or locked with a password.");
        }
    }

    // What says how a paragraph looks and holds none of its words. A tab stop in it is no tab in the text
    private static readonly HashSet<string> Looks = new(StringComparer.Ordinal) { "sectPr", "pPr", "rPr", "tblPr", "tcPr", "trPr", "tblGrid" };

    private static string ReadPart(ZipArchiveEntry part, Count count, DocLimits limits, CancellationToken stop, int before)
    {
        using var unpacked = new Capped(part.Open(), count);
        using var xml = XmlReader.Create(unpacked, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 1024,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = false,
        });
        return Read(xml, limits, stop, before);
    }

    // What holds words that are not the document's: text that a tracked change moved away, which stands again where it was moved to
    private static readonly HashSet<string> Gone = new(StringComparer.Ordinal) { "moveFrom" };

    /// <param name="before">How many characters the parts before this one gave.</param>
    private static string Read(XmlReader xml, DocLimits limits, CancellationToken stop, int before)
    {
        var text = new StringBuilder();
        var (cells, nodes, skippedAt, isText, isFirstCell, sinceBreak) = (0, 0, -1, false, true, 0);

        void Add(string words)
        {
            sinceBreak = words == "\f" ? 0 : sinceBreak + words.Count(char.IsLetterOrDigit);

            if (before + text.Length + words.Length > limits.RawChars)
            {
                throw new DocException($"The document is longer than {limits.Chars / 1000},000 characters, the most a document can have.");
            }

            text.Append(words);
        }

        while (xml.Read())
        {
            if (++nodes % 4096 == 0)
            {
                stop.ThrowIfCancellationRequested();
            }

            if (xml.Depth > DeepestElement)
            {
                throw new XmlException("The file nests its elements deeper than a document does");
            }

            if (skippedAt >= 0)
            {
                if (xml.NodeType == XmlNodeType.EndElement && xml.Depth == skippedAt)
                {
                    skippedAt = -1;
                }

                continue;
            }

            if (xml.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace or XmlNodeType.CDATA)
            {
                if (isText)
                {
                    Add(xml.Value);
                }

                continue;
            }

            // A text box is written twice, as a drawing and as a picture of it for older programs. The second is left out
            if (xml.NodeType == XmlNodeType.Element && xml.NamespaceURI == Compatibility && xml.LocalName == "Fallback")
            {
                skippedAt = xml.IsEmptyElement ? -1 : xml.Depth;
                continue;
            }

            if (xml.NamespaceURI != Word)
            {
                continue;
            }

            if (xml.NodeType == XmlNodeType.Element)
            {
                switch (xml.LocalName)
                {
                    case var looks when Looks.Contains(looks) || Gone.Contains(looks):
                        skippedAt = xml.IsEmptyElement ? -1 : xml.Depth;
                        break;

                    // Text that a tracked change deleted is "delText", and the words of a field's code are "instrText". Neither is read
                    case "t":
                        isText = !xml.IsEmptyElement;
                        break;
                    // The layout turns a tab between two figures into a bar, and any other into a space
                    case "tab":
                        Add("\t");
                        break;
                    case "noBreakHyphen":
                        Add("-");
                        break;
                    case "br" or "cr":
                        Add(xml.GetAttribute("type", Word) == "page" ? "\f" : "\n");
                        break;

                    // Word notes where a page began when it last laid the file out. After a page break set by hand it notes the same place again, and that is one page, not two
                    case "lastRenderedPageBreak" when cells == 0 && sinceBreak > 0:
                        Add("\f");
                        break;
                    // A bar between the cells of a row, so that the figures of two columns never read as one number
                    case "tc":
                        Add(cells == 0 && isFirstCell ? "" : " | ");
                        (cells, isFirstCell) = (cells + 1, false);
                        break;
                    case "tr":
                        isFirstCell = true;
                        break;
                }
            }
            else if (xml.NodeType == XmlNodeType.EndElement)
            {
                switch (xml.LocalName)
                {
                    case "t":
                        isText = false;
                        break;

                    case "tc":
                        cells = Math.Max(0, cells - 1);
                        break;
                    case "tr":
                        Add("\n\n");
                        break;
                    case "p":
                        Add(cells > 0 ? " " : "\n\n");
                        break;
                }
            }
        }

        return text.ToString();
    }

    private sealed class TooMuchException() : Exception("The part unpacks to more than is read");

    /// <summary>How many bytes have come out of the archive, over all its parts, and how many may.</summary>
    private sealed class Count(long most)
    {
        private long _read;

        public long Read => _read;

        public void Add(int read) => _read = _read + read > most ? throw new TooMuchException() : _read + read;
    }

    /// <summary>Lets through a number of bytes and no more.</summary>
    private sealed class Capped(Stream inner, Count count) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => count.Read; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int length)
        {
            var read = inner.Read(buffer, offset, length);
            count.Add(read);
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

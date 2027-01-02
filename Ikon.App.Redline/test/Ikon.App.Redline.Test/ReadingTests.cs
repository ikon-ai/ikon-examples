using System.IO.Compression;

public class ReadingTests
{
    private static readonly SourceLimits Loose = new(Least: 1);

    [Fact]
    public void LinesOfAPdfBecomeParagraphsAndAClauseNumberBeginsOne()
    {
        var page = "7. Liability\n7.1 Neither party is liable to the other for loss of profit or for indirect or conse-\nquential loss of any kind whatsoever.\n7.2 The total liability is limited\nto EUR 500,000.\n(a) in any year; and\n(b) in total.";
        var source = Reading.FromPages("c", [page], Loose);
        Assert.Equal(
            ["7. Liability", "7.1 Neither party is liable to the other for loss of profit or for indirect or consequential loss of any kind whatsoever.", "7.2 The total liability is limited to EUR 500,000.", "(a) in any year; and", "(b) in total."],
            source.Paragraphs);
    }

    [Fact]
    public void AHeadingWithItsNumberIsAParagraphOfItsOwnAlsoWithoutAnEmptyLine()
    {
        var source = Reading.FromText("c", "2. Required Information\nYou must provide a valid email address in order to complete the signup process, and more.\nB. Account Terms\nShort version: accounts have terms and they are set out in this part of the text.", Loose);
        Assert.Equal(4, source.Paragraphs.Count);
        Assert.Equal("2. Required Information", source.Paragraphs[0]);
        Assert.Equal("B. Account Terms", source.Paragraphs[2]);
    }

    [Fact]
    public void AWordWrittenWithHyphensKeepsTheOneItWasCutAt()
    {
        var source = Reading.FromPages("c", ["The parties agree on a state-of-the-\nart process for all deliveries made here."], Loose);
        Assert.Contains("state-of-the-art", source.Paragraphs[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ASentenceGoesOnOverThePageAndRunningTitlesAndPageNumbersAreLeftOut()
    {
        string[] names = ["alpha", "bravo", "charlie", "delta"];
        var pages = names.Select((name, p) => $"Supply Agreement v{p + 1}\n\nThe Supplier shall deliver the {name} goods and shall keep\n\n{p + 1}\n").ToList();
        var source = Reading.FromPages("c", pages, Loose);
        Assert.Single(source.Paragraphs);
        Assert.DoesNotContain("Supply Agreement", source.Paragraphs[0], StringComparison.Ordinal);
        Assert.Contains("alpha goods and shall keep The Supplier shall deliver the bravo goods", source.Paragraphs[0], StringComparison.Ordinal);
        Assert.Equal(4, source.Pages);
    }

    [Fact]
    public void ANumberAtTheEndOfATextWithoutPagesIsNoPageNumber()
    {
        Assert.Equal(["Minimum order, units", "1000"], Reading.FromText("c", "Minimum order, units\n\n1000", Loose).Paragraphs);
        Assert.Equal("500", Reading.FromText("c", Docx.Text(Zip("word/document.xml", Word("<w:p><w:r><w:t>Total price</w:t></w:r></w:p><w:p><w:r><w:t>500</w:t></w:r></w:p>"))), Loose).Paragraphs[^1]);
    }

    [Fact]
    public void ALoneNumberAtTheEdgeOfAPageIsLeftOutOnlyWhenItCountsUpWithThePages()
    {
        // The same amount at the foot of every page is no page number, and neither is the last line of a price list
        var amounts = Enumerable.Range(0, 4).Select(p => $"The price of lot {(char)('a' + p)} is set out below.\n\n500").ToList();
        Assert.Equal(4, Regex.Count(string.Join("\n", Reading.FromPages("c", amounts, Loose).Paragraphs), @"\b500\b"));
        var numbered = Enumerable.Range(0, 4).Select(p => $"The price of lot {(char)('a' + p)} is set out below.\n\nPage {p + 3} of 9").ToList();
        Assert.DoesNotContain(Reading.FromPages("c", numbered, Loose).Paragraphs, p => p.Contains("Page", StringComparison.Ordinal));
    }

    [Fact]
    public void RowsOfATableThatRepeatOnEveryPageAreNoRunningTitle()
    {
        var pages = Enumerable.Range(0, 6).Select(p => $"Bearing {p} 10,50 12,75\nHousing {p} 20,50 22,75\nSection 4\nThe list of page {(char)('a' + p)} goes on here with more words.").ToList();
        var text = string.Join("\n", Reading.FromPages("c", pages, Loose).Paragraphs);
        Assert.Equal((6, 6, 6), (Regex.Count(text, "Bearing"), Regex.Count(text, "Housing"), Regex.Count(text, "Section 4")));
    }

    [Theory]
    [InlineData("3.4 If a delivery is late, the Buyer may claim liquidated damages under\nclause 3.5 within 10 days of the delay.")]
    [InlineData("3.4 If a delivery is late, the Buyer may claim liquidated damages under clause\n3.5 within 10 days of the delay.")]
    [InlineData("3.4 Interest on a late payment runs at\n8.5 per cent a year until it is paid.")]
    [InlineData("3.4 Neither\nparty may assign this Agreement without consent.")]
    public void ALineThatWasWrappedBeforeAPointerOrAFigureBeginsNoClause(string text) => Assert.Single(Reading.FromPages("c", ["3. Damages\n" + text], Loose).Paragraphs.Skip(1));

    [Fact]
    public void ATextFileOfAnOlderProgramKeepsItsCurrencySigns()
    {
        var (euro, pound) = (Reading.Decode([0x80, (byte)'5', (byte)'0', (byte)'0']), Reading.Decode([0xA3, (byte)'5', (byte)'0', (byte)'0']));
        Assert.Equal(("€500", "£500"), (euro, pound));
        Assert.Equal("1. Price", Reading.Decode([0xEF, 0xBB, 0xBF, .. "1. Price"u8]));
        Assert.Equal("1. Price", Reading.Decode([0xFF, 0xFE, .. Encoding.Unicode.GetBytes("1. Price")]));
        Assert.Equal("Fee €5", Reading.Decode(Encoding.UTF8.GetBytes("Fee €5")));
    }

    [Fact]
    public void WorkOnAFileStopsWhenItIsToldTo()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var lines = string.Join("\n", Enumerable.Repeat("a-", 3000));
        Assert.Throws<OperationCanceledException>(() => Reading.FromText("c", lines, Loose, stop.Token));
        Assert.Throws<OperationCanceledException>(() => Docx.Text(Zip("word/document.xml", Word("<w:p><w:r><w:t>Text.</w:t></w:r></w:p>")), stop: stop.Token));
    }

    [Fact]
    public void ManyBrokenWordsAndManyEmptyLinesAreReadOnce()
    {
        // Each of these was quadratic: a paragraph that was copied whole for every line, and empty lines that were gone over to the end for every one of them
        var hyphens = Reading.FromText("c", string.Join("\n", Enumerable.Repeat("a-", 60_000)), new SourceLimits(Chars: 1_000_000, Least: 1));
        Assert.Equal(60_001, hyphens.Paragraphs.Single().Length);
        var empty = Reading.FromText("c", "word" + new string('\n', 200_000) + "\fnext", new SourceLimits(Chars: 1_000_000, Least: 1));
        Assert.Equal(["word next"], empty.Paragraphs);
    }

    [Fact]
    public void ATextIsRefusedByItsSizeBeforeAnyWorkIsDoneOnIt()
    {
        var limits = new SourceLimits(Chars: 400, Least: 1);
        Assert.Throws<SourceException>(() => Reading.FromText("c", new string('\n', limits.RawChars + 1), limits));
        Assert.Throws<SourceException>(() => Reading.FromPages("c", [new string(' ', limits.RawChars), "x"], limits));
    }

    [Fact]
    public void HalfAnEmojiIsMendedAndAWholeOneIsOneMark()
    {
        var source = Reading.FromText("c", "\uD83D Delivery within 30 days \uDDF9", Loose);
        Assert.DoesNotContain(source.Paragraphs[0], char.IsSurrogate);
        var diff = Words.Diff("🗹 Delivery within 30 days", "🗹 Delivery within 14 days");
        Assert.Equal(new Hunk("30", "14"), diff.Hunks.Single());
        Assert.Equal(PairKind.Changed, Some.Compared("1. Sale\n\n1.1 🗹 Delivery within 30 days", "1. Sale\n\n1.1 🗹 Delivery within 14 days").Old("1.1").Kind);
        Assert.Equal("a\uFFFDb", Plain.Chars("a\uD83Db"));
    }

    [Fact]
    public void WhatIsOverALimitIsRefused()
    {
        string[] pages = ["The first page has words.", "The second has other ones.", "A third says something else.", "And the fourth ends it all."];
        Assert.Throws<SourceException>(() => Reading.FromPages("c", pages, new SourceLimits(Pages: 3, Least: 1)));
        Assert.Equal(4, Reading.FromPages("c", pages, new SourceLimits(Pages: 4, Least: 1)).Pages);
        Assert.Throws<SourceException>(() => Reading.FromText("c", new string('a', 500), new SourceLimits(Chars: 400, Least: 1)));
        Assert.Throws<SourceException>(() => Reading.FromText("c", string.Join("\n\n", Enumerable.Repeat("A paragraph.", 6)), new SourceLimits(Paragraphs: 5, Least: 1)));
        Assert.Throws<SourceException>(() => Reading.FromText("c", "Too short.", new SourceLimits(Least: 200)));
        Assert.Equal(5, Reading.FromText("c", string.Join("\n\n", Enumerable.Repeat("A paragraph.", 5)), new SourceLimits(Paragraphs: 5, Least: 1)).Paragraphs.Count);
    }

    private static byte[] Zip(string part, string content)
    {
        var bytes = new MemoryStream();

        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(part, CompressionLevel.Optimal).Open());
            writer.Write(content);
        }

        return bytes.ToArray();
    }

    private static string Word(string body) => $"<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{body}</w:body></w:document>";

    [Fact]
    public void AWordFileGivesItsParagraphsWithoutWhatATrackedChangeTookOut()
    {
        var file = Zip("word/document.xml", Word(
            "<w:p><w:r><w:t>7.1 The Buyer</w:t></w:r><w:r><w:tab/><w:t xml:space=\"preserve\">shall pay </w:t></w:r><w:del><w:r><w:delText>90</w:delText></w:r></w:del><w:moveFrom><w:r><w:t>within a year </w:t></w:r></w:moveFrom><w:ins><w:r><w:t>30</w:t></w:r></w:ins><w:r><w:t> days.</w:t></w:r></w:p><w:p><w:r><w:t>Second.</w:t></w:r></w:p>"));
        var source = Reading.FromText("c", Docx.Text(file), Loose);
        Assert.Equal(["7.1 The Buyer shall pay 30 days.", "Second."], source.Paragraphs);
    }

    [Fact]
    public void TheFootnotesAndEndnotesOfAWordFileAreReadToo()
    {
        var bytes = new MemoryStream();

        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (part, text) in ((string, string)[])[("word/document.xml", "The price is EUR 500."), ("word/footnotes.xml", "The price is excluding VAT."), ("word/endnotes.xml", "Signed in Leeds.")])
            {
                using var writer = new StreamWriter(zip.CreateEntry(part).Open());
                writer.Write(Word($"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>"));
            }
        }

        var (read, hasNotes) = Docx.Read(bytes.ToArray());
        Assert.True(hasNotes);
        Assert.Equal(["The price is EUR 500.", "The price is excluding VAT.", "Signed in Leeds."], Reading.FromText("c", read, Loose).Paragraphs);
        Assert.False(Docx.Read(Zip("word/document.xml", Word("<w:p><w:r><w:t>No notes.</w:t></w:r></w:p>"))).HasNotes);

        // All parts together count towards the one limit
        Assert.Throws<SourceException>(() => Docx.Read(bytes.ToArray(), largestPart: 400));
    }

    [Fact]
    public void AWordFileNestedDeeperThanAnyRealOneIsRefused()
    {
        var deep = Zip("word/document.xml", Word(string.Concat(Enumerable.Repeat("<w:p>", Docx.DeepestXml + 5)) + "<w:r><w:t>Deep.</w:t></w:r>" + string.Concat(Enumerable.Repeat("</w:p>", Docx.DeepestXml + 5))));
        Assert.Throws<SourceException>(() => Docx.Text(deep));
    }

    [Fact]
    public void AFileThatIsNoWordFileOrUnpacksTooLargeOrBringsItsOwnDefinitionsIsRefused()
    {
        Assert.Throws<SourceException>(() => Docx.Text(Encoding.UTF8.GetBytes("not a zip at all")));
        Assert.Throws<SourceException>(() => Docx.Text(Zip("other.xml", "<a/>")));

        // 4 MB of the same letter is a few kilobytes as a zip
        var bomb = Zip("word/document.xml", Word($"<w:p><w:r><w:t>{new string('a', 4_000_000)}</w:t></w:r></w:p>"));
        Assert.True(bomb.Length < 100_000);
        Assert.Throws<SourceException>(() => Docx.Text(bomb, largestPart: 1_000_000));
        Assert.Contains("aaaa", Docx.Text(bomb, largestPart: 8_000_000), StringComparison.Ordinal);

        // The limit is on the bytes that come out of the zip, whatever they turn out to be: 600,000 letters of two bytes each are over a limit of a million
        Assert.Throws<SourceException>(() => Docx.Text(Zip("word/document.xml", Word($"<w:p><w:r><w:t>{new string('é', 600_000)}</w:t></w:r></w:p>")), largestPart: 1_000_000));

        var entities = Zip("word/document.xml", "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY a \"aaaaaaaaaa\">]><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>&a;</w:t></w:r></w:p></w:body></w:document>");
        Assert.Throws<SourceException>(() => Docx.Text(entities));
    }
}

using System.IO.Compression;

public class DocxTests
{
    private const string Open = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>""";
    private const string Close = "</w:body></w:document>";

    // A limit on characters so high that only the limits on unpacking can refuse a file
    private static readonly DocLimits Roomy = new(Chars: 50_000_000);

    private static byte[] Zip(params (string Name, string Text)[] parts)
    {
        using var memory = new MemoryStream();

        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in parts)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
                writer.Write(text);
            }
        }

        return memory.ToArray();
    }

    private static byte[] Word(string body) => Zip(("[Content_Types].xml", "<Types/>"), ("word/document.xml", Open + body + Close));

    private static string P(string text) => $"<w:p><w:pPr><w:tabs><w:tab w:val=\"left\" w:pos=\"720\"/></w:tabs></w:pPr><w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">{text}</w:t></w:r></w:p>";

    [Fact]
    public void ParagraphsBecomeLinesAndAPageBreakAPage()
    {
        var text = Docx.Text(Word(P("Offer 7741") + P("The warranty is 24 months.") + "<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>" + P("General terms &amp; conditions")), DocLimits.Usual);
        var doc = Layout.FromText("d", "Offer", text, new DocLimits(Least: 1));

        // A tab stop in a paragraph's looks is no tab in its text
        Assert.StartsWith("Offer 7741\n", text, StringComparison.Ordinal);
        Assert.Equal(2, doc.Pages);
        Assert.Equal(["Offer 7741", "The warranty is 24 months.", "General terms & conditions"], doc.Blocks.Select(b => b.Text));
    }

    [Fact]
    public void ARowOfATableKeepsABarBetweenItsCellsSoTwoColumnsNeverReadAsOneNumber()
    {
        static string Cell(string text) => $"<w:tc><w:tcPr><w:tcW w:w=\"2000\"/></w:tcPr><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:tc>";
        var text = Docx.Text(Word($"<w:tbl><w:tblPr/><w:tr>{Cell("Mouse")}{Cell("40")}{Cell("149,00")}</w:tr><w:tr>{Cell("Dock")}{Cell("40")}{Cell("89,00")}</w:tr></w:tbl>"), DocLimits.Usual);
        var doc = Layout.FromText("d", "Offer", text, new DocLimits(Least: 1));
        Assert.Equal(2, doc.Blocks.Count);
        Assert.Equal(149.00m, Numbers.Find(doc.Blocks[0].Text, "149,00")!.Readings[0]);
        Assert.DoesNotContain(Numbers.In(doc.Blocks[0].Text), n => n.Readings[0] > 1000m);
    }

    [Fact]
    public void DeletedTextAndFieldCodesAreNotRead()
    {
        var text = Docx.Text(Word("<w:p><w:r><w:t>Price EUR 100</w:t></w:r><w:del><w:r><w:delText>Price EUR 90</w:delText></w:r></w:del><w:r><w:instrText>PAGE</w:instrText></w:r></w:p>"), DocLimits.Usual);
        Assert.Equal("Price EUR 100", text.Trim());
    }

    [Fact]
    public void AFileWithADtdOrAnEntityOfItsOwnIsRefused()
    {
        const string Bomb = """<?xml version="1.0"?><!DOCTYPE w [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;"><!ENTITY x SYSTEM "file:///etc/passwd">]><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>&b;&x;</w:t></w:r></w:p></w:body></w:document>""";
        Assert.Throws<DocException>(() => Docx.Text(Zip(("word/document.xml", Bomb)), DocLimits.Usual));

        // A DTD alone is enough, also when nothing uses it
        const string Quiet = """<?xml version="1.0"?><!DOCTYPE w [<!ENTITY a "aaaaaaaaaa">]><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>Price EUR 100</w:t></w:r></w:p></w:body></w:document>""";
        Assert.Throws<DocException>(() => Docx.Text(Zip(("word/document.xml", Quiet)), DocLimits.Usual));
    }

    [Fact]
    public void AnArchiveThatStatesASmallerSizeThanItUnpacksToIsRefused()
    {
        // The size that the archive states for the part is changed from three million bytes to a thousand, in both places where a zip keeps it. Whatever the reader makes of that size, the file is refused
        var file = Word($"<w:p><w:r><w:t>{new string('a', 3_000_000)}</w:t></w:r></w:p>");
        var stated = BitConverter.GetBytes((uint)(Open.Length + Close.Length + 3_000_000 + "<w:p><w:r><w:t></w:t></w:r></w:p>".Length));
        var changed = 0;

        for (var i = 0; i + 4 <= file.Length; i++)
        {
            if (file.AsSpan(i, 4).SequenceEqual(stated))
            {
                BitConverter.GetBytes(1000u).CopyTo(file, i);
                changed++;
            }
        }

        Assert.Equal(2, changed);
        Assert.Throws<DocException>(() => Docx.Text(file, Roomy, mostUnpacked: 1_000_000));
    }

    [Fact]
    public void APartThatUnpacksToMoreThanTheLimitIsNotUnpackedToItsEnd()
    {
        // 3 MB of the same letter is a few kilobytes packed
        var file = Word($"<w:p><w:r><w:t>{new string('a', 3_000_000)}</w:t></w:r></w:p>");
        Assert.True(file.Length < 100_000);
        Assert.Throws<DocException>(() => Docx.Text(file, Roomy, mostUnpacked: 1_000_000));
    }

    [Fact]
    public void ATextLongerThanADocumentMayBeIsRefusedWhileItIsRead()
    {
        var file = Word(string.Concat(Enumerable.Range(0, 400).Select(_ => P(new string('b', 1000)))));
        Assert.Throws<DocException>(() => Docx.Text(file, new DocLimits(Chars: 50_000)));
    }

    [Fact]
    public void WhatIsNoWordFileIsRefused()
    {
        Assert.Throws<DocException>(() => Docx.Text([1, 2, 3, 4, 5], DocLimits.Usual));
        Assert.Throws<DocException>(() => Docx.Text(Zip(("readme.txt", "hello")), DocLimits.Usual));
        Assert.Throws<DocException>(() => Docx.Text(Zip(("word/document.xml", "<w:document")), DocLimits.Usual));
        Assert.Throws<DocException>(() => Docx.Text(Zip([("word/document.xml", Open + P("Offer") + Close), .. Enumerable.Range(0, Docx.MostParts).Select(i => ($"p{i}.xml", ""))]), DocLimits.Usual));
    }

    [Fact]
    public void AReadingThatIsToldToStopStops()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var file = Word(string.Concat(Enumerable.Range(0, 3000).Select(i => P($"Line {i}"))));
        Assert.Throws<OperationCanceledException>(() => Docx.Text(file, DocLimits.Usual, stop.Token));
    }

    private const string W = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";

    [Fact]
    public void FootnotesHeadersAndFootersAreReadAfterTheBodyEachOnce()
    {
        var file = Zip(
            ("word/document.xml", Open + P("Laptop EUR 1,089.00 per unit") + Close),
            ("word/footnotes.xml", $"<w:footnotes {W}><w:footnote>{P("A set-up fee of EUR 500.00 is charged once.")}</w:footnote></w:footnotes>"),
            ("word/footer1.xml", $"<w:ftr {W}>{P("All prices exclude VAT")}</w:ftr>"),
            ("word/footer2.xml", $"<w:ftr {W}>{P("All prices exclude VAT")}</w:ftr>"),
            ("word/header1.xml", $"<w:hdr {W}>{P("Kestrel Systems Oy")}</w:hdr>"),
            ("word/media/footer9.xml", $"<w:ftr {W}>{P("Not a part of the text")}</w:ftr>"));
        var doc = Layout.FromText("d", "Offer", Docx.Text(file, DocLimits.Usual), new DocLimits(Least: 1));
        Assert.Equal(["Laptop EUR 1,089.00 per unit", "A set-up fee of EUR 500.00 is charged once.", "All prices exclude VAT", "Kestrel Systems Oy"], doc.Blocks.Select(b => b.Text));
    }

    [Fact]
    public void TheNotesCountTowardsTheSameLimitAsTheBody()
    {
        var big = new string('a', 600_000);
        var file = Zip(("word/document.xml", Open + P(big) + Close), ("word/footnotes.xml", $"<w:footnotes {W}>{P(big)}</w:footnotes>"));
        Assert.Throws<DocException>(() => Docx.Text(file, Roomy, mostUnpacked: 1_000_000));
        Assert.Contains("a", Docx.Text(file, Roomy, mostUnpacked: 2_000_000), StringComparison.Ordinal);
    }

    [Fact]
    public void AHyphenThatDoesNotBreakIsAHyphenAndMovedTextIsReadWhereItWentTo()
    {
        var text = Docx.Text(Word(
            "<w:p><w:r><w:t>Delivery in 10</w:t><w:noBreakHyphen/><w:t>12 days</w:t></w:r></w:p>"
            + "<w:p><w:moveFrom><w:r><w:t>Fee EUR 90</w:t></w:r></w:moveFrom></w:p><w:p><w:moveTo><w:r><w:t>Fee EUR 90</w:t></w:r></w:moveTo></w:p>"
            + "<w:p><mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice><w:r><w:t>In a box</w:t></w:r></mc:Choice><mc:Fallback><w:r><w:t>In a box</w:t></w:r></mc:Fallback></mc:AlternateContent></w:p>"),
            DocLimits.Usual);

        // "1012 days" before, the moved fee twice, and the text box twice
        Assert.Contains("Delivery in 10-12 days", text, StringComparison.Ordinal);
        Assert.Equal(1, Regex.Count(text, "Fee EUR 90"));
        Assert.Equal(1, Regex.Count(text, "In a box"));
    }

    [Fact]
    public void APageBreakSetByHandAndTheOneWordNotesAfterItAreOnePage()
    {
        var text = Docx.Text(Word(P("Page one") + "<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p><w:p><w:r><w:lastRenderedPageBreak/><w:t>Page two</w:t></w:r></w:p>"
                                  + "<w:p><w:r><w:lastRenderedPageBreak/><w:t>Page three</w:t></w:r></w:p>"), DocLimits.Usual);
        Assert.Equal(3, Layout.FromText("d", "Offer", text, new DocLimits(Least: 1)).Pages);
    }

    [Fact]
    public void AFileThatNestsDeeperThanADocumentIsRefused()
    {
        string Nested(int depth) => string.Concat(Enumerable.Repeat("<w:a>", depth)) + "<w:r><w:t>Deep</w:t></w:r>" + string.Concat(Enumerable.Repeat("</w:a>", depth));
        Assert.Throws<DocException>(() => Docx.Text(Word($"<w:p>{Nested(Docx.DeepestElement)}</w:p>"), DocLimits.Usual));
        Assert.Contains("Deep", Docx.Text(Word($"<w:p>{Nested(40)}</w:p>"), DocLimits.Usual), StringComparison.Ordinal);
    }

    [Fact]
    public void ATabOfAWordFileBetweenTwoFiguresBecomesABar()
    {
        var text = Docx.Text(Word("<w:p><w:r><w:t>Mouse</w:t><w:tab/><w:t>40</w:t><w:tab/><w:t>149,00</w:t></w:r></w:p>"), DocLimits.Usual);
        Assert.Equal("Mouse 40 | 149,00", Layout.FromText("d", "Offer", text, new DocLimits(Least: 1)).Blocks[0].Text);
    }
}

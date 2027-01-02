public class LayoutTests
{
    [Fact]
    public void LinesOfAPdfPageBecomeParagraphsAndBrokenWordsAreJoined()
    {
        // As a PDF gives a page: full lines, a word cut at a line's end, a short last line, a heading without an empty line after it
        var page = """
            Terms of delivery
            The Supplier manufactures and delivers corrugated transport pack-
            aging to the Buyer according to the specifications in the annex to this
            agreement.
            The Buyer does not promise to buy a minimum quantity, and the fore-
            cast that it sends is a plan.
            7
            """;

        var blocks = Layout.Blocks(page, 3).ToList();

        Assert.Equal(3, blocks.Count);
        Assert.True(blocks[0].IsHeading);
        Assert.Equal("Terms of delivery", blocks[0].Text);
        Assert.Equal("The Supplier manufactures and delivers corrugated transport packaging to the Buyer according to the specifications in the annex to this agreement.", blocks[1].Text);
        Assert.EndsWith("the forecast that it sends is a plan.", blocks[2].Text, StringComparison.Ordinal);
        Assert.All(blocks, b => Assert.Equal(3, b.Page));
    }

    [Fact]
    public void AShortLineThatGoesOnInSmallLettersIsNoHeading()
    {
        // The narrow cell of a table: its first line is short and has a capital letter, and the sentence goes on below
        var blocks = Layout.Blocks("There is an organization-wide\napproach to managing the risks that the whole company faces every single day of the year.", 1).ToList();

        Assert.False(Assert.Single(blocks).IsHeading);
    }

    [Fact]
    public void AWordWrittenWithHyphensKeepsTheOneItWasBrokenAt()
    {
        var blocks = Layout.Blocks("The framework does not take a one-size-fits-\nall approach, and every organisation uses it in its own way.", 1).ToList();

        Assert.Contains("one-size-fits-all approach", blocks.Single().Text, StringComparison.Ordinal);
    }

    [Fact]
    public void AHyphenBeforeACapitalLetterStays()
    {
        var blocks = Layout.Blocks("The goods are delivered to the plant of Kestrelby-\nHarrow on working days only, as agreed.", 1).ToList();

        Assert.Contains("Kestrelby- Harrow", blocks.Single().Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTitleThatAPdfRepeatsOnEveryPageIsLeftOut()
    {
        string[] topics = ["sales", "staff", "safety", "suppliers", "sites", "plans"];
        var pages = Enumerable.Range(1, 6).Select(n => string.Join("\n",
        [
            "Annual report of the works", "February 26, 2024", $"The part about {topics[n - 1]} begins with a sentence of its own.", "It goes on with a second line of ordinary words,",
            "and with a third line that is like the others,", "and with a fourth line, because a real page is long.", "Annual report of the works is also a phrase inside the page.", "A line follows it here,",
            "and one more line after that,", "and the last line of the text of the page.", $"{n} of 6",
        ])).ToList();

        var doc = Layout.FromPages("d", "Report", pages, new DocLimits(Least: 1));

        Assert.Equal(6, doc.Blocks.Count(b => b.Text.Contains("begins with a sentence of its own", StringComparison.Ordinal)));

        // The running title and date stay on the first page that has them, so what they say is said once, and are left out of the others
        Assert.Equal([1], doc.Blocks.Where(b => b.Text.StartsWith("Annual report of the works", StringComparison.Ordinal) && b.Text.Length < 40).Select(b => b.Page));
        Assert.Equal([1], doc.Blocks.Where(b => b.Text.Contains("February 26", StringComparison.Ordinal)).Select(b => b.Page));

        // The same words in the middle of a page are part of the text
        Assert.Equal(6, doc.Blocks.Count(b => b.Text.Contains("is also a phrase inside the page", StringComparison.Ordinal)));
    }

    [Fact]
    public void RowsOfATableAndHeadingsAtTheTopOfEveryPageArePartOfTheText()
    {
        // Every page begins with a heading of its own and a row of figures, and ends with the report's name and the page's number
        string[] sections = ["Section 4", "Section 9", "Section 2", "Section 7", "Section 5", "Section 8"];
        var pages = Enumerable.Range(1, 6).Select(n => string.Join("\n",
        [
            sections[n - 1], "1,200 3,400 5,600", $"202{n} 1,{n}00 3,{n}00", $"Total 202{n} 1,{n}00 3,{n}00", "The rows above are the prices of the year.", "They are followed by a line of ordinary words,",
            "and by another line of ordinary words,", "and by one more line that is like the others,", "and by the last line of the text of the page.", $"Price list {n + 10}",
        ])).ToList();

        var doc = Layout.FromPages("d", "Prices", pages, new DocLimits(Least: 1));
        var text = string.Join("\n", doc.Blocks.Select(b => b.Text));

        foreach (var n in Enumerable.Range(1, 6))
        {
            Assert.Contains(sections[n - 1], text, StringComparison.Ordinal);
            Assert.Contains($"202{n} 1,{n}00 3,{n}00", text, StringComparison.Ordinal);
            Assert.Contains($"Total 202{n} 1,{n}00 3,{n}00", text, StringComparison.Ordinal);
        }

        // A row of figures is the same on every page, and is still no title
        Assert.Equal(6, Regex.Matches(text, "1,200 3,400 5,600").Count);

        // The line whose one number goes up with the page is a running title
        Assert.DoesNotContain("Price list", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ATextFileIsReadWhateverWayItIsWritten()
    {
        const string words = "Työntekijä saa 25 päivää lomaa – Größe “M”.";

        Assert.Equal(words, Layout.Decode(Encoding.UTF8.GetBytes(words)));
        Assert.Equal(words, Layout.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(words)]));
        Assert.Equal(words, Layout.Decode([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(words)]));
        Assert.Equal(words, Layout.Decode([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(words)]));
        Assert.Equal(words, Layout.Decode(Encoding.Unicode.GetBytes(words)));

        // An older Windows program: one byte for each letter, which is no valid UTF-8
        Assert.Equal("Työntekijä – Größe “M”", Layout.Decode([0x54, 0x79, 0xF6, 0x6E, 0x74, 0x65, 0x6B, 0x69, 0x6A, 0xE4, 0x20, 0x96, 0x20, 0x47, 0x72, 0xF6, 0xDF, 0x65, 0x20, 0x93, 0x4D, 0x94]));
    }

    [Fact]
    public void WhatADatabaseCannotKeepIsTakenOut()
    {
        var doc = Some.Doc("The first\0 rule\u0001is short.\u0007\n\nThe\tsecond rule\u00A0follows it.");

        Assert.Equal(["The first rule is short.", "The second rule follows it."], doc.Blocks.Select(b => b.Text));
    }

    [Fact]
    public void ATextFarOverTheLimitIsRefusedBeforeAnyOfItIsLaidOut()
    {
        var limits = new DocLimits(Chars: 1000, Least: 1);
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();

        // The layout looks at the sign to stop before its first page. A text over the limit never gets that far
        Assert.Throws<DocException>(() => Layout.FromText("d", "n", new string('a', limits.RawChars + 1), limits, stopped.Token));
        Assert.Throws<DocException>(() => Layout.FromPages("d", "n", [new string('a', limits.RawChars), "b"], limits, stopped.Token));
        Assert.Throws<OperationCanceledException>(() => Layout.FromText("d", "n", "A few ordinary words.", limits, stopped.Token));
    }

    [Fact]
    public void TheWorkOnAPageEndsWhenItIsToldToStop()
    {
        using var stop = new CancellationTokenSource();
        var lines = string.Join("\n", Enumerable.Repeat("a-", 2000));
        stop.Cancel();

        Assert.Throws<OperationCanceledException>(() => Layout.Blocks(lines, 1, stop.Token).ToList());
    }

    [Fact]
    public void ManyLinesThatEndInAHyphenBecomeOneWordOnce()
    {
        // Each line joins the word before it. The paragraph is put together without being read again for every line
        var blocks = Layout.Blocks(string.Join("\n", Enumerable.Repeat("ab-", 50)) + "\ncd end.", 1).ToList();

        Assert.Equal(string.Concat(Enumerable.Repeat("ab", 50)) + "cd end.", string.Concat(blocks.Select(b => b.Text)));
    }

    [Fact]
    public void AFormFeedBeginsAPage()
    {
        var doc = Some.Doc("First page says this.\fSecond page says that.\fThird.");

        Assert.Equal(3, doc.Pages);
        Assert.Equal([1, 2, 3], doc.Blocks.Select(b => b.Page));
    }

    [Fact]
    public void ALongParagraphIsCutWhereSentencesEnd()
    {
        var sentence = "The party affected tells the other within five working days of the event. ";
        var doc = Some.Doc(string.Concat(Enumerable.Repeat(sentence, 60)));

        Assert.True(doc.Blocks.Count > 3);
        Assert.All(doc.Blocks, b => Assert.True(b.Text.Length <= Layout.LongestBlock));
        Assert.All(doc.Blocks, b => Assert.EndsWith(".", b.Text, StringComparison.Ordinal));
        Assert.Equal(string.Concat(Enumerable.Repeat(sentence, 60)).Trim(), string.Join(" ", doc.Blocks.Select(b => b.Text)));
    }

    [Fact]
    public void WhatIsOverALimitIsRefused()
    {
        var limits = new DocLimits(Pages: 2, Chars: 100, Least: 20);

        Assert.Throws<DocException>(() => Layout.FromText("d", "n", "one page.\ftwo pages.\fthree pages.", limits));
        Assert.Throws<DocException>(() => Layout.FromText("d", "n", new string('a', 60) + ". " + new string('b', 60) + ".", limits));
        Assert.Throws<DocException>(() => Layout.FromText("d", "n", "Too little.", limits));
        Assert.Equal(1, Layout.FromText("d", "n", "This is just enough text to be kept.", limits).Pages);
    }

    [Fact]
    public void ARowOfAPriceTableIsAParagraphOfItsOwnSoFiguresOfTwoRowsNeverReadAsOne()
    {
        // The text of a PDF has no empty lines between the rows of a table
        var doc = Some.Doc("SFIA rate card for the year\n4 £1,095 £1,034 £985\n5 £1,315 £1,375 £1,210\nLaptop 40 £1,149.00\nMouse 40\n149,00 5 960,00\nAll rates are for one day of work and exclude VAT, which is\nadded at the rate that applies.");
        Assert.Contains(doc.Blocks, b => b.Text == "4 £1,095 £1,034 £985");
        Assert.Contains(doc.Blocks, b => b.Text == "5 £1,315 £1,375 £1,210");
        Assert.DoesNotContain(doc.Blocks, b => b.Text.Contains("40 149,00", StringComparison.Ordinal));
        Assert.DoesNotContain(doc.Blocks, b => b.IsHeading && b.Text.Contains('£'));
        Assert.Contains(doc.Blocks, b => b.Text.EndsWith("added at the rate that applies.", StringComparison.Ordinal) && b.Text.StartsWith("All rates", StringComparison.Ordinal));

        // A numbered heading and a sentence that ends in a year are no rows
        Assert.False(Layout.IsRow("4.2 Delivery"));
        Assert.False(Layout.IsRow("Annex 2"));
        Assert.False(Layout.IsRow("4.2 Annex 2"));
        Assert.True(Layout.IsRow("Laptop | 40 | 1.049,00"));
        Assert.True(Layout.IsRow("We deliver all 40 laptops on 22 February 2027"));
    }

    [Fact]
    public void ATabBetweenTwoFiguresBecomesABarSoAQuantityAndAPriceNeverReadAsOneNumber()
    {
        // Cells pasted from a spreadsheet, or a tabbed line of a Word file
        var doc = Layout.FromText("d", "Offer", "Mouse\t40\t149,00\tEUR\n\nTotal:\t45 960,00 EUR\n\n1.\tScope of the offer", new DocLimits(Least: 1));
        Assert.Equal("Mouse 40 | 149,00 EUR", doc.Blocks[0].Text);
        Assert.Equal([40m, 149.00m], Numbers.In(doc.Blocks[0].Text).Select(n => n.Readings[0]));

        // A tab that divides no two figures is a gap as before
        Assert.Equal("Total: 45 960,00 EUR", doc.Blocks[1].Text);
        Assert.Equal("1. Scope of the offer", doc.Blocks[2].Text);
    }

    [Fact]
    public void AFooterThatSaysHowPricesAreToBeReadIsKeptOnce()
    {
        var pages = Enumerable.Range(1, 4).Select(n => $"Offer for laptops\nRow {n} of the price list costs {n}00,00\nand is delivered in week {n}.\nAll prices in EUR, excl. VAT").ToList();
        var doc = Layout.FromPages("d", "Offer", pages, new DocLimits(Least: 1));

        // Without it the rows have no currency, and nobody knows whether VAT is in them
        Assert.Single(doc.Blocks, b => b.Text.Contains("All prices in EUR, excl. VAT", StringComparison.Ordinal));
        Assert.Single(doc.Blocks, b => b.Text.Contains("Offer for laptops", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLastLineOfPastedTextIsKeptWhenItIsOnlyANumber()
    {
        // "4500" under "Total" is the total. Only a printed page has its number as a line of its own
        var pasted = Layout.FromText("d", "Offer", "Our offer for the laptops is as follows.\n\nTotal\n\n4500", new DocLimits(Least: 1));
        Assert.Equal("4500", pasted.Blocks[^1].Text);

        var printed = Layout.FromPages("d", "Offer", ["Our offer for the laptops is as follows.\n\nTotal\n\n4500"], new DocLimits(Least: 1));
        Assert.DoesNotContain(printed.Blocks, b => b.Text == "4500");
    }

    [Fact]
    public void ALineOfAnyShapeIsLaidOutInTimeThatGrowsWithItsLength()
    {
        // Lines that made a backtracking pattern try again and again: clause numbers without an end, and gaps without a word
        var text = string.Join("\n", string.Concat(Enumerable.Repeat("1.", 60_000)), new string(' ', 100_000) + "x", string.Concat(Enumerable.Repeat("1 ", 60_000)));
        Assert.NotEmpty(Layout.FromText("d", "Offer", text, new DocLimits(Chars: 1_000_000, Least: 1)).Blocks);
    }
}

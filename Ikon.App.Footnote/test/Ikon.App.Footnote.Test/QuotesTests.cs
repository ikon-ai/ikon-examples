public class QuotesTests
{
    [Fact]
    public void AQuoteIsFoundWordForWordAndItsPlaceIsExact()
    {
        var indexed = Some.Indexed(Some.House);

        var found = indexed.Find("pays a penalty of 0.5% of the value of the late goods");

        Assert.NotNull(found);
        var span = Assert.Single(found.Spans);
        Assert.Equal("pays a penalty of 0.5% of the value of the late goods", indexed.Doc.Blocks[span.Block].Text[span.Start..span.End]);
    }

    [Theory]
    [InlineData("pays a penalty of 0.6% of the value of the late goods")]
    [InlineData("pays a penalty of the value of the late goods")]
    [InlineData("Only trained staff may not enter the battery room")]
    [InlineData("staff may enter the battery room at any time")]
    public void AQuoteWithOneWordChangedIsNotFound(string quote)
    {
        Assert.Null(Some.Indexed(Some.House).Find(quote));
    }

    [Fact]
    public void GapsQuoteMarksDashesCapitalsAndLigaturesDoNotMatter()
    {
        var indexed = Some.Indexed("The buyer\u2019s \u201Cofficial\u201D ﬁnal offer \u2013 made in good faith \u2013 stands   for\u00A030 days.");

        var found = indexed.Find("the Buyer's \"official\" final offer - made in good faith - stands for 30 days");

        Assert.NotNull(found);
        Assert.Equal("The buyer\u2019s \u201Cofficial\u201D ﬁnal offer \u2013 made in good faith \u2013 stands for 30 days", Quotes.Text(indexed.Doc, found.Spans));
    }

    [Fact]
    public void AWordThatALineBreakCutIsTheSameWord()
    {
        // The document kept the hyphen of a line break, and the model wrote the word whole. And the other way round
        Assert.NotNull(Some.Indexed("All deliveries are made to the ware- house on working days.").Find("made to the warehouse on working days"));
        Assert.NotNull(Some.Indexed("All deliveries are made to the warehouse on working days.").Find("made to the ware- house on working days"));
    }

    [Fact]
    public void AQuoteBeginsAndEndsOnWholeWords()
    {
        var indexed = Some.Indexed("Nobody may dismay the therapist in any room.");

        Assert.Null(indexed.Find("may the therapist in any"));
        Assert.Null(indexed.Find("he therapist in any room"));
        Assert.Null(indexed.Find("the therapist in any roo"));
        Assert.NotNull(indexed.Find("the therapist in any room"));
    }

    [Theory]
    [InlineData("5% of the value of the late goods")]
    [InlineData("Orders over 10")]
    [InlineData("000 euros need the signature")]
    [InlineData("they must be taken by 31")]
    [InlineData("to a maximum of 10")]
    public void AQuoteBeginsAndEndsOnWholeNumbers(string quote)
    {
        // Each of these is in the house rules letter for letter, and holds half of a number or of a date: "0.5%", "10 000 euros", "31 March", "10%"
        Assert.Null(Some.Indexed(Some.House).Find(quote));
    }

    [Fact]
    public void ANumberInWordsIsNotCutEither()
    {
        var indexed = Some.Indexed("The Buyer pays a fee of two hundred and fifty euros for each late order, and it is kept at -18 degrees.");

        Assert.Null(indexed.Find("pays a fee of two hundred"));
        Assert.Null(indexed.Find("fifty euros for each late order"));
        Assert.Null(indexed.Find("18 degrees"));
        Assert.NotNull(indexed.Find("a fee of two hundred and fifty euros"));
        Assert.NotNull(indexed.Find("it is kept at -18 degrees"));
    }

    [Fact]
    public void AQuoteMayRunFromOneParagraphIntoTheNext()
    {
        var indexed = Some.Indexed("The first rule is short.\n\nThe second rule follows it.");

        var found = indexed.Find("rule is short. The second rule follows");

        Assert.NotNull(found);
        Assert.Equal(2, found.Spans.Count);
        Assert.Equal("rule is short. The second rule follows", Quotes.Text(indexed.Doc, found.Spans));
    }

    [Fact]
    public void WordsThatStandTwiceAreTakenFromThePassageNamed()
    {
        var indexed = Some.Indexed("Notice is given in writing.\n\nSomething else entirely here.\n\nNotice is given in writing.");

        Assert.Equal(0, indexed.Find("Notice is given in writing")!.Spans[0].Block);
        Assert.Equal(2, indexed.Find("Notice is given in writing", (2, 2))!.Spans[0].Block);
    }

    [Fact]
    public void TheMarksAroundAQuoteAreNotPartOfIt()
    {
        Assert.NotNull(Some.Indexed(Some.House).Find("\u201C\u2026Invoices are paid within 45 days.\u201D"));
    }
}

public class ClausesTests
{
    private static IReadOnlyList<Unit> Units(params string[] paragraphs) => Clauses.Of(paragraphs);

    [Theory]
    [InlineData("7. Liability", "7. ")]
    [InlineData("7.2 The Supplier", "7.2 ")]
    [InlineData("7.2. The Supplier", "7.2. ")]
    [InlineData("(a) in any year", "(a) ")]
    [InlineData("(iv) in total", "(iv) ")]
    [InlineData("b) the Buyer", "b) ")]
    [InlineData("Section 12. Notices", "Section 12. ")]
    [InlineData("Article IV - Payment", "Article IV - ")]
    [InlineData("30 days after the delivery the Buyer pays.", "")]
    [InlineData("2025 was the first year of the term.", "")]
    [InlineData("The Buyer pays.", "")]
    [InlineData("7 Liability", "7 ")]
    [InlineData("30 Days", "")]
    [InlineData("24 Months from delivery", "")]
    [InlineData("2.5 million units", "")]
    [InlineData("2.5 % of the price for each week of delay", "")]
    [InlineData("(30) days after the invoice", "")]
    [InlineData("8.5 per cent a year", "")]
    [InlineData("Clause 8 survives termination.", "")]
    [InlineData("Party A shall pay", "")]
    [InlineData("Parts are delivered on pallets.", "")]
    [InlineData("Clause 8 Survival", "Clause 8 ")]
    [InlineData("SCHEDULE 2", "SCHEDULE 2")]
    public void ANumberAtTheBeginningIsFoundAndANumberOfDaysIsNot(string line, string number) => Assert.Equal(number, Clauses.NumberOf(line));

    [Fact]
    public void ABareNumberBeforeASentenceIsNoClauseNumberInTheMiddleOfAPage() => Assert.Equal("", Clauses.NumberOf("7 Liability", strict: true));

    [Fact]
    public void LabelsSayWhereAClauseStands()
    {
        var units = Units("7. Liability", "7.1 The cap is:", "(a) for goods; and", "(b) for services:", "(i) one sum;", "(ii) another.", "A loose paragraph.", "8. Term", "(h) eighth", "(i) ninth, a letter", "Schedule 2", "1. Prices", "1.1 Fixed.");
        Assert.Equal(["7", "7.1", "7.1(a)", "7.1(b)", "7.1(b)(i)", "7.1(b)(ii)", "7.1(b)(ii)", "8", "8(h)", "8(i)", "Schedule 2", "Schedule 2, 1", "Schedule 2, 1.1"], units.Select(u => u.Label));
        Assert.Equal("", units[6].Number);
        Assert.Equal("for goods; and", units[2].Text);
        Assert.Equal("Liability", units[2].Heading);
        Assert.True(units[0].IsHeading);
        Assert.False(units[1].IsHeading);
    }

    [Fact]
    public void APartWithALetterGivesItsClausesTheLetter()
    {
        var units = Units("A. Definitions", "1. The first of part A.", "B. Account Terms", "1. The first of part B.", "(a) and its item.", "A. Smith signed the long agreement on the day before the deadline, as the minutes show.");
        Assert.Equal(["A", "A.1", "B", "B.1", "B.1(a)", "B.1(a)"], units.Select(u => u.Label));
        Assert.True(units[2].IsHeading);
        Assert.Equal("Account Terms", units[3].Heading);
    }

    [Fact]
    public void ANumberOnALineOfItsOwnBelongsToTheNextParagraph()
    {
        var units = Units("7. Liability", "7.1 First.", "7.2", "The cap is EUR 500,000.");
        Assert.Equal(("7.2", "The cap is EUR 500,000."), (units[^1].Number, units[^1].Text));

        // A number that nothing follows is still words of the contract
        Assert.Equal(["Total", "500."], Units("Total", "500.").Select(u => u.Text));
    }

    [Theory]
    [InlineData("Limitation of Liability", true)]
    [InlineData("Definitions.", true)]
    [InlineData("The Buyer pays the price on delivery.", false)]
    [InlineData("in the event of late delivery", false)]
    [InlineData("Notices: how they are sent", false)]
    [InlineData("The Supplier shall deliver all of the Goods to the plant of the Buyer", false)]
    [InlineData("No refunds.", false)]
    [InlineData("Governing Law.", true)]
    [InlineData("Price 100", false)]
    public void AHeadingIsShortAndNoSentence(string text, bool isHeading) => Assert.Equal(isHeading, Clauses.IsHeading(text));

    [Fact]
    public void LayoutIsTakenOutBeforeWordsAreComparedButCapitalsStay()
    {
        Assert.Equal(Plain.Of("the \"Supplier\" - as defined , below"), Plain.Of("the  “Supplier” — as defined, below;"));
        Assert.NotEqual(Plain.Of("the services"), Plain.Of("the Services"));
        Assert.NotEqual(Plain.Of("shall not pay"), Plain.Of("shall pay"));
    }
}

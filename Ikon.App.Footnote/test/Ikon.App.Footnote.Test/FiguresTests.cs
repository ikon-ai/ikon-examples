public class FiguresTests
{
    private const string Question = "What does it say?";

    [Theory]
    [InlineData("The penalty is 0.5% for each working day.", "a penalty of 0.5% of the value for each working day")]
    [InlineData("Orders over 10,000 euros need a signature.", "Orders over 10 000 euros need the signature")]
    [InlineData("Orders over 10 000 euros need a signature.", "Orders over 10,000 euros need the signature")]
    [InlineData("The budget is 1200 euros.", "a training budget of 1,200 euros")]
    [InlineData("The budget is €1,200.", "a training budget of EUR 1,200")]
    [InlineData("Leave is thirty days.", "earn 30 days of leave")]
    [InlineData("Leave is 30 days.", "earn thirty days of leave")]
    [InlineData("It lasts twenty-five days.", "a period of 25 days")]
    [InlineData("The fee is 2.50 euros.", "a fee of 2,5 euros")]
    [InlineData("It costs two hundred euros.", "a price of 200 euros")]
    [InlineData("The fee is 250 euros.", "a fee of two hundred and fifty euros")]
    [InlineData("The fee is two hundred fifty euros.", "a fee of 250 euros")]
    [InlineData("It covers 1,250 units.", "one thousand two hundred and fifty units")]
    [InlineData("It is limited to 5 million euros.", "limited to 5,000,000 euros")]
    [InlineData("It is limited to 5,000,000 euros.", "limited to 5 million euros")]
    [InlineData("It is due on the third working day.", "due on the 3rd working day")]
    [InlineData("It is the twenty-first item.", "listed as item 21")]
    [InlineData("You keep it at -18 degrees.", "is kept at -18 degrees")]
    [InlineData("The cap is 10 per cent.", "up to a maximum of 10%")]
    [InlineData("The cap is 10 percent.", "up to a maximum of 10 %")]
    [InlineData("You get one day off.", "an employee gets a day off")]
    [InlineData("It was signed in 2026.", "signed on 12 January 2026")]
    [InlineData("It is in clause 4.2.7.", "as set out in clause 4.2.7")]
    [InlineData("It opens at 14:00.", "the office opens at 14:00")]
    [InlineData("You pay half.", "half of the cost is repaid")]
    [InlineData("It is paid out when employment ends.", "except when employment ends")]
    public void ANumberThatTheQuoteHasInAnyWritingPasses(string sentence, string quote)
    {
        Assert.Null(Figures.Unproven(sentence, quote, Question, "Rules"));
    }

    [Theory]
    [InlineData("The penalty is 5% for each working day.", "a penalty of 0.5% of the value for each working day")]
    [InlineData("The penalty is 0.5% for each of 20 days.", "a penalty of 0.5% of the value for each working day")]
    [InlineData("The budget is 12,000 euros.", "a training budget of 1,200 euros")]
    [InlineData("Leave is thirty days.", "earn 25 days of leave")]
    [InlineData("You have two weeks.", "within 14 days of the report")]
    [InlineData("The fee is 1.50 euros.", "a fee of 150 euros")]
    [InlineData("It was signed in 2025.", "signed on 12 January 2026")]
    [InlineData("It is paid twice.", "paid once a year")]
    // A number in words is one number, whatever its length
    [InlineData("The fee is 200 euros.", "a fee of two hundred and fifty euros")]
    [InlineData("The fee is fifty euros.", "a fee of two hundred and fifty euros")]
    [InlineData("The fee is 200 euros.", "a fee of two hundred fifty euros")]
    // "5 million" is five million, and not also five
    [InlineData("Liability is limited to 5 euros.", "limited to 5 million euros")]
    // "A" confirms the word "one", not the figure in "1%"
    [InlineData("The penalty is 1%.", "pays a penalty for each working day")]
    [InlineData("Payment is due on the third working day.", "due on the fifth working day")]
    [InlineData("You get a third of the cost back.", "receive a tenth of the cost")]
    [InlineData("Keep it at 18 degrees.", "is kept at -18 degrees")]
    [InlineData("Keep it at -18 degrees.", "is kept at 18 degrees")]
    // The unit, when it is a sign or a word the code knows
    [InlineData("You wait at most 10 days.", "at most 10% of the days")]
    [InlineData("The fee is 10%.", "a fee of 10 euros")]
    [InlineData("It costs 10 dollars.", "a price of 10 euros")]
    // What is no single number is compared as it is written
    [InlineData("See clause 4.9.", "as set out in clause 4.2.7")]
    [InlineData("See clause 4.2.7.", "as set out in clause 4.9")]
    [InlineData("It opens at 15:00.", "the office opens at 14:00")]
    // The day of a date is not a number of days
    [InlineData("They must be taken within 31 days.", "must be taken by 31 March")]
    [InlineData("They lapse after 30 March.", "must be taken by 31 March")]
    [InlineData("It ends on 31 March 2027.", "ends on 31 March 2026")]
    public void ANumberThatTheQuoteDoesNotHaveIsRefused(string sentence, string quote)
    {
        Assert.Equal(Why.Number, Figures.Unproven(sentence, quote, Question, "Rules"));
    }

    [Fact]
    public void ACurrencySignThatADigitFollowsDirectlyBelongsToThatNumber()
    {
        const string Quote = "Laptops, 40 €1,089.00 each";

        Assert.Null(Figures.Unproven("It covers 40 laptops.", Quote, Question, "Rules"));
        Assert.Null(Figures.Unproven("It costs €1,089.", Quote, Question, "Rules"));
        Assert.Equal(Why.Number, Figures.Unproven("It costs 40 euros.", Quote, Question, "Rules"));

        // So a quote that begins at the sign cuts no number
        Assert.False(Figures.Splits(Quote, Quote.IndexOf('€')));

        // A sign after its number is still that number's
        Assert.Null(Figures.Unproven("It costs 40 euros.", "Laptops, 40 € each", Question, "Rules"));
        Assert.Null(Figures.Unproven("The cap is 10%.", "a cap of 10 %5 times a year", Question, "Rules"));
    }

    [Theory]
    [InlineData("It costs 40 euros.", "a fee of €40 each")]
    [InlineData("It costs 40 euros.", "a fee of € 40 each")]
    [InlineData("It costs 40 euros.", "a fee of 40 € each")]
    [InlineData("It costs 40 euros.", "a fee of 40€ each")]
    [InlineData("It costs 40 euros.", "a fee of EUR 40 each")]
    [InlineData("It costs 40 euros.", "a fee of 40 EUR each")]
    [InlineData("It costs 40 dollars.", "a fee of US$40 each")]
    [InlineData("It costs €1,089.", "Laptops €1,089.00 each")]
    [InlineData("It costs €1,089.", "Laptops € 1,089.00 each")]
    [InlineData("It costs €1,089.", "Laptops 1,089.00 € each")]
    [InlineData("It costs €1,089.", "Laptops 1,089.00€ each")]
    public void ACurrencySignBelongsToTheNumberItIsWrittenWith(string sentence, string quote)
    {
        Assert.Null(Figures.Unproven(sentence, quote, Question, "Rules"));
    }

    [Theory]
    [InlineData("Laptops, 40 € 1,089.00 each", "It costs €1,089.", "It costs 40 euros.", "It covers 40 laptops.")]
    [InlineData("Laptops, 40 €1,089.00 each", "It costs €1,089.", "It costs 40 euros.", "It covers 40 laptops.")]
    [InlineData("Laptops, 40 EUR 1,089.00 each", "It costs €1,089.", "It costs 40 euros.", "It covers 40 laptops.")]
    // The other amounts of the text put the sign after the number, so this one stands after its number too
    [InlineData("Mice 12.00 € each, laptops 1,089.00 € 40 in all", "It costs €1,089.", "It costs 40 euros.", "It covers 40 laptops.")]
    [InlineData("Mice 12.00 EUR each, laptops 1,089.00 EUR 40 in all", "It costs €1,089.", "It costs 40 euros.", "It covers 40 laptops.")]
    [InlineData("Mice 12.00 € each, laptops 40 € 1,089.00", "It costs 40 euros.", "It costs €1,089.", "It weighs 1,089 grams.")]
    public void ASignBetweenTwoNumbersBelongsToOneOfThem(string quote, string amount, string wrongAmount, string bare)
    {
        Assert.Null(Figures.Unproven(amount, quote, Question, "Rules"));
        Assert.Equal(Why.Number, Figures.Unproven(wrongAmount, quote, Question, "Rules"));
        Assert.Null(Figures.Unproven(bare, quote, Question, "Rules"));
    }

    [Fact]
    public void ThePassageAroundAQuoteShowsWhereItsDocumentPutsTheSign()
    {
        const string Quote = "laptops 1,089.00 € 40 in all";

        Assert.Null(Figures.Unproven("It costs 40 euros.", Quote, Question, "Rules"));
        Assert.Equal(Why.Number, Figures.Unproven("It costs 40 euros.", Quote, Question, "Rules", around: "Mice 12.00 € each, laptops 1,089.00 € 40 in all"));
        Assert.Null(Figures.Unproven("It costs €1,089.", Quote, Question, "Rules", around: "Mice 12.00 € each, laptops 1,089.00 € 40 in all"));
    }

    [Fact]
    public void AQuoteMayBeginAtASignThatBelongsToTheNumberAfterIt()
    {
        const string Quote = "Laptops, 40 € 1,089.00 each";

        Assert.False(Figures.Splits(Quote, Quote.IndexOf('€')));
        Assert.True(Figures.Splits(Quote, Quote.IndexOf('€') + 1));
        Assert.True(Figures.Splits("Laptops, 1,089.00 € each", "Laptops, 1,089.00 € each".IndexOf('€') - 1));
    }

    [Theory]
    [InlineData("Signed on ２０２６/１１/１４ by both.")]
    [InlineData("Signed on ١٤/١١/٢٠٢٦ by both.")]
    [InlineData("Signed on ١٤.١١.٢٠٢٦ by both.")]
    public void ADateInOtherDigitsIsNoDateAndStopsNothing(string quote)
    {
        Assert.Empty(Figures.Of(quote, isQuote: true).Days);
        Assert.Null(Figures.Unproven("Both signed it.", quote, Question, "Rules"));
    }

    [Theory]
    [InlineData("They lapse after 31 March.", "must be taken by 31 March")]
    [InlineData("They lapse after 31 March.", "must be taken by 31.03.2026")]
    [InlineData("They lapse after the 31st of March.", "must be taken by March 31, 2026")]
    [InlineData("It starts on 1 Feb 2026.", "begins on 1 February 2026")]
    [InlineData("It ends on 31.03.2026.", "the term ends on 31.03.2026")]
    [InlineData("It ends on 31 March 2026.", "the term ends on 31.03.2026")]
    [InlineData("It ends on 2026-03-31.", "the term ends on 31.03.2026")]
    [InlineData("It ends on 31/03/2026.", "the term ends on 31 March 2026")]
    [InlineData("The audit is held in May.", "is held in May of each year")]
    [InlineData("It is tested on Mondays.", "is tested every Monday")]
    [InlineData("The office is closed on Wed.", "is closed every Wednesday")]
    [InlineData("The staff may leave early.", "employees may go home early")]
    public void ADateThatTheQuoteHasPasses(string sentence, string quote)
    {
        Assert.Null(Figures.Unproven(sentence, quote, Question, "Rules"));
    }

    [Theory]
    [InlineData("They lapse after 31 May.", "must be taken by 31 March")]
    [InlineData("They lapse in April.", "must be taken by 31 March")]
    [InlineData("It is tested every Friday.", "is tested every Monday")]
    [InlineData("They lapse in March.", "must be taken within 3 months")]
    // A date in figures is compared as a date: day, month and year
    [InlineData("It ends on 31.05.2027.", "the term ends on 31.03.2026")]
    [InlineData("Prices are fixed until 31.12.2027.", "prices are fixed until 31.03.2026")]
    [InlineData("It ends on 31.05.2026.", "the term ends on 31 March 2026")]
    [InlineData("It ends on 2026-05-31.", "the term ends on 31.03.2026")]
    // "May" and the short weekdays are dates like any other
    [InlineData("The audit is held in May.", "the audit is held in March")]
    [InlineData("The audit is held in May.", "staff may attend the audit in March")]
    [InlineData("The office is closed on Wed.", "is closed on Monday")]
    [InlineData("It is closed on Sat and Sun.", "is closed on Monday")]
    [InlineData("It is closed on Thurs.", "is closed on Tuesday")]
    public void ADateThatTheQuoteDoesNotHaveIsRefused(string sentence, string quote)
    {
        Assert.Equal(Why.Date, Figures.Unproven(sentence, quote, Question, "Rules"));
    }

    [Fact]
    public void ADateInFiguresIsNotReadTheOtherWayRoundWhenBothAreInFigures()
    {
        // "01.03.2026" may be 1 March or 3 January, so it confirms either in words. It does not confirm the same figures in another order
        Assert.Null(Figures.Unproven("It ends on 1 March 2026.", "ends on 01.03.2026", Question, "Rules"));
        Assert.Null(Figures.Unproven("It ends on 3 January 2026.", "ends on 01.03.2026", Question, "Rules"));
        Assert.NotNull(Figures.Unproven("It ends on 03.01.2026.", "ends on 01.03.2026", Question, "Rules"));
    }

    [Fact]
    public void ANameMustComeFromTheQuoteTheQuestionOrTheDocument()
    {
        const string quote = "need the signature of Marta Lindqvist";

        Assert.Null(Figures.Unproven("Large orders are signed by Marta Lindqvist.", quote, Question, "Rules", "Large orders need the signature of Marta Lindqvist."));
        Assert.Equal(Why.Name, Figures.Unproven("The orders are signed by Peter Lindqvist.", quote, Question, "Rules"));
        Assert.Equal(Why.Name, Figures.Unproven("The orders are signed by HR.", quote, Question, "Rules"));
        Assert.Equal(Why.Name, Figures.Unproven("HR signs large orders.", quote, Question, "Rules"));

        Assert.Null(Figures.Unproven("Kestrelby's orders are signed by her.", quote, "Who signs for Kestrelby?", "Rules"));
        Assert.Null(Figures.Unproven("The Handbook names her.", quote, Question, "Employee handbook"));
        Assert.Null(Figures.Unproven("The Suppliers sign too.", "the Supplier signs each order", Question, "Rules"));
    }

    [Theory]
    [InlineData("Peter signs all large orders.")]
    [InlineData("The orders are signed by Mr. Berg.")]
    [InlineData("The rule is plain: Peter signs.")]
    [InlineData("They need a signature. Peter gives it.")]
    [InlineData("They need a signature - Peter gives it.")]
    // Not months or weekdays, although they begin as "March" and "Friday" do
    [InlineData("The orders are signed by Marc.")]
    [InlineData("The orders are signed by Frida.")]
    public void ANameAtTheBeginningOfASentenceIsCheckedLikeAnyOther(string sentence)
    {
        Assert.Equal(Why.Name, Figures.Unproven(sentence, "need the signature of Marta Lindqvist", Question, "Rules", "Mr. Lindqvist signs all orders."));
    }

    [Fact]
    public void AFirstWordIsFineWhenItIsAPlainWordOrStandsInThePassage()
    {
        const string quote = "need the signature of Marta Lindqvist";

        Assert.Null(Figures.Unproven("You need her signature. Only she signs. If she is away, nobody does.", quote, Question, "Rules"));
        Assert.Null(Figures.Unproven("Large orders need her signature.", quote, Question, "Rules", "Every large order is checked."));
        Assert.Null(Figures.Unproven("Marta signs them.", quote, Question, "Rules"));

        // A word that is in none of these places could be a name, and the code can't tell
        Assert.Equal(Why.Name, Figures.Unproven("Large orders need her signature.", quote, Question, "Rules"));
    }

    [Theory]
    [InlineData("1,200", 1200)]
    [InlineData("1.200,50", 1200.50)]
    [InlineData("1,200.50", 1200.50)]
    [InlineData("1'200", 1200)]
    [InlineData("0.5", 0.5)]
    [InlineData("4,5", 4.5)]
    [InlineData("007", 7)]
    [InlineData("10 000", 10000)]
    public void AWrittenNumberHasAValue(string written, double value)
    {
        Assert.Equal((decimal)value, Figures.Readings(written)[0]);
    }

    [Theory]
    [InlineData("a penalty of 0.5% of the value", "a penalty of 0.")]
    [InlineData("orders over 10 000 euros need", "orders over 10")]
    [InlineData("orders over 10 000 euros need", "orders over 10 000")]
    [InlineData("a budget of 1,200 euros", "a budget of 1,")]
    [InlineData("a fee of two hundred and fifty euros", "a fee of two hundred")]
    [InlineData("limited to 5 million euros", "limited to 5")]
    [InlineData("must be taken by 31 March", "must be taken by 31")]
    [InlineData("ends on 31.03.2026 for all", "ends on 31")]
    [InlineData("is kept at -18 degrees", "is kept at -")]
    [InlineData("a cap of 10 % applies", "a cap of 10")]
    public void ANumberOrADateRunsOverThePlaceWhereItWouldBeCut(string text, string cut)
    {
        Assert.True(Figures.Splits(text, cut.Length));
    }

    [Theory]
    [InlineData("a penalty of 0.5% of the value", "a penalty of 0.5%")]
    [InlineData("a penalty of 0.5% of the value", "a penalty of ")]
    [InlineData("must be taken by 31 March 2026", "must be taken by 31 March")]
    [InlineData("between two and five days", "between two")]
    public void BetweenTwoNumbersIsAPlaceToCut(string text, string cut)
    {
        Assert.False(Figures.Splits(text, cut.Length));
    }
}

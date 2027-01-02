public class CheckTests
{
    private static readonly Ground Notice = Some.Ground(
        "Either party may end this Agreement by giving the other at least 90 days' written notice.",
        "Either party may end this Agreement by giving the other at least 30 days' written notice.", "Term 2.2", "Supplier", "Buyer", "Agreement");

    private static readonly Ground Cap = Some.Ground(
        "The Supplier's total liability in any calendar year is limited to EUR 2,000,000.",
        "The Supplier's total liability in any calendar year is limited to EUR 500,000.", "Liability", "Supplier", "Buyer");

    private static readonly Ground Not = Some.Ground(
        "The Supplier shall not be entitled to suspend deliveries while an invoice is disputed.",
        "The Supplier shall be entitled to suspend deliveries while an invoice is disputed.", "", "Supplier", "Buyer");

    private static readonly Ground Added = Some.Ground("", "The Supplier may terminate this Agreement for any reason on 60 days' written notice.", "", "Supplier", "Buyer", "Agreement");

    [Theory]
    [InlineData("The notice period drops from 90 days to 30 days.")]
    [InlineData("Either party now needs to give only 30 days of notice, where it was 90 days.")]
    [InlineData("Notice to end the Agreement is shorter than before.")]
    public void ASentenceThatTheTwoVersionsBearOutIsShown(string sentence) => Assert.Null(Check.Sentence(sentence, Notice));

    [Theory]
    [InlineData("The notice period drops from 90 days to 45 days.")]
    [InlineData("The notice period drops from 90 to 45.")]
    [InlineData("The notice period is 60 days shorter.")]
    [InlineData("The notice period drops from 90 months to 30 months.")]
    [InlineData("The notice now costs EUR 30.")]
    public void ANumberOrAmountOrLengthOfTimeThatIsInNeitherVersionIsRefused(string sentence) => Assert.Equal(Why.Number, Check.Sentence(sentence, Notice));

    [Fact]
    public void ANumberWrittenAnotherWayIsTheSameNumber()
    {
        Assert.Null(Check.Sentence("The cap falls from EUR 2,000,000 to EUR 500,000.", Cap));
        Assert.Null(Check.Sentence("The cap falls from 2 million euros to 500 000 euros.", Cap));
        Assert.Equal(Why.Number, Check.Sentence("The cap falls from $2,000,000 to $500,000.", Cap));
    }

    [Fact]
    public void ACurrencySignThatADigitFollowsDirectlyBelongsToThatNumber()
    {
        const string Clause = "The Supplier delivers 40 €1,089.00 laptops.";

        Assert.Equal(Why.Number, Figures.Unproven("It costs €40.", Clause));
        Assert.Null(Figures.Unproven("It costs €1,089.", Clause));
        Assert.Null(Figures.Unproven("It covers 40 laptops.", Clause));

        // A sign after its number is still that number's
        Assert.Null(Figures.Unproven("It costs €40.", "The Supplier is paid 40 € each."));
        Assert.Null(Figures.Unproven("The cap is 10%.", "a cap of 10 %5 times a year"));
    }

    [Theory]
    [InlineData("It costs €40.", "The Supplier is paid €40 each.")]
    [InlineData("It costs €40.", "The Supplier is paid € 40 each.")]
    [InlineData("It costs €40.", "The Supplier is paid 40 € each.")]
    [InlineData("It costs €40.", "The Supplier is paid 40€ each.")]
    [InlineData("It costs €40.", "The Supplier is paid EUR 40 each.")]
    [InlineData("It costs €40.", "The Supplier is paid 40 EUR each.")]
    [InlineData("It costs $40.", "The Supplier is paid US$40 each.")]
    [InlineData("It costs €1,089.", "The Supplier is paid €1,089.00 each.")]
    [InlineData("It costs €1,089.", "The Supplier is paid € 1,089.00 each.")]
    [InlineData("It costs €1,089.", "The Supplier is paid 1,089.00 € each.")]
    [InlineData("It costs €1,089.", "The Supplier is paid 1,089.00€ each.")]
    public void ACurrencySignBelongsToTheNumberItIsWrittenWith(string sentence, string clause)
    {
        Assert.Null(Figures.Unproven(sentence, clause));
    }

    [Theory]
    [InlineData("The Supplier delivers 40 € 1,089.00 laptops.", "It costs €1,089.", "It costs €40.")]
    [InlineData("The Supplier delivers 40 €1,089.00 laptops.", "It costs €1,089.", "It costs €40.")]
    [InlineData("The Supplier delivers 40 EUR 1,089.00 laptops.", "It costs €1,089.", "It costs €40.")]
    // The other amounts of the clause put the sign after the number, so this one stands after its number too
    [InlineData("A mouse costs 12.00 € and the laptops 1,089.00 € 40 in all.", "It costs €1,089.", "It costs €40.")]
    [InlineData("A mouse costs 12.00 EUR and the laptops 1,089.00 EUR 40 in all.", "It costs €1,089.", "It costs €40.")]
    [InlineData("A mouse costs 12.00 € and the laptops 40 € 1,089.00.", "It costs €40.", "It costs €1,089.")]
    public void ASignBetweenTwoNumbersBelongsToOneOfThem(string clause, string amount, string wrongAmount)
    {
        Assert.Null(Figures.Unproven(amount, clause));
        Assert.Equal(Why.Number, Figures.Unproven(wrongAmount, clause));

        // A bare number needs only its value, whichever number the sign belongs to
        Assert.Null(Figures.Unproven("It names 40.", clause));
    }

    [Theory]
    [InlineData("Signed on ２０２６/１１/１４ by both.")]
    [InlineData("Signed on ١٤/١١/٢٠٢٦ by both.")]
    [InlineData("Signed on ١٤.١١.٢٠٢٦ by both.")]
    public void ADateInOtherDigitsIsNoDateAndStopsNothing(string clause)
    {
        Assert.Empty(Figures.Of(clause, isClause: true).Days);
        Assert.Null(Figures.Unproven("Both signed it.", clause));
    }

    [Theory]
    [InlineData("The notice period rises from 30 days to 90 days.")]
    [InlineData("The notice period goes from 30 days to 90 days.")]
    [InlineData("The notice period rises from 90 days to 30 days.")]
    [InlineData("The notice period is extended to 30 days.")]
    [InlineData("The notice period drops to 90 days.")]
    public void ASentenceThatPutsTheChangeTheWrongWayRoundIsRefused(string sentence) => Assert.Equal(Why.Direction, Check.Sentence(sentence, Notice));

    // The ways an explanation says which way a number went, each with the two numbers the wrong way round
    [Theory]
    [InlineData("Either party now has to give 90 days of notice instead of 30 days.")]
    [InlineData("Notice is now 90 days, up from 30 days.")]
    [InlineData("Either party needs to give 90 days of notice, where it was 30 days.")]
    [InlineData("Notice is 30 days, up from 90 days.")]
    [InlineData("The notice period is now longer.")]
    [InlineData("The notice period used to be 30 days.")]
    [InlineData("The notice period is now 90 days.")]
    [InlineData("Notice is 30 days rather than 45 days.")]
    public void TheOrdinaryWaysOfSayingWhichWayAChangeWentAreChecked(string sentence) => Assert.NotNull(Check.Sentence(sentence, Notice));

    [Theory]
    [InlineData("Either party now has to give 30 days of notice instead of 90 days.")]
    [InlineData("Notice is now 30 days, down from 90 days.")]
    [InlineData("Either party needs to give 30 days of notice, where it was 90 days.")]
    [InlineData("The notice period is now shorter.")]
    [InlineData("The notice period used to be 90 days.")]
    public void AndTheSameWaysWithTheNumbersTheRightWayRoundAreShown(string sentence) => Assert.Null(Check.Sentence(sentence, Notice));

    [Fact]
    public void TwoNumbersThatChangedPlacesCannotBeToldApartSoTheSentenceIsRefused()
    {
        var swapped = Some.Ground("The Buyer shall pay within 30 days and cure a breach within 60 days.", "The Buyer shall pay within 60 days and cure a breach within 30 days.", "", "Buyer");
        Assert.Equal(Why.Direction, Check.Sentence("The time to pay goes from 60 days to 30 days.", swapped));
        Assert.Equal(Why.Direction, Check.Sentence("The time to pay goes from 30 days to 60 days.", swapped));
        Assert.Null(Check.Sentence("The times to pay and to cure a breach have changed places.", swapped));
    }

    [Fact]
    public void NoLongerIsTrueOfANotThatCameAndOfWordsThatWent()
    {
        var forbidden = Some.Ground("The Supplier may suspend deliveries while an invoice is unpaid.", "The Supplier may not suspend deliveries while an invoice is unpaid.", "", "Supplier");
        Assert.Null(Check.Sentence("The Supplier can no longer suspend deliveries.", forbidden));
        Assert.Null(Check.Sentence("The Buyer can no longer cancel an Order.", Some.Ground("", "The Buyer may not cancel an Order.", "", "Buyer")));
        Assert.Null(Check.Sentence("This adds a right for the Supplier to suspend deliveries.", Not));
        Assert.Equal(Why.Direction, Check.Sentence("The Supplier can no longer rely on the old notice period.", Added));
    }

    [Fact]
    public void ASentenceMayNotSayTheOppositeOfWhatCodeSawInTheWords()
    {
        var duty = Some.Ground("The Supplier shall repair the Goods.", "The Supplier may repair or credit the Goods.", "", "Supplier") with { Signals = [new Signal("duty", "shall", "may")] };
        Assert.Equal(Why.Direction, Check.Sentence("The Supplier must now repair or credit the Goods.", duty));
        Assert.Null(Check.Sentence("The Supplier no longer has to repair the Goods and may credit them.", duty));
        Assert.Equal(Why.Direction, Check.Sentence("The Supplier still may not suspend deliveries.", Not with { Signals = [new Signal("notOut", "not", "")] }));
    }

    [Theory]
    [InlineData("The term ends on 31.03.2026.", "The term ends on 30.06.2026.", "The term now ends on 31.12.2027.")]
    [InlineData("The term ends on 31 March 2026.", "The term ends on 30 June 2026.", "The term now ends in May.")]
    [InlineData("The term ends on 31 March 2026.", "The term ends on 30 June 2026.", "The term now ends on 30 July 2026.")]
    [InlineData("Payment is due on the fifth working day.", "Payment is due on the sixth working day.", "Payment is now due on the third working day.")]
    [InlineData("Orders close on Fri each week.", "Orders close on Thurs each week.", "Orders now close on Wed.")]
    [InlineData("The fee is two hundred and fifty euros.", "The fee is three hundred and fifty euros.", "The fee was 200 euros.")]
    [InlineData("The cap is EUR 500,000 and payment is due in 30 days.", "The cap is EUR 500,000 and payment is due in 45 days.", "Each late day now costs EUR 30.")]
    [InlineData("Payment is due in 30 days.", "Payment is due in 45 days.", "The price now rises by 30%.")]
    [InlineData("Payment is due in 10 days.", "Payment is due in 20 days.", "The fee is 10% of the price.")]
    public void ADateOrAnAmountThatTheClauseDoesNotHaveIsRefused(string before, string after, string sentence) =>
        Assert.Contains(Check.Sentence(sentence, Some.Ground(before, after)), (Why?[])[Why.Number, Why.Date]);

    [Theory]
    [InlineData("The fee is two hundred and fifty euros.", "The fee is three hundred and fifty euros.", "The fee rises from 250 euros to 350 euros.")]
    [InlineData("The term is twenty-four months.", "The term is twelve months.", "The term is now 12 months, down from 24 months.")]
    [InlineData("The notice is thirty (30) days.", "The notice is sixty (60) days.", "Notice is now 60 days, up from 30 days.")]
    [InlineData("The term ends on 31.03.2026.", "The term ends on 30.06.2026.", "The term now ends on 30.06.2026.")]
    [InlineData("Payment is due within ten business days.", "Payment is due within five business days.", "Payment is now due within 5 days.")]
    public void ANumberWrittenInWordsIsReadWhole(string before, string after, string sentence) => Assert.Null(Check.Sentence(sentence, Some.Ground(before, after)));

    [Fact]
    public void APartyIsCheckedInSmallLettersAndAtTheBeginningToo()
    {
        var buyerOnly = Some.Ground("The Buyer may end this Agreement on 90 days' notice.", "The Buyer may end this Agreement on 30 days' notice.", "", "Supplier", "Buyer");
        Assert.Equal(Why.Name, Check.Sentence("The supplier may now end it sooner.", buyerOnly));
        Assert.Equal(Why.Name, Check.Sentence("Supplier may now end it sooner.", buyerOnly));
        Assert.Equal(Why.Name, Check.Sentence("Microsoft gets more time than before.", buyerOnly));
        Assert.Null(Check.Sentence("The buyer may now end it sooner.", buyerOnly));
    }

    [Fact]
    public void AQuotedWordHasToStandInTheClauseAsAWholeWord()
    {
        var shall = Some.Ground("The Supplier shall give notice.", "The Supplier shall give written notice.", "", "Supplier");
        Assert.Equal(Why.Quote, Check.Sentence("The word “all” was taken out.", shall));
        Assert.Equal(Why.Quote, Check.Sentence("The word “not” was taken out.", shall));
        Assert.Null(Check.Sentence("The word “written” was put in.", shall));
    }

    [Fact]
    public void TheNumberOfTheClauseBearsOutNoFigure()
    {
        var seven = Some.Ground("The cap is the yearly price.", "The cap is twice the yearly price.", "Liability 7");
        Assert.Equal(Why.Number, Check.Sentence("The cap is now 7 times the yearly price.", seven));
        Assert.Null(Check.Sentence("The cap in clause 7 is now twice the yearly price.", seven));
        Assert.Equal(Why.Number, Check.Sentence("The cap in clause 8 is now twice the yearly price.", seven));
    }

    [Fact]
    public void WordsThatWentCannotBeSaidToHaveCome()
    {
        var duty = Some.Ground("The Supplier shall repair the Goods.", "The Supplier may repair the Goods.", "", "Supplier");
        Assert.Null(Check.Sentence("The duty to repair changes from shall to may.", duty));
        Assert.Equal(Why.Direction, Check.Sentence("The duty to repair changes from may to shall.", duty));
        Assert.Null(Check.Sentence("The Supplier may now suspend deliveries while an invoice is disputed.", Not));
        Assert.Equal(Why.Direction, Check.Sentence("The right of the Supplier to terminate is removed.", Added));
        Assert.Null(Check.Sentence("The Supplier gets a new right to terminate on 60 days' notice.", Added));
    }

    [Theory]
    [InlineData("The notice that Tamsin has to give is shorter.")]
    [InlineData("Seller and the other party give less notice.")]
    [InlineData("The Licensee gives shorter notice.")]
    public void ANameThatTheClauseDoesNotHaveIsRefused(string sentence) =>
        Assert.Equal(Why.Name, Check.Sentence(sentence, Notice with { Names = new HashSet<string> { "seller", "supplier", "buyer" } }));

    [Fact]
    public void AWordThatBeginsASentenceIsANameOnlyWhenTheContractUsesItAsOne()
    {
        Assert.Equal(Why.Name, Check.Sentence("Buyer has to give shorter notice than before.", Notice));
        Assert.Null(Check.Sentence("Notice is shorter than before.", Notice));
        Assert.Null(Check.Sentence("Supplier may now suspend deliveries.", Not));
    }

    [Fact]
    public void AWordIsANameOfTheContractOnlyWhenItNeverStandsWithoutItsCapital()
    {
        var names = Ground.NamesOf(["Under This Agreement the Supplier sells and the Buyer buys.", "The parties sign this agreement, and the Supplier keeps a copy."]);
        Assert.Equal(["buyer", "supplier"], names.Order(StringComparer.Ordinal));
        var ground = Notice with { Names = names };
        Assert.Null(Check.Sentence("This clause now asks for shorter notice than before.", ground));
        Assert.Equal(Why.Name, Check.Sentence("Supplier now has to give shorter notice than before.", ground));

        // "your" names the party that terms of service call "You"
        var terms = Some.Ground("We may read your private repositories for support.", "We may read your private repositories for support and security.", "", "You", "We");
        Assert.Null(Check.Sentence("The clause lets us read more of what You keep private.", terms));
    }

    [Fact]
    public void WordsInQuoteMarksHaveToStandInTheClause()
    {
        Assert.Null(Check.Sentence("The words “written notice” stay, only the number of days changes.", Notice));
        Assert.Equal(Why.Quote, Check.Sentence("The clause now says “without any notice”.", Notice));
    }

    [Fact]
    public void AMonthThatIsInNeitherVersionIsRefused()
    {
        var term = Some.Ground("The term ends on 31 March 2026.", "The term ends on 30 June 2026.", "");
        Assert.Null(Check.Sentence("The term now ends on 30 June 2026 and not on 31 March 2026.", term));
        Assert.Equal(Why.Date, Check.Sentence("The term now ends in July.", term));
    }

    [Theory]
    [InlineData("You should not sign this before the notice period is restored.")]
    [InlineData("The notice is shorter, so consult a lawyer.")]
    [InlineData("The Buyer should ask for 90 days again.")]
    [InlineData("Ask the Supplier to restore the old notice period.")]
    [InlineData("It would be wise to negotiate this.")]
    public void AdviceIsRefused(string sentence) => Assert.Equal(Why.Advice, Check.Sentence(sentence, Notice));

    [Fact]
    public void SayingWhatAClauseDemandsIsNoAdvice() => Assert.Null(Check.Sentence("Under the new words you must give notice in writing.", Notice));

    [Theory]
    [InlineData("Shorter.")]
    [InlineData("The notice is shorter. It was longer. Now it is not.")]
    [InlineData("See https://example.com for the notice period.")]
    [InlineData("**The notice period** is shorter.")]
    public void WhatIsNotOneOrTwoPlainSentencesIsRefused(string sentence) => Assert.Equal(Why.Shape, Check.Sentence(sentence, Notice));

    [Fact]
    public void ASentenceIsAtMostTwoSentencesOfALengthThatFitsACard()
    {
        Assert.Null(Check.Sentence("The notice is shorter. It was longer.", Notice));
        var longest = "The notice is shorter " + new string('x', Check.Longest - 23) + ".";
        Assert.Equal((Check.Longest, null), (longest.Length, Check.Sentence(longest, Notice)));
        Assert.Equal(Why.Shape, Check.Sentence(longest.Replace("xx.", "xxx.", StringComparison.Ordinal), Notice));
    }

    [Fact]
    public void EveryReadyExplanationOfTheSamplePassesTheCheck()
    {
        var changes = Sheet.Changes(Some.Sample);
        var explainer = new Explainer(changes, Parties.Of(Some.Sample.New));
        var claims = Draft.Read(Some.SampleText("supply-notes.txt"), isEnded: true);
        Assert.Equal(changes.Select(c => c.Id), claims.Select(c => c.Id));
        Assert.All(claims, claim => Assert.Null(explainer.Take(claim)!.Refused));
        Assert.All(explainer.Result(true).All, e => Assert.True(e.Text.Length > 0 && e.Weight.Length > 0));
    }
}

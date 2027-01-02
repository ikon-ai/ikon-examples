public class ProverTests
{
    private static readonly Terms Laptops = new(Quantity: 40, Months: 36, Currency: "EUR");

    private const string Kestrel = """
        All prices are in euros and exclude VAT.

        Kestrel K14 laptop: EUR 1,089.00 per unit. Each has 16 GB of memory.

        The portal licence is EUR 38.00 per device and is charged each year.

        We deliver all 40 laptops on 22 February 2027, or at the latest on 01.03.2027.

        The warranty is 36 months from delivery. On-site repair on the next business day is included. We do not offer weekend repair.

        A penalty of 0.5% applies. Invoices are due 30 days after delivery. A bulk order of 1.200 units ships in 10 working days.
        """;

    private static Cell Prove(Requirement requirement, string text, params Claim[] claims) => Prove(requirement, Laptops, text, claims);

    private static Cell Prove(Requirement requirement, Terms terms, string text, params Claim[] claims)
    {
        var offer = Some.Offer(text);
        return Prover.Prove(requirement, terms, claims, offer.Indexed, offer.Writing);
    }

    private static Cell Prove(Requirement requirement, params Claim[] claims) => Prove(requirement, Kestrel, claims);

    private static readonly Requirement Cost = Some.Req("Total cost", Kind.Price, 5);
    private static readonly Requirement Warranty = Some.Req("Warranty", Kind.Higher, 2, unit: "months");
    private static readonly Requirement Days = Some.Req("Payment term", Kind.Higher, 1, unit: "days");
    private static readonly Requirement OnSite = Some.Req("On-site repair", Kind.YesNo, 3);
    private static readonly Requirement Delivery = Some.Req("Delivery date", Kind.Date, 3);

    private static Claim Price(string value, string quote, string basis = "", string period = "", string vat = "", string beside = "All prices are in euros and exclude VAT") =>
        new(1, "value", value, quote, beside, basis, period, vat);

    [Fact]
    public void NothingLookedForIsPendingAndNothingFoundIsNotStated()
    {
        Assert.Equal(State.Pending, Prove(Warranty).State);
        Assert.Equal(State.NotStated, Prove(Warranty, new Claim(1, "none")).State);
        Assert.Null(Prove(Warranty, new Claim(1, "none")).Value);
    }

    [Fact]
    public void ANumberIsReadFromTheOffersOwnWords()
    {
        var cell = Prove(Warranty, new Claim(1, "value", "36", "The warranty is 36 months from delivery"));
        Assert.Equal((State.Stated, 36m), (cell.State, cell.Value));
        Assert.Equal("The warranty is 36 months from delivery", cell.Evidence[0].Quote);
        Assert.NotEmpty(cell.Evidence[0].Spans);
    }

    [Fact]
    public void ANumberThatTheModelWorkedOutIsNotProvenAndNoOtherNumberIsPutInItsPlace()
    {
        // The model turned 3 years into 36 months, and 1,152.00 a laptop into a total. Neither number is in the offer, so neither cell is proven: the code does not take the number that happens to stand there
        const string Bramhall = "Our prices are in pounds sterling and include VAT at 20%.\n\nItem 1. Pike Pro 14 laptop, 32 GB memory, 1 TB drive. £1,152.00 each.\n\nEach laptop has a warranty of 3 years.";
        var warranty = Prove(Warranty, Bramhall, new Claim(1, "value", "36", "Each laptop has a warranty of 3 years"));
        Assert.Equal((State.NotProven, null), (warranty.State, warranty.Value));
        Assert.Equal((State.Stated, 36m), (Prove(Warranty, Bramhall, new Claim(1, "value", "3", "Each laptop has a warranty of 3 years")) is var own ? (own.State, own.Value) : default));

        var price = Prove(Cost, Bramhall, new Claim(1, "value", "46,080.00", "Pike Pro 14 laptop, 32 GB memory, 1 TB drive. £1,152.00 each", "Our prices are in pounds sterling and include VAT at 20%", "unit", "once", "incl"));
        Assert.Equal((State.NotProven, null), (price.State, price.Value));

        // The review's case: the model says "two", which stands there, and the only number with a fitting unit beside it is another
        const string Battery = "The warranty is two years, 12 months for batteries.";
        Assert.Equal(24m, Prove(Warranty, Battery, new Claim(1, "value", "two", "The warranty is two years, 12 months for batteries")).Value);
        Assert.Equal(12m, Prove(Warranty, Battery, new Claim(1, "value", "12", "The warranty is two years, 12 months for batteries")).Value);
        Assert.Equal(State.NotProven, Prove(Warranty, Battery, new Claim(1, "value", "36", "The warranty is two years, 12 months for batteries")).State);
    }

    [Fact]
    public void ANumberIsFoundByItsValueWhenTheModelWritesItAnotherWayThanTheOffer()
    {
        // "1049.00" for "1.049,00": the same amount. The row adds up (40 × 1.049,00 = 41.960,00), so the code knows that it is the price for one and that the row is for 40
        const string Row = "All prices in EUR, excluding VAT.\n\nLaptop | 40 | 1.049,00 | 41.960,00";
        var cell = Prove(Cost, Row, new Claim(1, "value", "1049.00", "Laptop | 40 | 1.049,00 | 41.960,00", "All prices in EUR, excluding VAT", "unit", "once", "excl"));
        Assert.Equal((State.Stated, 41_960.00m, ""), (cell.State, cell.Value, cell.Caution));

        // The model picks the total and calls it a price for one unit: refused, where it was 1,678,400.00 before
        Assert.Equal(State.NotProven, Prove(Cost, Row, new Claim(1, "value", "41.960,00", "Laptop | 40 | 1.049,00 | 41.960,00", "All prices in EUR, excluding VAT", "unit", "once", "excl")).State);
        Assert.Equal(41_960.00m, Prove(Cost, Row, new Claim(1, "value", "41.960,00", "Laptop | 40 | 1.049,00 | 41.960,00", "All prices in EUR, excluding VAT", "total", "once", "excl")).Value);
    }

    [Theory]
    [InlineData("36", "The warranty is 48 months from delivery")]
    [InlineData("36", "warranty 36")]
    [InlineData("36", "months")]
    [InlineData("36", "We deliver all 40 laptops on 22 February 2027")]
    [InlineData("36", "")]
    public void AClaimWhoseQuoteOrNumberIsNotInTheOfferIsNotProvenAndHasNoValue(string value, string quote)
    {
        var cell = Prove(Warranty, new Claim(1, "value", value, quote));
        Assert.Equal(State.NotProven, cell.State);
        Assert.Null(cell.Value);
        Assert.NotEqual("", cell.Why);
        Assert.NotEqual("", cell.Claim);
    }

    [Fact]
    public void AQuoteMayNotBeginOrEndInsideANumber()
    {
        // "5%" is not in "0.5%", so a penalty of 5 is never proven by it
        Assert.Equal(State.NotProven, Prove(Some.Req("Penalty", Kind.Lower, 1, unit: "%"), new Claim(1, "value", "5", "penalty of 5% applies")).State);
        Assert.Equal(State.Stated, Prove(Some.Req("Penalty", Kind.Lower, 1, unit: "%"), new Claim(1, "value", "0.5", "A penalty of 0.5% applies")).State);
    }

    [Fact]
    public void TheUnitMustStandBesideTheNumberOrConvertToIt()
    {
        Assert.Equal(State.NotProven, Prove(Days, new Claim(1, "value", "16", "Each has 16 GB of memory")).State);
        Assert.Equal(State.NotProven, Prove(Some.Req("Memory", Kind.Higher, 1, unit: "GB"), new Claim(1, "value", "30", "Invoices are due 30 days after delivery")).State);
        Assert.Equal("0.99 months", Prove(Some.Req("Payment term", Kind.Higher, 1, unit: "months"), new Claim(1, "value", "30", "Invoices are due 30 days after delivery")).Shown);
        Assert.Equal(16m, Prove(Some.Req("Memory", Kind.Higher, 1, unit: "GB"), new Claim(1, "value", "16", "Each has 16 GB of memory")).Value);

        var converted = Prove(Some.Req("Bulk delivery", Kind.Lower, 1, unit: "days"), new Claim(1, "value", "10", "ships in 10 working days"));
        Assert.Equal(14m, converted.Value);
        Assert.NotEqual("", converted.Evidence[0].Sum);
    }

    [Fact]
    public void ANumberWithTwoReadingsIsNotGuessedAndCountsOnlyOnceTheBuyerHasChosen()
    {
        // The offer writes "1,089.00" and "38.00", so its decimals are points and "1.200" is one and a fifth. An offer that shows no decimals leaves both readings open
        var settled = Prove(Some.Req("Bulk order", Kind.Higher, 1, unit: "units"), new Claim(1, "value", "1.200", "A bulk order of 1.200 units ships"));
        Assert.Equal((State.Stated, 1.2m), (settled.State, settled.Value));

        const string Bare = "A bulk order of 1.200 units ships in ten days.";
        var requirement = Some.Req("Bulk order", Kind.Higher, 1, unit: "units");
        var open = Prove(requirement, Bare, new Claim(1, "value", "1.200", "A bulk order of 1.200 units ships"));
        Assert.Equal(State.TwoReadings, open.State);
        Assert.Null(open.Value);
        Assert.Equal(2, open.Readings.Count);

        var picks = new Dictionary<string, int> { [Prover.PickKey(requirement.Id, Prover.LineOfTwoReadings(open))] = 1 };
        var chosen = Prover.Prove(requirement, Laptops, [new Claim(1, "value", "1.200", "A bulk order of 1.200 units ships")], Some.Indexed(Bare), Marks.Unknown, picks);
        Assert.Equal((State.Stated, 1.2m), (chosen.State, chosen.Value));
        Assert.NotEmpty(chosen.Notes);
    }

    [Fact]
    public void ARowWithSeveralFiguresIsProvenAndPointedOutBecauseTheCodeCannotTellTheColumn()
    {
        const string Card = "Level Strategy Change Development\n\n7 £2,158 £2,102 £1,926\n\nLaptop EUR 900.00 each, dock EUR 100.00 each.";
        var rate = Prove(Some.Req("Day rate, level 7, strategy", Kind.Lower), Card, new Claim(1, "value", "1,926", "7 £2,158 £2,102 £1,926"));

        // A number with a currency beside it is an amount, and is compared in the buyer's currency
        Assert.Equal((State.Stated, Rates.Convert(1926m, "GBP", "EUR"), Prover.Money), (rate.State, rate.Value, rate.Unit));
        Assert.NotEqual("", rate.Caution);

        var price = Prove(Cost, Card, new Claim(1, "value", "900.00", "Laptop EUR 900.00 each, dock EUR 100.00 each", "", "unit", "once", "none"));
        Assert.Equal(State.Stated, price.State);
        Assert.NotEqual("", price.Caution);

        // One number that fits: nothing to point out
        Assert.Equal("", Prove(Warranty, new Claim(1, "value", "36", "The warranty is 36 months from delivery")).Caution);
    }

    [Fact]
    public void YesAndNoAreProvenByTheirQuoteAndADenialUnderAYesIsPointedOut()
    {
        var yes = Prove(OnSite, new Claim(1, "yes", "", "On-site repair on the next business day is included"));
        Assert.Equal((State.Stated, 1m, ""), (yes.State, yes.Value, yes.Caution));

        var no = Prove(OnSite, new Claim(1, "no", "", "We do not offer weekend repair"));
        Assert.Equal((State.Stated, 0m, ""), (no.State, no.Value, no.Caution));

        Assert.NotEqual("", Prove(OnSite, new Claim(1, "yes", "", "We do not offer weekend repair")).Caution);
        Assert.NotEqual("", Prove(OnSite, new Claim(1, "no", "", "On-site repair on the next business day is included")).Caution);
        Assert.Equal(State.NotProven, Prove(OnSite, new Claim(1, "yes", "", "On-site repair within four hours is included")).State);
        Assert.Equal(State.NotProven, Prove(OnSite, new Claim(1, "maybe", "", "On-site repair on the next business day is included")).State);

        // One word proves nothing, though it stands in the offer
        Assert.Equal(State.NotProven, Prove(OnSite, new Claim(1, "yes", "", "included")).State);
    }

    [Fact]
    public void ADateIsReadAsADateAndOneThatCanBeReadTwoWaysIsNotGuessed()
    {
        var cell = Prove(Delivery, new Claim(1, "value", "22 February 2027", "We deliver all 40 laptops on 22 February 2027"));
        Assert.Equal((State.Stated, (decimal)new DateOnly(2027, 2, 22).DayNumber), (cell.State, cell.Value));
        Assert.Equal("22 Feb 2027", cell.Shown);

        var open = Prove(Delivery, new Claim(1, "value", "01.03.2027", "at the latest on 01.03.2027"));
        Assert.Equal(State.TwoReadings, open.State);
        Assert.Equal(["1 Mar 2027", "3 Jan 2027"], open.Readings);

        // Another date than the quote has, a date without its year, and half a date prove nothing
        Assert.Equal(State.NotProven, Prove(Delivery, new Claim(1, "value", "22 March 2027", "We deliver all 40 laptops on 22 February 2027")).State);
        Assert.Equal(State.NotProven, Prove(Delivery, new Claim(1, "value", "22 February", "We deliver all 40 laptops on 22 February 2027")).State);
        Assert.Equal(State.NotProven, Prove(Delivery, new Claim(1, "value", "2027", "We deliver all 40 laptops on 22 February 2027")).State);

        // "2 February 2027" stands in "22 February 2027" letter for letter, and is another day
        Assert.Equal(State.NotProven, Prove(Delivery, new Claim(1, "value", "2 February 2027", "We deliver all 40 laptops on 22 February 2027")).State);
    }

    [Fact]
    public void APriceIsTheSumOfItsLinesEachWithItsArithmetic()
    {
        var cell = Prove(Cost,
            Price("1,089.00", "Kestrel K14 laptop: EUR 1,089.00 per unit", "unit", "once", "excl"),
            Price("38.00", "The portal licence is EUR 38.00 per device and is charged each year", "unit", "year", "excl"));

        // 1,089.00 x 40 = 43,560.00, and 38.00 x 40 x 3 = 4,560.00
        Assert.Equal((State.Stated, 48_120.00m, "48,120.00 EUR"), (cell.State, cell.Value, cell.Shown));
        Assert.Equal(2, cell.Evidence.Count);
        Assert.All(cell.Evidence, e => Assert.Contains("40", e.Sum, StringComparison.Ordinal));
        Assert.NotEmpty(cell.Evidence[0].BesideSpans);
    }

    [Theory]
    [InlineData("total", "once", "excl")]
    [InlineData("unit", "once", "excl")]
    [InlineData("unit", "month", "excl")]
    [InlineData("unit", "year", "incl")]
    [InlineData("unit", "year", "none")]
    public void ALabelThatTheQuotedWordsDoNotCarryIsRefused(string basis, string period, string vat)
    {
        var cell = Prove(Cost, Price("38.00", "The portal licence is EUR 38.00 per device and is charged each year", basis, period, vat));
        Assert.Equal(State.NotProven, cell.State);
        Assert.Null(cell.Value);
    }

    [Fact]
    public void TheCodesOwnReadingIsTakenWhenTheModelGivesNoLabel()
    {
        // A yearly fee stays yearly, whatever the model leaves out
        var cell = Prove(Cost, Price("38.00", "The portal licence is EUR 38.00 per device and is charged each year"));
        Assert.Equal((State.Stated, 4_560.00m), (cell.State, cell.Value));
    }

    [Fact]
    public void OneLineThatDoesNotHoldMakesTheWholePriceUnproven()
    {
        var cell = Prove(Cost,
            Price("1,089.00", "Kestrel K14 laptop: EUR 1,089.00 per unit", "unit", "once", "excl"),
            Price("240.00", "Delivery and unpacking: EUR 240.00", "total", "once", "excl"));
        Assert.Equal(State.NotProven, cell.State);
        Assert.Null(cell.Value);

        // The page shows which line held and which did not
        Assert.Equal("", cell.Evidence[0].Why);
        Assert.NotEqual("", cell.Evidence[1].Why);
    }

    [Fact]
    public void AnAmountWithoutACurrencyInItsWordsIsRefused()
    {
        const string Text = "Laptop: 1,089.00 per unit. Our prices exclude VAT. Payment within 30.00 days.";
        Assert.Equal(State.NotProven, Prove(Cost, Text, new Claim(1, "value", "1,089.00", "Laptop: 1,089.00 per unit", "Our prices exclude VAT", "unit", "once", "excl")).State);
    }

    [Fact]
    public void VatThatTheWordsDoNotMentionIsSaidSo()
    {
        var cell = Prove(Cost, Price("1,089.00", "Kestrel K14 laptop: EUR 1,089.00 per unit", "unit", "once", "none", beside: ""));
        Assert.Equal(State.Stated, cell.State);
        Assert.Contains(cell.Notes, n => n.Contains("VAT", StringComparison.Ordinal));
    }

    [Fact]
    public void ATotalInMoneyIsReadAsThousandsAndAUnitPriceWithThreeDecimalsIsNotGuessed()
    {
        const string Text = "Laptops for the whole fleet: EUR 45.960 in total. Paper: EUR 1.659 per unit.";
        Assert.Equal(45_960.00m, Prove(Cost, Text, new Claim(1, "value", "45.960", "Laptops for the whole fleet: EUR 45.960 in total", "", "total", "once", "none")).Value);

        var open = Prove(Cost, Text, new Claim(1, "value", "1.659", "Paper: EUR 1.659 per unit", "", "unit", "once", "none"));
        Assert.Equal(State.TwoReadings, open.State);
        Assert.Equal(2, open.Readings.Count);
    }

    [Fact]
    public void TheSameClaimTwiceIsCountedOnce()
    {
        var claim = Price("1,089.00", "Kestrel K14 laptop: EUR 1,089.00 per unit", "unit", "once", "excl");
        Assert.Equal(43_560.00m, Prove(Cost, claim, claim).Value);
    }

    [Fact]
    public void AReaderOfALinkGetsTheQuotedWordsAndNoPlaceInTheOffer()
    {
        var proven = Prove(Warranty, new Claim(1, "value", "36", "The warranty is 36 months from delivery")).ForReader();
        Assert.Equal("The warranty is 36 months from delivery", proven.Evidence[0].Quote);
        Assert.Empty(proven.Evidence[0].Spans);

        var refused = Prove(Cost,
            Price("1,089.00", "Kestrel K14 laptop: EUR 1,089.00 per unit", "unit", "once", "excl"),
            Price("240.00", "Delivery and unpacking: EUR 240.00", "total", "once", "excl")).ForReader();
        Assert.Equal("", refused.Claim);
        Assert.DoesNotContain(refused.Evidence, e => e.Why.Length > 0);
    }
}

/// <summary>What "stated" promises: the number that code read is the one that the requirement asks about, and where the words leave two candidates the person chooses.</summary>
public class ReadingsTests
{
    private static readonly Terms Laptops = new(Quantity: 40, Months: 36, Currency: "EUR");
    private static readonly Requirement Cost = Some.Req("Total cost of 40 laptops", Kind.Price, 5);
    private static readonly Requirement Delivery = Some.Req("Delivery date", Kind.Date, 3);

    private static Cell Prove(Requirement requirement, string text, IReadOnlyDictionary<string, int>? picks, params Claim[] claims)
    {
        var offer = Some.Offer(text);
        return Prover.Prove(requirement, Laptops, claims, offer.Indexed, offer.Writing, picks);
    }

    private static Cell Prove(Requirement requirement, string text, params Claim[] claims) => Prove(requirement, text, null, claims);

    private static Claim Price(string value, string quote, string beside = "", string basis = "", string period = "", string vat = "") => new(1, "value", value, quote, beside, basis, period, vat);

    private static Dictionary<string, int> Pick(Requirement requirement, Cell cell, int pick) => new() { [Prover.PickKey(requirement.Id, cell.PickLine)] = pick };

    [Fact]
    public void AQuantityBesideAPriceIsNotReadAsOneNumberAndThePersonChooses()
    {
        // A row from a PDF: a quantity of 40 and a price of 149,00, or forty thousand. It was "Stated" as 40,149.00 EUR before
        const string Row = "All prices in EUR.\n\nMouse 40 149,00 EUR";
        var open = Prove(Cost, Row, Price("149,00", "Mouse 40 149,00 EUR"));
        Assert.Equal((State.TwoReadings, null), (open.State, open.Value));
        Assert.Equal(2, open.Readings.Count);

        Assert.Equal(149.00m, Prove(Cost, Row, Pick(Cost, open, 1), Price("149,00", "Mouse 40 149,00 EUR")).Value);
        Assert.Equal(40_149.00m, Prove(Cost, Row, Pick(Cost, open, 0), Price("149,00", "Mouse 40 149,00 EUR")).Value);

        // The same for a number with a unit: "Laptop 14 512 GB" is not 14,512 GB
        var memory = Some.Req("Storage", Kind.Higher, unit: "GB");
        Assert.Equal(State.TwoReadings, Prove(memory, "Laptop 14 512 GB", new Claim(1, "value", "512", "Laptop 14 512 GB")).State);
    }

    [Fact]
    public void ClauseNumbersDoNotDecideHowDecimalsAreWrittenAndAreNoFiguresOfTheirClause()
    {
        // A European offer with numbered clauses and whole prices. Its clause numbers "have a decimal point"; its prices have none
        const string Offer = "1. Scope\n\n1.1 We offer 40 laptops.\n\n1.2 The price is EUR 1.200 per unit.\n\n1.3 That is EUR 45.960 in total.\n\n1.4 The laptops have USB 3.2 ports.";
        Assert.Equal(Marks.Unknown, Some.Offer(Offer).Writing.Marks);

        // Money for everything is thousands whatever else the offer has. A price for one unit is asked about
        Assert.Equal(45_960.00m, Prove(Cost, Offer, Price("45.960", "1.3 That is EUR 45.960 in total")).Value);
        Assert.Equal(State.TwoReadings, Prove(Cost, Offer, Price("1.200", "1.2 The price is EUR 1.200 per unit")).State);

        // "1.3" at the beginning of clause 1.3 is its number by its place after 1.2, and no figure that could be meant
        Assert.Equal("", Prove(Some.Req("Laptops", Kind.Higher), Offer, new Claim(1, "value", "40", "1.1 We offer 40 laptops")).Caution);

        // A paragraph that begins with a quantity is not a clause: 40 does not follow 1
        var quantity = Prove(Some.Req("Laptops", Kind.Higher), "1. What we offer\n\n40 Kestrel K14 business laptops, each with a display.", new Claim(1, "value", "40", "40 Kestrel K14 business laptops"));
        Assert.Equal((State.Stated, 40m), (quantity.State, quantity.Value));
    }

    [Fact]
    public void ARowUnderAHeadingIsReadCellByCellUnderItsOwnHeading()
    {
        const string Table = "Item | Qty | Unit price, EUR excl. VAT | Total, EUR excl. VAT\n\nLaptop | 40 | 1.049,00 | 41.960,00\n\nDocking station | 10 | 149,00 | 1.490,00\n\nDelivery and installation | 1 | 360,00 | 360,00";
        const string Head = "Unit price, EUR excl. VAT";

        // The last column is a total, whatever the model calls it
        Assert.Equal(State.NotProven, Prove(Cost, Table, Price("41.960,00", "Laptop | 40 | 1.049,00 | 41.960,00", Head, "unit", "once", "excl")).State);
        Assert.Equal(41_960.00m, Prove(Cost, Table, Price("1.049,00", "Laptop | 40 | 1.049,00 | 41.960,00", Head, "unit", "once", "excl")).Value);

        // The row's own quantity is used, not the buyer's 40, and the cell says so. These were 5,960.00 and 14,400.00 before
        var dock = Prove(Cost, Table, Price("149,00", "Docking station | 10 | 149,00 | 1.490,00", Head, "unit", "once", "excl"));
        Assert.Equal((State.Stated, 1_490.00m), (dock.State, dock.Value));
        Assert.NotEqual("", dock.Caution);
        Assert.Contains("10", dock.Evidence[0].Sum, StringComparison.Ordinal);
        Assert.Equal(360.00m, Prove(Cost, Table, Price("360,00", "Delivery and installation | 1 | 360,00 | 360,00", Head, "unit", "once", "excl")).Value);

        // All three rows, each amount once
        var all = Prove(Cost, Table, Price("1.049,00", "Laptop | 40 | 1.049,00 | 41.960,00", Head), Price("149,00", "Docking station | 10 | 149,00 | 1.490,00", Head), Price("360,00", "Delivery and installation | 1 | 360,00 | 360,00", Head));
        Assert.Equal(41_960.00m + 1_490.00m + 360.00m, all.Value);
    }

    [Fact]
    public void ANumberThatMayBeTheRowsQuantityIsOfferedBesideTheBuyersUnits()
    {
        // No total to check the row against, and no heading for its second cell: 10 may be the row's quantity or anything else
        const string Rows = "Unit prices in EUR, excluding VAT.\n\nDocking station | 10 | 149,00";
        var open = Prove(Cost, Rows, Price("149,00", "Docking station | 10 | 149,00", "Unit prices in EUR, excluding VAT", "unit", "once", "excl"));
        Assert.Equal(State.TwoReadings, open.State);
        Assert.Equal(1_490.00m, Prove(Cost, Rows, Pick(Cost, open, 0), Price("149,00", "Docking station | 10 | 149,00", "Unit prices in EUR, excluding VAT", "unit", "once", "excl")).Value);
        Assert.Equal(5_960.00m, Prove(Cost, Rows, Pick(Cost, open, 1), Price("149,00", "Docking station | 10 | 149,00", "Unit prices in EUR, excluding VAT", "unit", "once", "excl")).Value);

        // When the number is the buyer's own quantity there is nothing to ask
        Assert.Equal(State.Stated, Prove(Cost, "Unit prices in EUR, excluding VAT.\n\nLaptop | 40 | 1.049,00", Price("1.049,00", "Laptop | 40 | 1.049,00", "Unit prices in EUR, excluding VAT")).State);
    }

    [Fact]
    public void ARowWhoseCurrencyStandsInTheHeadingIsMarkedWhenNothingSaysWhichFigureIsMeant()
    {
        // The figures do not add up to each other, and the second quote is no heading row: every number of the row could be meant
        const string Card = "Day rates in GBP, excluding VAT.\n\nLevel 7 | 2,158.00 | 2,102.00 | 1,926.00";
        var cell = Prove(Cost, Card, Price("1,926.00", "Level 7 | 2,158.00 | 2,102.00 | 1,926.00", "Day rates in GBP, excluding VAT", "unit", "once", "excl"));
        Assert.Equal(State.Stated, cell.State);
        Assert.NotEqual("", cell.Caution);
    }

    [Theory]
    [InlineData("Licence for the whole group: EUR 45k", "45k", 45_000.00)]
    [InlineData("Licence for the whole group: EUR 45k", "45", 45_000.00)]
    [InlineData("Licence for the whole group: EUR 1.2 million", "1.2", 1_200_000.00)]
    [InlineData("Laptop: EUR1,089.00 in total", "1,089.00", 1_089.00)]
    public void AnAmountIsReadWithTheWordThatMultipliesIt(string offer, string value, double cost) => Assert.Equal((decimal)cost, Prove(Cost, offer, Price(value, offer)).Value);

    [Fact]
    public void TheSameAmountQuotedTwiceIsCountedOnceAndTwoEqualAmountsAreTwo()
    {
        const string Terms = "Every laptop is enrolled in the portal. The portal licence is EUR 38.00 per device and is charged each year.";
        var twice = Prove(Cost, Terms, Price("38.00", "The portal licence is EUR 38.00 per device and is charged each year"), Price("38.00", "licence is EUR 38.00 per device and is charged each year"));
        Assert.Equal((4_560.00m, ""), (twice.Value, twice.Caution));
        Assert.Single(twice.Evidence);
        Assert.NotEmpty(twice.Notes);

        // The second quote leaves out "each year", so its words give another sum for the same amount. One is counted, and the cell asks for a look
        var differing = Prove(Cost, Terms, Price("38.00", "The portal licence is EUR 38.00 per device and is charged each year"), Price("38.00", "The portal licence is EUR 38.00 per device"));
        Assert.Equal(4_560.00m, differing.Value);
        Assert.NotEqual("", differing.Caution);

        // Two fees of the same amount in one sentence, in two blocks with the same quote: 480.00, not 240.00
        const string Fees = "Delivery EUR 240.00 and set-up EUR 240.00, both charged once.";
        Assert.Equal(480.00m, Prove(Cost, Fees, Price("240.00", "Delivery EUR 240.00 and set-up EUR 240.00"), Price("240.00", "Delivery EUR 240.00 and set-up EUR 240.00")).Value);
        Assert.Equal(480.00m, Prove(Cost, Fees, Price("240.00", "Delivery EUR 240.00 and set-up EUR 240.00"), Price("240.00", "Delivery EUR 240.00 and set-up EUR 240.00"), Price("240.00", "Delivery EUR 240.00 and set-up EUR 240.00")).Value);

        // The same words in two places of the offer: both are added, and the cell asks for a look
        const string Both = "Portal licence EUR 38.00 per device.\n\nA long paragraph of other terms stands between the two.\n\nThe fee for the portal is EUR 38.00 per device.";
        var places = Prove(Cost, Both, Price("38.00", "Portal licence EUR 38.00 per device"), Price("38.00", "The fee for the portal is EUR 38.00 per device"));
        Assert.Equal(3_040.00m, places.Value);
    }

    [Fact]
    public void ADiscountIsTakenOffOnlyWhenItsSignSaysSoAndIsAskedAboutOtherwise()
    {
        var signed = Prove(Cost, "Laptops EUR 40,000.00 in total.\n\nFleet discount: -EUR 2,000.00", Price("40,000.00", "Laptops EUR 40,000.00 in total"), Price("2,000.00", "Fleet discount: -EUR 2,000.00"));
        Assert.Equal((State.Stated, 38_000.00m), (signed.State, signed.Value));
        Assert.NotEqual("", signed.Caution);

        // Without a sign the amount may be what is taken off or the price after it. It was added to the price before: 42,000.00
        const string Unsigned = "Laptops EUR 40,000.00 in total.\n\nFleet discount: EUR 2,000.00";
        var open = Prove(Cost, Unsigned, Price("40,000.00", "Laptops EUR 40,000.00 in total"), Price("2,000.00", "Fleet discount: EUR 2,000.00"));
        Assert.Equal(State.TwoReadings, open.State);
        Assert.Equal(1, open.PickLine);
        Assert.Equal(38_000.00m, Prove(Cost, Unsigned, Pick(Cost, open, 0), Price("40,000.00", "Laptops EUR 40,000.00 in total"), Price("2,000.00", "Fleet discount: EUR 2,000.00")).Value);
    }

    [Fact]
    public void ARangeIsTwoReadingsAndAFromPriceIsNoAmount()
    {
        var range = Prove(Cost, "Laptop: EUR 900.00-1,100.00 per unit", Price("900.00", "Laptop: EUR 900.00-1,100.00 per unit"));
        Assert.Equal(State.TwoReadings, range.State);
        Assert.Equal(2, range.Readings.Count);

        Assert.Equal(State.NotProven, Prove(Cost, "Laptops from EUR 900 per unit", Price("900", "Laptops from EUR 900 per unit")).State);

        var days = Some.Req("Delivery time", Kind.Lower, unit: "days");
        var delivery = Prove(days, "Delivery in 10-12 days", new Claim(1, "value", "10", "Delivery in 10-12 days"));
        Assert.Equal((State.TwoReadings, 2), (delivery.State, delivery.Readings.Count));
        Assert.Equal(12m, Prove(days, "Delivery in 10-12 days", Pick(days, delivery, 1), new Claim(1, "value", "10", "Delivery in 10-12 days")).Value);
    }

    [Fact]
    public void WhenTwoLinesAreOpenThePageAsksAboutTheFirstAndTheAnswerSettlesThatOne()
    {
        const string Offer = "Laptop: EUR 1.200 per unit.\n\nDock: EUR 1.659 per unit.";
        Claim[] claims = [Price("1.200", "Laptop: EUR 1.200 per unit"), Price("1.659", "Dock: EUR 1.659 per unit")];
        var open = Prove(Cost, Offer, claims);
        Assert.Equal((State.TwoReadings, 0), (open.State, open.PickLine));
        Assert.Contains("1,200.00", open.Readings[0], StringComparison.Ordinal);

        // The answer for the laptop leaves the dock open, with the dock's own readings
        var next = Prove(Cost, Offer, Pick(Cost, open, 0), claims);
        Assert.Equal((State.TwoReadings, 1), (next.State, next.PickLine));
        Assert.Contains("1,659.00", next.Readings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ADollarIsTheOneThatTheOfferNamesAndAnUnknownSignIsNotConverted()
    {
        Assert.Equal(Rates.Convert(1000m, "AUD", "EUR"), Prove(Cost, "Laptops A$ 1,000 in total", Price("1,000", "Laptops A$ 1,000 in total")).Value);
        Assert.Equal(Rates.Convert(1000m, "CAD", "EUR"), Prove(Cost, "All prices are in CAD.\n\nLaptops $1,000 in total", Price("1,000", "Laptops $1,000 in total")).Value);
        Assert.Equal(State.NotProven, Prove(Cost, "Laptops NZ$1,000 in total", Price("1,000", "Laptops NZ$1,000 in total")).State);

        var plain = Prove(Cost, "Laptops $1,000 in total", Price("1,000", "Laptops $1,000 in total"));
        Assert.Equal(Rates.Convert(1000m, "USD", "EUR"), plain.Value);
        Assert.Contains(plain.Notes, n => n.Contains('$'));
    }

    [Fact]
    public void AVatRateInBracketsIsTheOffersOwnAndTheBuyersIsNotUsedInItsPlace()
    {
        var offer = Some.Offer("Laptops EUR 1,240.00 incl. VAT (24%)");
        var cell = Prover.Prove(Cost, Laptops with { VatPercent = 20m }, [Price("1,240.00", "Laptops EUR 1,240.00 incl. VAT (24%)")], offer.Indexed, offer.Writing);
        Assert.Equal(1_000.00m, cell.Value);
    }

    [Fact]
    public void AFeeThatIsNotPaidInEveryPeriodIsCountedForTheTermAndMarked()
    {
        var cell = Prove(Cost, "Portal: EUR 38.00 per device per year from the second year", Price("38.00", "Portal: EUR 38.00 per device per year from the second year"));
        Assert.Equal((State.Stated, 4_560.00m), (cell.State, cell.Value));
        Assert.NotEqual("", cell.Caution);
    }

    [Fact]
    public void AReplyThatWasCutOrBrokenProvesNoPrice()
    {
        const string Offer = "Laptop: EUR 1,089.00 per unit";
        Assert.Equal(State.NotProven, Prove(Cost, Offer, Price("1,089.00", Offer), new Claim(1, Claim.Cut)).State);
        Assert.Equal(State.NotProven, Prove(Cost, Offer, Price("1,089.00", Offer), new Claim(1, Claim.Broken, "240.00", "Delivery EUR 240.00")).State);
        Assert.Equal(State.Stated, Prove(Cost, Offer, Price("1,089.00", Offer)).State);
    }

    [Theory]
    [InlineData("EUR 9999999999999999999999999999 per unit", "9999999999999999999999999999")]
    [InlineData("EUR 1.\u0662\u0660\u0660 per unit", "1.\u0662\u0660\u0660")]
    public void AFigureThatTheCodeCannotCountWithIsNotProvenAndNothingThrows(string offer, string value)
    {
        var cell = Prover.Prove(Cost, new Terms(1_000_000, 120), [Price(value, offer)], Some.Indexed(offer), Marks.Unknown);
        Assert.Equal(State.NotProven, cell.State);
    }

    [Fact]
    public void OfTwoDatesTheNamedOneIsReadAndTheCellIsMarked()
    {
        const string Offer = "Offer of 4 December 2026, delivery on 22 February 2027.";
        var cell = Prove(Delivery, Offer, new Claim(1, "value", "4 December 2026", "Offer of 4 December 2026, delivery on 22 February 2027"));
        Assert.Equal(State.Stated, cell.State);
        Assert.NotEqual("", cell.Caution);
        Assert.Equal("", Prove(Delivery, Offer, new Claim(1, "value", "22 February 2027", "delivery on 22 February 2027")).Caution);
    }

    [Fact]
    public void TheOffersOtherDatesSettleWhetherTheDayStandsFirst()
    {
        // "22.02.2027" can only be day first, so "01.03.2027" in the same offer is the first of March
        var settled = Prove(Delivery, "Offer dated 22.02.2027.\n\nDelivery on 01.03.2027.", new Claim(1, "value", "01.03.2027", "Delivery on 01.03.2027"));
        Assert.Equal((State.Stated, "1 Mar 2027"), (settled.State, settled.Shown));
        Assert.NotEmpty(settled.Notes);
        Assert.Equal("3 Jan 2027", Prove(Delivery, "Offer dated 02/22/2027.\n\nDelivery on 01/03/2027.", new Claim(1, "value", "01/03/2027", "Delivery on 01/03/2027")).Shown);
        Assert.Equal(State.TwoReadings, Prove(Delivery, "Delivery on 01.03.2027.", new Claim(1, "value", "01.03.2027", "Delivery on 01.03.2027")).State);
    }

    [Fact]
    public void ADateThatIsBrokenOverTwoLinesOfTheOfferIsRead()
    {
        var offer = new Offer(new Doc("d", "Offer", 1, [new Block(1, false, "We deliver all 40 laptops on 22"), new Block(1, false, "February 2027 to your office.")]));
        var cell = Prover.Prove(Delivery, Laptops, [new Claim(1, "value", "22 February 2027", "We deliver all 40 laptops on 22 February 2027")], offer.Indexed, offer.Writing);
        Assert.Equal((State.Stated, "22 Feb 2027"), (cell.State, cell.Shown));
    }

    [Fact]
    public void AmountsAreComparedInOneCurrencyAndNumbersOnlyInOneUnit()
    {
        var rate = Some.Req("Hourly rate for changes", Kind.Lower);
        var sek = Prove(rate, "Changes are charged at SEK 950 per hour.", new Claim(1, "value", "950", "Changes are charged at SEK 950 per hour"));
        var eur = Prove(rate, "Changes are charged at EUR 110 per hour.", new Claim(1, "value", "110", "Changes are charged at EUR 110 per hour"));

        // SEK 950 is about EUR 85, which is less than 110: it was 950 against 110 before
        Assert.Equal((Rates.Convert(950m, "SEK", "EUR"), Prover.Money), (sek.Value, sek.Unit));
        Assert.True(sek.Value < eur.Value);
        Assert.NotEqual("", sek.Evidence[0].Sum);

        // A requirement in a currency reads amounts in it
        var inPounds = Some.Req("Hourly rate", Kind.Lower, unit: "GBP");
        Assert.Equal("GBP", inPounds.Unit);
        Assert.Equal(Rates.Convert(110m, "EUR", "GBP"), Prove(inPounds, "Changes are charged at EUR 110 per hour.", new Claim(1, "value", "110", "Changes are charged at EUR 110 per hour")).Value);
        Assert.Equal(State.NotProven, Prove(inPounds, "A reply within 110 minutes.", new Claim(1, "value", "110", "A reply within 110 minutes")).State);
    }

    [Fact]
    public void WithoutAUnitInTheRequirementOffersInDifferentUnitsAreNotScoredAgainstEachOther()
    {
        var warranty = Some.Req("Warranty", Kind.Higher);
        var (years, months) = (Some.Offer("The warranty is 2 years.", id: "a"), Some.Offer("The warranty is 24 months.", id: "b"));
        var board = Board.Empty.WithRequirements([warranty])
            .With("a", [warranty], [new Claim(1, "value", "2", "The warranty is 2 years")])
            .With("b", [warranty], [new Claim(1, "value", "24", "The warranty is 24 months")]);
        var table = Table.Of(board, [years, months]);

        // 2 and 24 were compared as they stand before, and 24 months won over 2 years
        Assert.All(table.Cells, column => Assert.Equal((State.NotProven, null), (column[0].State, column[0].Value)));
        Assert.All(table.Cells, column => Assert.NotEqual("", column[0].Why));

        // With the unit set, the code converts, and they are level
        var set = Some.Req("Warranty", Kind.Higher, unit: "months");
        var converted = Table.Of(Board.Empty.WithRequirements([set]).With("a", [set], [new Claim(1, "value", "2", "The warranty is 2 years")]).With("b", [set], [new Claim(1, "value", "24", "The warranty is 24 months")]), [years, months]);
        Assert.Equal([24m, 24m], converted.Cells.Select(c => c[0].Value));

        // The same unit in every offer is compared as it stands
        var same = Table.Of(board.With("a", [warranty], [new Claim(1, "value", "24", "The warranty is 24 months")]), [Some.Offer("The warranty is 24 months.", id: "a"), months]);
        Assert.All(same.Cells, column => Assert.Equal(State.Stated, column[0].State));
    }

    [Fact]
    public void WorkingDaysAsTheRequirementsUnitCanBeProven()
    {
        var working = Some.Req("Repair time", Kind.Lower, unit: "working days");
        Assert.Equal(5m, Prove(working, "A courier returns it within five working days.", new Claim(1, "value", "five", "returns it within five working days")).Value);
        Assert.Equal(5m, Prove(working, "A courier returns it within 7 days.", new Claim(1, "value", "7", "returns it within 7 days")).Value);
    }

    [Fact]
    public void MoneyForEverythingIsThousandsAlsoInAnOfferThatWritesDecimalPoints()
    {
        // The offer's other amounts say that a point is a decimal mark. A total of 45.96 euros for a fleet is still no reading: no currency has thousandths
        const string Offer = "Support EUR 38.00 a year.\n\nLicence EUR 12.50 once.\n\nLaptops for the fleet: EUR 45.960 in total.\n\nPaper: EUR 1.659 per unit.";
        Assert.Equal(Marks.Point, Some.Offer(Offer).Writing.Marks);
        Assert.Equal(45_960.00m, Prove(Cost, Offer, Price("45.960", "Laptops for the fleet: EUR 45.960 in total")).Value);
        Assert.Equal(66.36m, Prove(Cost, Offer, Price("1.659", "Paper: EUR 1.659 per unit")).Value);
    }

    [Fact]
    public void ANumberThatBeginsAParagraphIsAClauseNumberOnlyWhereItFollowsTheNumbering()
    {
        // "3.5 kg" after clause 1 does not follow it, so it is a weight and not clause 3.5
        var weight = Some.Req("Weight", Kind.Lower, unit: "kg");
        var cell = Prove(weight, "1. The laptop\n\n3.5 kg per laptop is the weight with its charger.", new Claim(1, "value", "3.5", "3.5 kg per laptop is the weight"));
        Assert.Equal((State.Stated, 3.5m), (cell.State, cell.Value));
    }

    [Fact]
    public void AClaimOfAShapeThatNobodyForesawIsOneUnprovenCellAndNothingThrows()
    {
        // A price block that was cut off after its answer, one without a value whose quote is not in the offer, and one whose quote has two amounts
        const string Offer = "Laptop EUR 900.00 each, dock EUR 100.00 each.";
        Assert.Equal(State.NotProven, Prove(Cost, Offer, new Claim(1, "value")).State);
        Assert.Equal(State.NotProven, Prove(Cost, Offer, new Claim(1, "value", "", "These words are not in the offer")).State);
        Assert.Equal(State.NotProven, Prove(Cost, Offer, new Claim(1, "value", "", "Laptop EUR 900.00 each, dock EUR 100.00 each")).State);
    }

    [Theory]
    [InlineData("Payment within thirty (30) days.", "30")]
    [InlineData("Payment within 30 (thirty) days.", "30")]
    [InlineData("30 % on order and the rest 30 days after delivery.", "30")]
    public void TheUnitIsFoundPastABracketAndTheNumberThatFitsTheUnitIsTaken(string offer, string value)
    {
        var cell = Prove(Some.Req("Payment term", Kind.Higher, unit: "days"), offer, new Claim(1, "value", value, offer.TrimEnd('.')));
        Assert.Equal((State.Stated, 30m, ""), (cell.State, cell.Value, cell.Caution));
    }

    [Fact]
    public void ADateIsFoundWhereItStandsWholeAlsoWhenItsLettersStandInsideAnotherDateFirst()
    {
        var cell = Prove(Delivery, "Delivery on 12 March 2027 or 2 March 2027.", new Claim(1, "value", "2 March 2027", "Delivery on 12 March 2027 or 2 March 2027"));
        Assert.Equal((State.Stated, "2 Mar 2027"), (cell.State, cell.Shown));
    }

    [Fact]
    public void ATableWithAnOpenReadingIsNotSettledAndBecomesSoWhenTheBuyerChooses()
    {
        var offers = new[] { Some.Offer("Laptop: EUR 1.200 per unit.", id: "a"), Some.Offer("Laptop: EUR 1,300.00 per unit.", id: "b") };
        var board = Board.Empty.WithRequirements([Cost]).With("a", [Cost], [Price("1.200", "Laptop: EUR 1.200 per unit")]).With("b", [Cost], [Price("1,300.00", "Laptop: EUR 1,300.00 per unit")]);
        var open = Table.Of(board, offers);
        Assert.False(open.IsSettled);
        Assert.Equal((OutWhy.TwoReadings, "b"), (open.Ranking.Standings[0].Out, open.Ranking.Verdict.Winner));

        var chosen = Table.Of(board.WithPick("a", Prover.PickKey(Cost.Id, open.Cells[0][0].PickLine), 0), offers);
        Assert.True(chosen.IsSettled);
        Assert.Equal((OutWhy.None, "a"), (chosen.Ranking.Standings[0].Out, chosen.Ranking.Verdict.Winner));
    }
}

public class NumbersTests
{
    [Theory]
    [InlineData("1,149.00", 1149.00)]
    [InlineData("1.149,00", 1149.00)]
    [InlineData("1 149,00", 1149.00)]
    [InlineData("45 960,00", 45960.00)]
    [InlineData("1'234.50", 1234.50)]
    [InlineData("12,50", 12.50)]
    [InlineData("12.5", 12.5)]
    [InlineData("0,125", 0.125)]
    [InlineData("0.125", 0.125)]
    [InlineData("1,200,000", 1200000)]
    [InlineData("1.200.000", 1200000)]
    [InlineData("38", 38)]
    [InlineData("12345", 12345)]
    public void ANumberThatCanBeReadOneWayIsReadThatWay(string written, double value) => Assert.Equal([(decimal)value], Numbers.Readings(written));

    [Theory]
    [InlineData("1.200")]
    [InlineData("1,200")]
    [InlineData("45.960")]
    [InlineData("1,659")]
    public void OneMarkWithThreeDigitsBehindItIsTwoReadingsAndNeverAGuess(string written)
    {
        var readings = Numbers.Readings(written);
        Assert.Equal(2, readings.Count);
        Assert.Equal(readings[0], readings[1] * 1000m);
    }

    [Fact]
    public void TheOffersOwnDecimalsSettleWhichReadingItIs()
    {
        Assert.Equal([1200m], Numbers.Readings("1.200", Marks.Comma));
        Assert.Equal([1.2m], Numbers.Readings("1.200", Marks.Point));
        Assert.Equal([1.659m], Numbers.Readings("1,659", Marks.Comma));
        Assert.Equal([1659m], Numbers.Readings("1,659", Marks.Point));
    }

    [Theory]
    [InlineData("Laptop 1.049,00 EUR and support 59,00 EUR", Marks.Comma)]
    [InlineData("EUR 1,089.00 per unit, EUR 38.00 per device", Marks.Point)]
    [InlineData("One price of 12,50 and one of 12.50", Marks.Unknown)]
    [InlineData("A single 12,50 settles nothing", Marks.Unknown)]
    [InlineData("Section 4.2 on 31.03.2026, total 45,960", Marks.Unknown)]
    [InlineData("No numbers with decimals: 40 laptops, 1.200 each", Marks.Unknown)]
    [InlineData("1.1 Scope\n1.2 Prices\nEUR 1.200 per unit and EUR 45.960 in total", Marks.Unknown)]
    [InlineData("The laptop has USB 3.2 and Wi-Fi 6.0, see clause 6.4", Marks.Unknown)]
    [InlineData("A penalty of 0.5% and interest of 7.5 % a year", Marks.Point)]
    [InlineData("6.1 Terms\n6.2 Price EUR 1.049,00, support 59,00 EUR", Marks.Comma)]
    public void HowAnOfferWritesDecimalsIsReadFromItsOwnNumbers(string text, Marks marks) => Assert.Equal(marks, Numbers.MarksOf(text));

    [Theory]
    [InlineData("4.2.7")]
    [InlineData("31.03.2026")]
    [InlineData("abc")]
    [InlineData("")]
    public void WhatIsNoSingleNumberHasNoReading(string written) => Assert.Empty(Numbers.Readings(written));

    [Fact]
    public void TheNumbersOfATextAreFoundAndDatesTimesAndNamesAreLeftOut()
    {
        var text = "Kestrel K14, model A4 v2: 40 units at EUR 1,089.00 on 31/03/2027 at 14:00, valid 2026-12-01, less -5.5%";
        Assert.Equal(["40", "1,089.00", "5.5"], Numbers.In(text).Select(n => text[n.Start..n.End]));
        Assert.Equal(-5.5m, Numbers.In(text)[^1].Readings[0]);
    }

    [Theory]
    [InlineData("Delivery in 10-12 days")]
    [InlineData("Delivery in 10 to 12 days")]
    [InlineData("EUR 10 - EUR 12 per unit")]
    public void ARangeIsTwoNumbersThatKnowEachOtherAndNotANegativeOne(string text)
    {
        var numbers = Numbers.In(text);
        Assert.Equal([10m, 12m], numbers.Select(n => n.Readings[0]));
        Assert.Equal((1, 0), (numbers[0].Pair, numbers[1].Pair));
        Assert.Equal(-1, Numbers.In("10 days, 12 months")[0].Pair);
    }

    [Fact]
    public void ANumberIsFoundOnlyWholeAsTheModelGaveIt()
    {
        var row = "Mouse | 40 | 149,00";
        Assert.Equal([149.00m], Numbers.Find(row, "149,00")!.Readings);

        // "5" is not found in "0.5", and a part of a number with marks is not found
        Assert.Null(Numbers.Find("a penalty of 0.5%", "5"));
        Assert.Null(Numbers.Find("EUR 1,089.50", "1,089"));
        Assert.Null(Numbers.Find("EUR 1,089.00", "about a thousand"));
        Assert.NotNull(Numbers.Find("EUR 1 089,00", "1\u00A0089,00"));
    }

    [Fact]
    public void AGapMayGroupThousandsOrDivideTwoNumbersAndBothReadingsComeBack()
    {
        // A quantity of 40 beside a price of 149,00, or forty thousand: the text alone does not say
        var open = Numbers.Find("Mouse 40 149,00 EUR", "149,00")!;
        Assert.Equal(Doubt.Gap, open.Doubt);
        Assert.Equal([40149.00m, 149.00m], open.Readings);
        Assert.Equal([40149.00m, 149.00m], Numbers.Find("Mouse 40 149,00 EUR", "40 149,00")!.Readings);
        Assert.Equal([14512m, 512m], Numbers.Find("Laptop 14 512 GB", "512")!.Readings);

        // A group that begins with a nought is part of its number, and so is every group in an offer that writes such numbers
        Assert.Equal([10000m], Numbers.Find("a fee of 10 000 euros", "10 000")!.Readings);
        Assert.Equal([45060.50m], Numbers.In("Total 45 060,50 EUR")[0].Readings);
        var grouping = Numbers.WritingOf(["Total 45 060,00 EUR", "Mouse 40 149,00 EUR"]);
        Assert.True(grouping.GroupsWithGaps);
        Assert.Equal([40149.00m], Numbers.In("Mouse 40 149,00 EUR", grouping)[0].Readings);
        Assert.Null(Numbers.Find("Mouse 40 149,00 EUR", "149,00", grouping));
        Assert.False(Numbers.WritingOf(["Mouse 40 149,00 EUR"]).GroupsWithGaps);
    }

    [Theory]
    [InlineData("Licence for the whole group: EUR 45k", 45000)]
    [InlineData("EUR 1.2 million for the fleet", 1200000)]
    [InlineData("€5m in total", 5000000)]
    [InlineData("a budget of 2 thousand euros", 2000)]
    [InlineData("USD 3bn", 3000000000)]
    public void AWordOrLetterThatMultipliesBelongsToTheNumber(string text, double value)
    {
        var number = Numbers.In(text)[0];
        Assert.Equal([(decimal)value], number.Readings);
        Assert.NotNull(Numbers.CurrencyAt(text, number));
    }

    [Fact]
    public void ALetterThatMayBeAUnitOrAMillionIsNotGuessed()
    {
        // Five metres of cable, or five million: without a currency the code does not say
        Assert.Empty(Numbers.In("5m of cable")[0].Readings);
        Assert.Equal(Doubt.Unreadable, Numbers.In("5m of cable")[0].Doubt);
        Assert.Equal([512m], Numbers.In("512GB drive")[0].Readings);
    }

    [Theory]
    [InlineData("-€500", -500)]
    [InlineData("-EUR 500.00", -500)]
    [InlineData("500,00- EUR", -500)]
    [InlineData("(500.00)", -500)]
    [InlineData("(EUR 500.00)", -500)]
    [InlineData("less -5.5%", -5.5)]
    [InlineData("K14-2 units", 2)]
    [InlineData("(36)", 36)]
    [InlineData("EUR 500.00", 500)]
    public void TheSignOfAnAmountIsReadOnEitherSideOfItsCurrency(string text, double value) => Assert.Equal((decimal)value, Numbers.In(text)[^1].Readings[0]);

    [Theory]
    [InlineData("from EUR 900 per unit", true)]
    [InlineData("starting at €900", true)]
    [InlineData("approx. 900 EUR", true)]
    [InlineData("up to EUR 900", true)]
    [InlineData("EUR 900 per unit", false)]
    [InlineData("36 months from delivery", false)]
    public void AFromPriceIsMarkedAsNoExactFigure(string text, bool isLoose) => Assert.Equal(isLoose, Numbers.In(text)[0].IsLoose);

    [Fact]
    public void NumbersInWordsAreReadAndOneOnlyBeforeAStretchOfTime()
    {
        Assert.Equal([2m, 12m], Numbers.In("The warranty is two years, 12 months for batteries").Select(n => n.Readings[0]));
        Assert.Equal([25m], Numbers.In("within twenty-five working days").Select(n => n.Readings[0]));
        Assert.Equal([1m], Numbers.In("a one-year warranty").Select(n => n.Readings[0]));
        Assert.Empty(Numbers.In("a one-off fee for one of them, from the second year"));
        Assert.Equal(2m, Numbers.Find("a two-year warranty", "two")!.Readings[0]);

        // By value, when the model writes the number another way than the offer
        Assert.Equal(2m, Numbers.Find("a two-year warranty", "2")!.Readings[0]);
        Assert.Equal(1049.00m, Numbers.Find("Laptop | 40 | 1.049,00 | 41.960,00 EUR", "1049.00")!.Readings[0]);
    }

    [Fact]
    public void ADateWithItsMonthInWordsHoldsNoNumbers()
    {
        Assert.Equal([40m], Numbers.In("We deliver all 40 laptops on 22 February 2027").Select(n => n.Readings[0]));
    }

    [Fact]
    public void AFigureTooLongToCountWithOrInOtherDigitsHasNoReading()
    {
        Assert.Empty(Numbers.In("EUR 9999999999999999999999999999")[0].Readings);
        Assert.Empty(Numbers.Readings("1.\u0662\u0660\u0660"));
        Assert.Equal([999999999999999m], Numbers.In("999999999999999")[0].Readings);
    }

    [Fact]
    public void ALineOfThousandsOfGroupsIsLookedThroughInTimeThatGrowsWithItsLength()
    {
        // The work is bounded, not the clock: a count of steps would be the exact test, and this is the nearest a test can get without one. Sixty thousand groups took minutes with unbounded groups
        var line = string.Concat(Enumerable.Repeat("111 ", 60_000));
        Assert.Equal(Marks.Unknown, Numbers.MarksOf(line));
        Assert.Equal(Marks.Unknown, Numbers.WritingOf(Enumerable.Repeat("111 111 111 111 111 111 111 111 111 111", 5_000)).Marks);
    }

    [Theory]
    [InlineData("EUR 1,089.00 per unit", "EUR")]
    [InlineData("€1,089.00 per unit", "EUR")]
    [InlineData("€ 1 089,00", "EUR")]
    [InlineData("1 089,00 € / kpl", "EUR")]
    [InlineData("1,089.00 euros", "EUR")]
    [InlineData("£1,152.00 each", "GBP")]
    [InlineData("USD 1,089.00", "USD")]
    [InlineData("$1,089.00", "$")]
    [InlineData("US$1,089.00", "USD")]
    [InlineData("A$ 1,089.00", "AUD")]
    [InlineData("CAD $1,089.00", "CAD")]
    [InlineData("NZ$1,089.00", "?")]
    [InlineData("HK$ 1,089.00", "?")]
    [InlineData("1,089.00 Canadian dollars", "CAD")]
    [InlineData("EUR1,089.00", "EUR")]
    [InlineData("-€1,089.00", "EUR")]
    [InlineData("SEK 11 900,00", "SEK")]
    [InlineData("price 1,089.00 per unit", null)]
    [InlineData("1,089.00 kr", null)]
    public void TheCurrencyIsTheOneWrittenBesideTheNumber(string text, string? currency) => Assert.Equal(currency, Numbers.CurrencyAt(text, Numbers.In(text)[0]));

    [Fact]
    public void ASignThatADigitFollowsDirectlyBelongsToThatNumber()
    {
        const string Row = "Laptops, 40 €1,089.00 each";
        var numbers = Numbers.In(Row);
        Assert.Null(Numbers.CurrencyAt(Row, numbers[0]));
        Assert.Equal("EUR", Numbers.CurrencyAt(Row, numbers[1]));

        // So a quote that begins at the sign cuts no number, and is found
        Assert.NotNull(Some.Indexed(Row).Find("€1,089.00 each"));
    }

    [Fact]
    public void TheKindOfDollarIsTheOneThatTheOfferNames()
    {
        Assert.Equal("AUD", Numbers.WritingOf(["All prices in AUD.", "Laptop $1,000"]).Dollar);
        Assert.Null(Numbers.WritingOf(["Laptop $1,000"]).Dollar);
        Assert.Null(Numbers.WritingOf(["USD 5 or CAD 7"]).Dollar);
        Assert.Equal("CAD", Numbers.CurrencyIn("Prices in CAD: $1,000 each"));
    }

    [Fact]
    public void WhetherDatesBeginWithTheDayIsReadFromADateThatCanBeReadOneWayOnly()
    {
        Assert.True(Numbers.WritingOf(["Offer of 22.02.2027", "Delivery 01.03.2027"]).IsDayFirst);
        Assert.False(Numbers.WritingOf(["Offer of 02/22/2027"]).IsDayFirst);
        Assert.Null(Numbers.WritingOf(["Delivery 01.03.2027"]).IsDayFirst);
        Assert.Null(Numbers.WritingOf(["22.02.2027 and 02/22/2027"]).IsDayFirst);
    }

    [Fact]
    public void AHeadingNamesTheCurrencyOnlyWhenItNamesOne()
    {
        Assert.Equal("EUR", Numbers.CurrencyIn("Unit price, EUR excl. VAT"));
        Assert.Null(Numbers.CurrencyIn("Prices in EUR or USD"));
        Assert.Null(Numbers.CurrencyIn("Unit price"));
    }

    [Theory]
    [InlineData("delivered within 10 days", "10", "days", 10)]
    [InlineData("delivered within 2 weeks", "2", "days", 14)]
    [InlineData("delivered within 10 working days", "10", "days", 14)]
    [InlineData("a warranty of 3 years", "3", "months", 36)]
    [InlineData("a warranty of 36 months", "36", "years", 3)]
    [InlineData("a reply within 48 hours", "48", "days", 2)]
    [InlineData("a warranty of 2 years", "2", "days", 730)]
    [InlineData("a notice period of 3 months", "3", "days", 91.25)]
    [InlineData("a warranty of 12 months", "12", "days", 365)]
    [InlineData("a warranty of 1 year", "1", "days", 365)]
    [InlineData("delivered within 10 working days", "10", "working days", 10)]
    [InlineData("delivered within 14 days", "14", "working days", 10)]
    [InlineData("delivered within 2 weeks", "2", "business days", 10)]
    [InlineData("a penalty of 5 per cent", "5", "%", 5)]
    [InlineData("a penalty of 5 percent", "5", "%", 5)]
    [InlineData("a two-year warranty", "two", "months", 24)]
    [InlineData("32 GB memory", "32", "GB", 32)]
    [InlineData("16GB of memory", "16", "gb", 16)]
    [InlineData("uptime of 99.9 %", "99.9", "%", 99.9)]
    [InlineData("12 seats", "12", "", 12)]
    public void ANumberIsTakenInTheUnitOfTheRequirement(string text, string written, string unit, double value)
    {
        var number = Numbers.Find(text, written)!;
        Assert.Equal((decimal)value, Numbers.InUnit(text, number, number.Readings[0], unit)!.Value);
    }

    [Theory]
    [InlineData("32 GB memory", "32", "days")]
    [InlineData("10 days", "10", "GB")]
    [InlineData("a fee of 10", "10", "days")]
    [InlineData("10% of the value", "10", "days")]
    [InlineData("a reply within 8 business hours", "8", "hours")]
    [InlineData("a reply within 8 hours", "8", "working hours")]
    public void ANumberInAnotherUnitThatDoesNotConvertProvesNothing(string text, string written, string unit)
    {
        var number = Numbers.Find(text, written)!;
        Assert.Null(Numbers.InUnit(text, number, number.Readings[0], unit));
    }

    [Fact]
    public void AConversionShowsItsArithmetic()
    {
        var text = "within 10 working days";
        var number = Numbers.Find(text, "10")!;
        var sum = Numbers.InUnit(text, number, 10m, "days")!.Sum;
        Assert.Contains("7", sum, StringComparison.Ordinal);
        Assert.Contains("5", sum, StringComparison.Ordinal);
        Assert.Contains("14", sum, StringComparison.Ordinal);
        Assert.Equal("", Numbers.InUnit("within 10 days", Numbers.Find("within 10 days", "10")!, 10m, "days")!.Sum);
    }

    [Theory]
    [InlineData("a warranty of 2 years", "year")]
    [InlineData("a warranty of 24 months", "month")]
    [InlineData("within 5 working days", "working day")]
    [InlineData("32 GB memory", "gb")]
    [InlineData("40 laptops", "")]
    public void WithoutAUnitInTheRequirementTheNumberKeepsTheUnitThatTheOfferGivesIt(string text, string unit) =>
        Assert.Equal(unit, Numbers.InUnit(text, Numbers.In(text)[0], 1m, "")!.Unit);

    [Theory]
    [InlineData("1200", 1200)]
    [InlineData(" 40 ", 40)]
    [InlineData("1 200", 1200)]
    [InlineData("1,200", null)]
    [InlineData("1.200", null)]
    [InlineData("36 months", null)]
    [InlineData("2 years", null)]
    [InlineData("2.5", null)]
    [InlineData("0", null)]
    [InlineData("", null)]
    [InlineData("2000000", null)]
    public void ATypedQuantityIsReadExactlyOrNotAtAll(string typed, int? units) => Assert.Equal(units, Numbers.Whole(typed, Terms.MostQuantity));
}

public class PricesTests
{
    private static readonly Terms Laptops = new(Quantity: 40, Months: 36, Currency: "EUR");

    [Theory]
    [InlineData("Kestrel K14 laptop: EUR 1,089.00 per unit", Basis.Unit, Period.Once)]
    [InlineData("£1,152.00 each", Basis.Unit, Period.Once)]
    [InlineData("Unit price 1.049,00", Basis.Unit, Period.Once)]
    [InlineData("EUR 12.00 /pc", Basis.Unit, Period.Once)]
    [InlineData("Consultant: £975 per day", Basis.Unit, Period.Once)]
    [InlineData("Standard day rate £975", Basis.Unit, Period.Once)]
    [InlineData("Overage £140 per hour", Basis.Unit, Period.Once)]
    [InlineData("The portal licence is EUR 38.00 per device and is charged each year", Basis.Unit, Period.Year)]
    [InlineData("ServicePlus on-site support, per laptop per year | 40 | 59,00", Basis.Unit, Period.Year)]
    [InlineData("Support EUR 1,900 per year", Basis.Total, Period.Year)]
    [InlineData("an annual fee of EUR 1,900", Basis.Total, Period.Year)]
    [InlineData("EUR 1,900 p.a.", Basis.Total, Period.Year)]
    [InlineData("Hosting EUR 150 per month", Basis.Total, Period.Month)]
    [InlineData("EUR 9.50 per user per month", Basis.Unit, Period.Month)]
    [InlineData("EUR 450 quarterly", Basis.Total, Period.Quarter)]
    [InlineData("Cleaning EUR 310.00 per week", Basis.Total, Period.Week)]
    [InlineData("Three-year care plan for the whole fleet: EUR 3,600.00, paid once with the order", Basis.Total, Period.Once)]
    [InlineData("Delivery to your office in Tampere and unpacking: EUR 240.00", Basis.Total, Period.Once)]
    [InlineData("a discount of 5 per cent, EUR 500.00", Basis.Total, Period.Once)]
    [InlineData("EUR 9.50 per user per month, billed annually", Basis.Unit, Period.Month)]
    [InlineData("EUR 114.00 per user, billed annually", Basis.Unit, Period.Year)]
    [InlineData("EUR 1,900 per year, payable monthly", Basis.Total, Period.Year)]
    [InlineData("Maintenance EUR 600 half-yearly", Basis.Total, Period.HalfYear)]
    [InlineData("Maintenance EUR 600 semi-annually", Basis.Total, Period.HalfYear)]
    [InlineData("Maintenance EUR 600 every six months", Basis.Total, Period.HalfYear)]
    [InlineData("Delivery EUR 240.00 per order", Basis.Total, Period.Once)]
    [InlineData("Set-up as per our agreement EUR 500", Basis.Total, Period.Once)]
    [InlineData("Carriage EUR 90 per shipment", Basis.Total, Period.Once)]
    [InlineData("EUR 500.00 is charged each calendar month", Basis.Total, Period.Month)]
    [InlineData("Support for a year: EUR 1,900.00, paid once", Basis.Total, Period.Once)]
    [InlineData("Set-up as per annex: EUR 500.00", Basis.Total, Period.Once)]
    [InlineData("EUR 120.00 per month, payable yearly in advance", Basis.Total, Period.Month)]
    [InlineData("EUR 500.00 twice a year", Basis.Total, Period.HalfYear)]
    public void TheWordsSayWhetherAnAmountIsForOneUnitAndHowOftenItIsPaid(string words, Basis basis, Period period)
    {
        var reading = Prices.Read(words);
        Assert.Equal((basis, period), (reading.Basis, reading.Period));
    }

    [Theory]
    [InlineData("Cleaning EUR 310 bi-weekly")]
    [InlineData("Licence EUR 80 bi-monthly")]
    [InlineData("Service EUR 900 every two years")]
    [InlineData("EUR 310 per month or EUR 3,400 per year")]
    [InlineData("EUR 310 monthly, EUR 900 quarterly")]
    [InlineData("EUR 40 per pallet")]
    public void APeriodOrAPerThatTheCodeDoesNotKnowIsRefusedAndNotGuessed(string words) => Assert.NotNull(Prices.Read(words).Why);

    [Fact]
    public void APerBeforeANounOfTheRequirementIsAPriceForOneUnit()
    {
        Assert.NotNull(Prices.Read("EUR 40 per pallet").Why);
        var reading = Prices.Read("EUR 40 per pallet", "", "Total cost of 200 pallets");
        Assert.Equal((Basis.Unit, null), (reading.Basis, reading.Why));
    }

    [Theory]
    [InlineData("Our prices don't include VAT", Vat.Excluded)]
    [InlineData("Our prices don\u2019t include VAT", Vat.Excluded)]
    [InlineData("Not inclusive of VAT", Vat.Excluded)]
    [InlineData("Prices do not include VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00, not including VAT", Vat.Excluded)]
    [InlineData("The price does not include any applicable VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 exclusive of VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 VAT excl.", Vat.Excluded)]
    [InlineData("EUR 1,089.00, subject to VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 excl. 24% VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 plus 20% VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 + 20% VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 ex-VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00, VAT exclusive", Vat.Excluded)]
    [InlineData("EUR 1,240.00 incl. VAT (24%)", Vat.Included)]
    [InlineData("EUR 1,240.00 VAT inclusive", Vat.Included)]
    [InlineData("All prices are in euros and exclude VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 excl. VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 ex VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 + VAT", Vat.Excluded)]
    [InlineData("EUR 1,089.00 plus VAT", Vat.Excluded)]
    [InlineData("prices are net of VAT", Vat.Excluded)]
    [InlineData("VAT is not included", Vat.Excluded)]
    [InlineData("VAT will be added", Vat.Excluded)]
    [InlineData("excluding value added tax", Vat.Excluded)]
    [InlineData("Our prices include VAT at 20%", Vat.Included)]
    [InlineData("£1,152.00 incl. VAT", Vat.Included)]
    [InlineData("£1,152.00 inc VAT", Vat.Included)]
    [InlineData("VAT included", Vat.Included)]
    [InlineData("£1,152.00 each", Vat.NotStated)]
    [InlineData("Prices are shown both including VAT and excluding VAT", Vat.NotStated)]
    public void TheWordsSayWhetherVatIsInAnAmount(string words, Vat vat) => Assert.Equal(vat, Prices.Read(words).Vat);

    [Theory]
    [InlineData("Our prices include VAT at 20%", 20.0)]
    [InlineData("including VAT 25.5%", 25.5)]
    [InlineData("incl. 24 % VAT", 24.0)]
    [InlineData("prices include VAT (25,5 %)", 25.5)]
    [InlineData("EUR 1,240.00 incl. VAT (24%)", 24.0)]
    [InlineData("incl. VAT: 24%", 24.0)]
    [InlineData("including VAT at the rate of 24 %", 24.0)]
    [InlineData("including VAT, 24%", 24.0)]
    [InlineData("prices include VAT", null)]
    public void ARateOfVatIsReadOnlyWhereTheWordsNameIt(string words, double? rate) => Assert.Equal((decimal?)rate, Prices.Read(words).VatPercent);

    [Fact]
    public void ARateThatStandsBesideVatAndCannotBeReadIsNeverReplacedByTheBuyers()
    {
        Assert.NotNull(Prices.Read("prices include VAT (see the standard % for your country)").Why);
        Assert.NotNull(Prices.Read("incl. VAT at 240%").Why);
        Assert.Null(Prices.Read("prices include VAT").Why);
        Assert.Null(Prices.Read("a 5% discount, prices exclude VAT").Why);
    }

    [Fact]
    public void WhatTheAmountsOwnWordsSayCountsBeforeTheSecondQuote()
    {
        var reading = Prices.Read("Set-up, EUR 500.00 incl. VAT at 24%", "All prices exclude VAT. Unit price per year.");
        Assert.Equal((Vat.Included, 24m, Basis.Unit, Period.Year), (reading.Vat, reading.VatPercent, reading.Basis, reading.Period));

        var beside = Prices.Read("Laptop | 40 | 1.049,00", "Unit price, EUR excl. VAT");
        Assert.Equal((Vat.Excluded, Basis.Unit, Period.Once), (beside.Vat, beside.Basis, beside.Period));

        // "In total" and "paid once" in the amount's own words hold against a heading that says otherwise
        var own = Prices.Read("Care plan, EUR 3,600.00 in total, paid once", "Unit prices per year, EUR");
        Assert.Equal((Basis.Total, Period.Once), (own.Basis, own.Period));
    }

    [Fact]
    public void APricePerUnitIsMultipliedByTheQuantity()
    {
        var (cost, sum) = Prices.Cost(new PriceLine(1089.00m, "EUR", Basis.Unit, Period.Once, Vat.Excluded, null), Laptops);
        Assert.Equal(43_560.00m, cost);
        Assert.Contains("40", sum, StringComparison.Ordinal);
        Assert.Contains("43,560.00 EUR", sum, StringComparison.Ordinal);
    }

    [Fact]
    public void AYearlyPricePerUnitIsMultipliedByTheQuantityAndTheYearsOfTheTerm()
    {
        Assert.Equal(4_560.00m, Prices.Cost(new PriceLine(38.00m, "EUR", Basis.Unit, Period.Year, Vat.Excluded, null), Laptops).Cost);
        Assert.Equal(950.00m, Prices.Cost(new PriceLine(38.00m, "EUR", Basis.Total, Period.Year, Vat.Excluded, null), Laptops with { Months = 300 }).Cost);
        Assert.Equal(95.00m, Prices.Cost(new PriceLine(38.00m, "EUR", Basis.Total, Period.Year, Vat.Excluded, null), Laptops with { Months = 30 }).Cost);
        Assert.Equal(5_400.00m, Prices.Cost(new PriceLine(150.00m, "EUR", Basis.Total, Period.Month, Vat.Excluded, null), Laptops).Cost);
        Assert.Equal(5_400.00m, Prices.Cost(new PriceLine(450.00m, "EUR", Basis.Total, Period.Quarter, Vat.Excluded, null), Laptops).Cost);
        Assert.Equal(48_360.00m, Prices.Cost(new PriceLine(310.00m, "EUR", Basis.Total, Period.Week, Vat.Excluded, null), Laptops).Cost);
        Assert.Equal(3_600.00m, Prices.Cost(new PriceLine(600.00m, "EUR", Basis.Total, Period.HalfYear, Vat.Excluded, null), Laptops).Cost);
    }

    [Fact]
    public void TheStepsShownGiveTheResultShown()
    {
        // A price for one unit with three decimals is shown with all of them, and 14 months as 14 ÷ 12 years, not as 1.17
        var (cost, sum) = Prices.Cost(new PriceLine(1.659m, "EUR", Basis.Unit, Period.Once, Vat.Excluded, null), Laptops);
        Assert.Equal(66.36m, cost);
        Assert.StartsWith("1.659 EUR × 40 units", sum, StringComparison.Ordinal);

        var (yearly, shown) = Prices.Cost(new PriceLine(1200.00m, "EUR", Basis.Total, Period.Year, Vat.Excluded, null), Laptops with { Months = 14 });
        Assert.Equal(1400.00m, yearly);
        Assert.Contains("× 14 ÷ 12 years", shown, StringComparison.Ordinal);
        Assert.Contains("× 3 years", Prices.Cost(new PriceLine(1200.00m, "EUR", Basis.Total, Period.Year, Vat.Excluded, null), Laptops).Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowsOwnQuantityIsUsedInPlaceOfTheBuyersAndShown()
    {
        var (cost, sum) = Prices.Cost(new PriceLine(149.00m, "EUR", Basis.Unit, Period.Once, Vat.Excluded, null, RowQuantity: 10m), Laptops);
        Assert.Equal(1_490.00m, cost);
        Assert.Contains("× 10 (the row's own quantity)", sum, StringComparison.Ordinal);
    }

    [Fact]
    public void VatIsTakenOffAtTheOffersRateAndTheAmountConvertedByTheTableWithEveryStepShown()
    {
        // 1,152.00 x 40 = 46,080.00; / 1.20 = 38,400.00; / 0.85 = 45,176.47
        var (cost, sum) = Prices.Cost(new PriceLine(1152.00m, "GBP", Basis.Unit, Period.Once, Vat.Included, 20m), Laptops);
        Assert.Equal(45_176.47m, cost);
        Assert.Contains("1.2", sum, StringComparison.Ordinal);
        Assert.Contains("0.8500", sum, StringComparison.Ordinal);

        // The rates are example figures, and every converted amount says so
        Assert.Contains(Rates.Named, sum, StringComparison.Ordinal);
        Assert.StartsWith("example rates", Rates.Named, StringComparison.Ordinal); // wording: the page must not pass invented rates off as a bank's
    }

    [Fact]
    public void VatAtAnUnnamedRateIsTakenOffAtTheBuyersRateOrNotAtAll()
    {
        var line = new PriceLine(1240.00m, "EUR", Basis.Total, Period.Once, Vat.Included, null);
        Assert.Null(Prices.Cost(line, Laptops).Cost);
        Assert.Equal(1000.00m, Prices.Cost(line, Laptops with { VatPercent = 24m }).Cost);

        // The offer's own rate counts before the buyer's
        Assert.Equal(1000.00m, Prices.Cost(line with { Amount = 1200.00m, VatPercent = 20m }, Laptops with { VatPercent = 24m }).Cost);
    }

    [Fact]
    public void ACurrencyWithoutARateIsNotConverted()
    {
        Assert.Null(Prices.Cost(new PriceLine(100m, "XYZ", Basis.Total, Period.Once, Vat.Excluded, null), Laptops).Cost);
        Assert.Equal(108.00m, Prices.Cost(new PriceLine(100m, "EUR", Basis.Total, Period.Once, Vat.Excluded, null), Laptops with { Currency = "USD" }).Cost);

        // Pounds to dollars go through the euro: 100 / 0.85 x 1.08
        Assert.Equal(127.06m, Rates.Convert(100m, "GBP", "USD"));
    }

    [Fact]
    public void HalfACentIsRoundedUpAwayFromZero()
    {
        Assert.Equal(0.13m, Rates.Round(0.125m));
        Assert.Equal(-0.13m, Rates.Round(-0.125m));
        Assert.Equal(2.35m, Rates.Round(2.345m));
    }
}

public class MoneyTests
{
    [Theory]
    [InlineData("12.50", "12.50")]
    [InlineData("12,50", "12.50")]
    [InlineData("1 234,50", "1234.50")]
    [InlineData("1,234.50", "1234.50")]
    [InlineData("1.234,50", "1234.50")]
    [InlineData("1.234", "1234")]
    [InlineData("1,234", "1234")]
    [InlineData("1.234.567", "1234567")]
    [InlineData("€ 12,5", "12.5")]
    [InlineData("12.50 EUR", "12.50")]
    [InlineData("-3,00", "-3.00")]
    [InlineData("3,00-", "-3.00")]
    [InlineData("(3.00)", "-3.00")]
    [InlineData("412", "412")]
    [InlineData(".50", "0.50")]
    [InlineData("12.", "12")]
    [InlineData("12:50", "12.50")]
    [InlineData("125,-", "125")]
    [InlineData("125:-", "125")]
    [InlineData("125.-", "125")]
    [InlineData("125,–", "125")]
    [InlineData("1 250,--", "1250")]
    [InlineData("-125,-", "-125")]
    [InlineData("125,00 kr.", "125.00")]
    [InlineData("kr 152,00", "152.00")]
    [InlineData("€ -5,00", "-5.00")]
    [InlineData("SEK -200.00", "-200.00")]
    [InlineData("3,00- EUR", "-3.00")]
    [InlineData("−3,00", "-3.00")]
    [InlineData("1'234.50", "1234.50")]
    [InlineData("1\u00A0234,50", "1234.50")]
    public void An_amount_is_read_as_a_receipt_prints_it(string printed, string expected) =>
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Money.Parse(printed));

    [Theory]
    [InlineData("")]
    [InlineData("free")]
    [InlineData("12.3456")]
    [InlineData("1.23.45")]
    [InlineData("12,34,56")]
    [InlineData("7350571234567890")]
    [InlineData(",")]
    [InlineData("2 x 12.50")]
    [InlineData("2 x 500 g")]
    [InlineData("1O.50")]
    [InlineData("12 kr 50")]
    [InlineData("12.50 3")]
    [InlineData("12:5")]
    [InlineData("1:234:50")]
    [InlineData("0,455")]
    [InlineData("01,234")]
    [InlineData("12 34")]
    [InlineData("--5")]
    [InlineData("5--")]
    [InlineData("12,50*")]
    [InlineData("twelve")]
    public void What_is_not_one_amount_is_not_guessed_at(string printed) => Assert.Null(Money.Parse(printed));

    [Theory]
    [InlineData("0,455", "0.455")]
    [InlineData("40,52 l", "40.52")]
    [InlineData("2", "2")]
    [InlineData("1 062.50", "1062.5")]
    [InlineData("1.8990", "1.899")]
    [InlineData("1899", "1899")]
    [InlineData("1.234.567", "1234567")]
    [InlineData("2 x 500 g", "")]
    [InlineData("1,899", "1.899 1899")]
    [InlineData("1.234", "1.234 1234")]
    [InlineData("12.000", "12 12000")]
    public void A_quantity_or_a_unit_price_may_have_thousandths_and_one_that_can_be_two_numbers_comes_back_as_both(string printed, string expected) =>
        Assert.Equal(expected, string.Join(' ', Money.Readings(printed).Select(Money.Bare)));

    [Theory]
    [InlineData("1.899")]
    [InlineData("1899")]
    [InlineData("0.455")]
    [InlineData("1234.5")]
    public void A_reading_can_be_written_so_that_it_is_read_in_one_way_only(string reading)
    {
        var number = decimal.Parse(reading, CultureInfo.InvariantCulture);
        Assert.Equal([number], Money.Readings(Money.Certain(number)));
    }

    [Fact]
    public void An_amount_has_no_thousandths_and_a_rate_no_thousands()
    {
        Assert.Equal(1234m, Money.Parse("1.234"));
        Assert.Equal(1234m, Money.Parse("1,234"));
        Assert.Equal(25.5m, Money.ParseRate("25,5 %"));
        Assert.Equal(0.255m, Money.ParseRate("0.255"));
        Assert.Null(Money.ParseRate("1.234,5"));
        Assert.Equal("1.899", Money.Price(1.899m));
        Assert.Equal("12.50", Money.Price(12.5m));
    }

    [Theory]
    [InlineData("0.125", "0.13")]
    [InlineData("0.135", "0.14")]
    [InlineData("-0.125", "-0.13")]
    [InlineData("2.345", "2.35")]
    [InlineData("0.124", "0.12")]
    public void Rounding_is_half_up_and_never_to_even(string amount, string expected) =>
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Money.Round(decimal.Parse(amount, CultureInfo.InvariantCulture)));

    [Fact]
    public void A_currency_without_cents_rounds_to_whole_coins()
    {
        Assert.Equal(3m, Money.Round(2.5m, "JPY"));
        Assert.Equal("1235", Money.Plain(1234.5m, "JPY"));
        Assert.Equal(1m, Money.Unit("JPY"));
    }

    [Fact]
    public void Amounts_are_written_the_same_under_any_culture()
    {
        var before = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fi-FI");
            Assert.Equal("1234.50", Money.Plain(1234.5m));
            Assert.Equal("1\u202F234.50", Money.Show(1234.5m));
            Assert.Equal("-12.00", Money.Show(-12m));
            Assert.Equal("25.5", Money.Bare(25.5m));
            Assert.Equal(1234.5m, Money.Parse("1 234,50"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}

public class RatesTests
{
    [Fact]
    public void An_amount_is_divided_by_the_rate_and_rounded_half_up()
    {
        // 1.40 SEK at 11.2 is exactly 0.125 EUR, which half to even would make 0.12
        Assert.Equal(0.13m, Rates.ToEuro(1.40m, "SEK"));
        Assert.Equal(212.50m, Rates.ToEuro(2380m, "SEK"));
        Assert.Equal(36.79m, Rates.ToEuro(412m, "SEK"));
        Assert.Equal(12.34m, Rates.ToEuro(12.34m, "EUR"));
    }

    [Fact]
    public void A_currency_without_a_rate_is_not_converted()
    {
        Assert.Null(Rates.ToEuro(10m, "XXX"));
        Assert.Null(Rates.ToEuro(10m, ""));
    }

    [Fact]
    public void Every_rate_is_positive_and_the_euro_is_one()
    {
        Assert.Equal(1m, Rates.PerEuro[Rates.ReportCurrency]);
        Assert.All(Rates.PerEuro.Values, rate => Assert.True(rate > 0));
    }
}

public class AuditTests
{
    [Fact]
    public void Receipts_that_add_up_have_no_findings()
    {
        Assert.Empty(Some.Audit(Some.Cafe));
        Assert.Empty(Some.Audit(Some.Invoice));
    }

    [Fact]
    public void A_line_that_does_not_multiply_is_marked_on_its_amount_with_both_numbers()
    {
        var cafe = Some.Cafe;
        var read = cafe with { Lines = [cafe.Lines[0] with { Amount = "94.00" }, cafe.Lines[1]], Total = "162.00", Vat = [new ReadVat("12", "144.64", "17.36")] };
        var finding = Assert.Single(Some.Audit(read), f => f.Rule == "line");
        Assert.Equal(Keys.LineAmount(0), finding.Key);
        Assert.Equal("84.00", finding.Computed);
        Assert.Equal("94.00", finding.Printed);
    }

    [Fact]
    public void A_weighed_line_may_be_one_coin_off_and_no_more()
    {
        var cafe = Some.Cafe;
        Reading With(string amount) => cafe with { IsGross = true, Vat = [], Lines = [new ReadLine("Cheese", "0,455", "12.90", amount, "", false)], Total = amount };
        // 0.455 × 12.90 is 5.8695
        Assert.Empty(Some.Audit(With("5.87")));
        Assert.Empty(Some.Audit(With("5.86")));
        Assert.Contains(Some.Audit(With("5.85")), f => f.Rule == "line");
    }

    private static Reading Fuel(string litres, string price, string amount) =>
        new("Tankstelle Nord", "DE811234567", "2026-12-15", "EUR", true, Categories.Fuel, [new ReadLine("Diesel", litres, price, amount, "", false)], "", [], amount);

    [Theory]
    [InlineData("40,52", "1,899", "76,95")]
    [InlineData("40,00", "1,659", "66,36")]
    [InlineData("40.52", "1.899", "76.95")]
    public void A_pump_price_with_three_decimals_multiplies(string litres, string price, string amount)
    {
        var read = Fuel(litres, price, amount);
        Assert.Empty(Some.Audit(read));
        Assert.Equal(decimal.Parse(price.Replace(',', '.'), CultureInfo.InvariantCulture), Some.Of(read).Figures().Lines[0].UnitPrice);
    }

    [Fact]
    public void A_price_that_can_be_two_numbers_is_asked_about_when_the_amount_does_not_settle_it_and_never_guessed()
    {
        // 40.52 × 1.899 is 76.95 and 40.52 × 1899 is 76 947.48: 80.00 is neither
        var read = Fuel("40,52", "1,899", "80,00");
        var asked = Assert.Single(Some.Audit(read));
        Assert.Equal((Keys.LineUnit(0), "unsure"), (asked.Key, asked.Rule));
        Assert.Equal(["1.899", "1899.00"], asked.Choices.Select(c => c.Label));
        Assert.Null(Some.Of(read).Figures().Lines[0].UnitPrice);

        var small = Assert.Single(Some.Audit(read, (Keys.LineUnit(0), asked.Choices[0].Value)));
        Assert.Equal(("line", "76.95", "80.00"), (small.Rule, small.Computed, small.Printed));
        var large = Assert.Single(Some.Audit(read, (Keys.LineUnit(0), asked.Choices[1].Value)));
        Assert.Equal(("line", "76947.48"), (large.Rule, large.Computed));
    }

    [Fact]
    public void A_quantity_and_a_price_that_can_each_be_two_numbers_are_settled_together_by_the_amount()
    {
        var line = Some.Of(Fuel("1,000", "2,500", "2,50")).Figures().Lines[0];
        Assert.Equal((1m, 2.5m), (line.Quantity, line.UnitPrice));
        Assert.Empty(line.Doubts);
        Assert.Empty(Some.Audit(Fuel("1,000", "2,500", "2,50")));

        // Without a price the quantity is used for nothing, so nobody is asked about it
        Assert.Empty(Some.Audit(Fuel("1,000", "", "2,50")));
    }

    [Fact]
    public void A_receipt_on_which_nothing_could_be_added_up_says_so_and_is_not_said_to_add_up()
    {
        var slip = Some.Cafe with { Lines = [], Vat = [] };
        var audited = Audit.Run(Some.Of(slip).Figures(), Some.Today);
        Assert.Empty(audited.Findings);
        Assert.Empty(audited.Ran);
        Assert.True(Report.Build([Some.Of(slip)], Some.Today, []).Receipts[0].IsBare);

        Assert.Equal([Audit.Lines, Audit.Sum, Audit.Vat, Audit.Total], Audit.Run(Some.Of(Some.Cafe).Figures(), Some.Today).Ran);
        Assert.Equal([Audit.Lines, Audit.Sum, Audit.Vat, Audit.Total], Audit.Run(Some.Of(Some.Invoice).Figures(), Some.Today).Ran);

        // Lines without quantities, and two VAT rows without a base: only the sum of the lines can be done
        var cafe = Some.Cafe;
        var thin = cafe with { Lines = [.. cafe.Lines.Select(l => l with { Quantity = "", UnitPrice = "" })], Vat = [new ReadVat("12", "", "10.00"), new ReadVat("25", "", "6.29")] };
        Assert.Equal([Audit.Sum], Audit.Run(Some.Of(thin).Figures(), Some.Today).Ran);
    }

    [Fact]
    public void Two_lines_with_the_same_fault_get_two_different_sentences()
    {
        var cafe = Some.Cafe;
        var found = Some.Audit(cafe with { Lines = [cafe.Lines[0] with { Amount = "" }, cafe.Lines[1] with { Amount = "" }] });
        // The page lists the sentences, and a report's row shows nothing else of a finding: wording, but two equal ones could not be told apart
        Assert.Equal(2, found.Where(f => f.Rule == "missing" && f.Key != Keys.Total).Select(f => f.Says).Distinct().Count());
    }

    [Fact]
    public void Lines_that_do_not_add_up_to_a_total_with_VAT_in_it_are_marked_on_the_total()
    {
        var finding = Assert.Single(Some.Audit(Some.Cafe with { Total = "152.01", Vat = [] }));
        Assert.Equal((Keys.Total, "sum", "152.00", "152.01"), (finding.Key, finding.Rule, finding.Computed, finding.Printed));
    }

    [Fact]
    public void Lines_before_VAT_add_up_to_the_subtotal_and_the_subtotal_with_VAT_to_the_total()
    {
        var wrongSubtotal = Some.Audit(Some.Invoice with { Subtotal = "78.50", Vat = [new ReadVat("25", "", "19.38")], Total = "97.88" });
        Assert.Contains(wrongSubtotal, f => f is { Key: Keys.Subtotal, Rule: "sum", Computed: "77.50", Printed: "78.50" });

        var wrongTotal = Assert.Single(Some.Audit(Some.Invoice with { Total = "98.66" }));
        Assert.Equal((Keys.Total, "total", "96.88", "98.66"), (wrongTotal.Key, wrongTotal.Rule, wrongTotal.Computed, wrongTotal.Printed));
    }

    [Fact]
    public void Without_a_subtotal_the_lines_and_the_VAT_add_up_to_the_total()
    {
        Assert.Empty(Some.Audit(Some.Invoice with { Subtotal = "" }));
        Assert.Contains(Some.Audit(Some.Invoice with { Subtotal = "", Total = "96.98" }), f => f is { Key: Keys.Total, Rule: "sum", Computed: "96.88" });
    }

    [Theory]
    [InlineData("19.38", false)]
    [InlineData("19.40", false)]
    [InlineData("19.36", false)]
    [InlineData("19.41", true)]
    [InlineData("19.35", true)]
    [InlineData("15.50", true)]
    public void VAT_is_the_rate_of_its_base_give_or_take_two_coins(string printed, bool isMarked)
    {
        // 25 % of 77.50 is 19.375, which is 19.38. The total moves with the printed VAT so that only the VAT row can be wrong
        var total = Money.Plain(77.50m + decimal.Parse(printed, CultureInfo.InvariantCulture));
        var found = Some.Audit(Some.Invoice with { Vat = [new ReadVat("25", "77.50", printed)], Total = total });

        if (isMarked)
        {
            var finding = Assert.Single(found);
            Assert.Equal((Keys.VatAmount(0), "vat", "19.38", printed), (finding.Key, finding.Rule, finding.Computed, finding.Printed));
        }
        else
        {
            Assert.Empty(found);
        }
    }

    [Fact]
    public void A_single_VAT_row_without_a_base_is_checked_against_the_total()
    {
        // 12 % in 152.00 is 16.29
        Assert.Empty(Some.Audit(Some.Cafe with { Vat = [new ReadVat("12", "", "16.29")] }));
        Assert.Contains(Some.Audit(Some.Cafe with { Vat = [new ReadVat("12", "", "18.24")] }), f => f is { Rule: "vat", Computed: "16.29", Printed: "18.24" });
    }

    [Fact]
    public void The_lines_at_a_rate_add_up_to_that_rows_base()
    {
        var found = Some.Audit(Some.Cafe with { Vat = [new ReadVat("12", "125.71", "16.29")] });
        Assert.Contains(found, f => f is { Rule: "vat", Computed: "135.71", Printed: "125.71" } && f.Key == Keys.VatBase(0));
    }

    [Fact]
    public void A_rate_no_country_has_and_a_line_rate_missing_from_the_table_are_marked()
    {
        Assert.Contains(Some.Audit(Some.Cafe with { Vat = [new ReadVat("62", "135.71", "16.29")] }), f => f.Rule == "rate" && f.Key == Keys.VatRate(0));

        var cafe = Some.Cafe;
        var odd = cafe with { Lines = [cafe.Lines[0] with { VatRate = "25" }, cafe.Lines[1]] };
        Assert.Contains(Some.Audit(odd), f => f.Rule == "rate" && f.Key == Keys.LineRate(0));
    }

    [Theory]
    [InlineData("2026-02-30")]
    [InlineData("31.12.2026")]
    [InlineData("")]
    [InlineData("2026-13-01")]
    public void A_date_that_is_no_day_of_the_calendar_is_marked(string date) =>
        Assert.Contains(Some.Audit(Some.Cafe with { Date = date }), f => f is { Key: Keys.Date, Rule: "date" });

    [Fact]
    public void A_date_that_has_not_come_or_is_before_2000_is_marked()
    {
        Assert.Empty(Some.Audit(Some.Cafe with { Date = Dates.Plain(Some.Today.AddDays(1)) }));
        Assert.Contains(Some.Audit(Some.Cafe with { Date = Dates.Plain(Some.Today.AddDays(2)) }), f => f.Rule == "date");
        Assert.Contains(Some.Audit(Some.Cafe with { Date = "1999-12-31" }), f => f.Rule == "date");
    }

    [Fact]
    public void A_total_an_amount_or_a_currency_that_cannot_be_read_is_reported_and_never_filled_in()
    {
        Assert.Contains(Some.Audit(Some.Cafe with { Total = "?" }), f => f is { Key: Keys.Total, Rule: "missing" });
        var cafe = Some.Cafe;
        Assert.Contains(Some.Audit(cafe with { Lines = [cafe.Lines[0] with { Amount = "" }, cafe.Lines[1]] }), f => f.Rule == "missing" && f.Key == Keys.LineAmount(0));
        Assert.Contains(Some.Audit(Some.Cafe with { Currency = "" }), f => f is { Key: Keys.Currency, Rule: "currency" });
        Assert.Contains(Some.Audit(Some.Cafe with { Currency = "XXX" }), f => f is { Key: Keys.Currency, Rule: "currency" });
        Assert.Null(Some.Of(Some.Cafe with { Total = "?" }).Figures().Total);
    }

    [Fact]
    public void A_persons_correction_clears_the_mark_and_leaves_what_was_read_as_it_was()
    {
        var read = Some.Cafe with { Total = "125.00" };
        Assert.Contains(Some.Audit(read), f => f.Key == Keys.Total);

        var receipt = Some.Of(read, (Keys.Total, "152,00"));
        Assert.Empty(Audit.Check(receipt.Figures(), Some.Today));
        Assert.Equal("125.00", receipt.Read.Total);
        Assert.Equal(152.00m, receipt.Figures().Total);
    }

    [Fact]
    public void Whether_prices_include_VAT_can_be_corrected_too()
    {
        var read = Some.Invoice with { IsGross = true };
        Assert.NotEmpty(Some.Audit(read));
        Assert.Empty(Some.Audit(read, (Keys.Gross, "no")));
    }

    [Theory]
    [InlineData("total", "12,50", true)]
    [InlineData("total", "twelve", false)]
    [InlineData("date", "2026-12-01", true)]
    [InlineData("date", "2026-02-30", false)]
    [InlineData("currency", "SEK", true)]
    [InlineData("currency", "XXX", false)]
    [InlineData("category", "Meals", true)]
    [InlineData("category", "Bribes", false)]
    [InlineData("gross", "no", true)]
    [InlineData("gross", "maybe", false)]
    [InlineData("line:1:amount", "68.00", true)]
    [InlineData("line:2:amount", "68.00", false)]
    [InlineData("line:0:qty", "0,455", true)]
    [InlineData("line:0:qty", "two", false)]
    [InlineData("line:0:unit", "1,899", true)]
    [InlineData("line:0:unit", "1.8990", true)]
    [InlineData("line:0:unit", "cheap", false)]
    [InlineData("total", "125,-", true)]
    [InlineData("total", "2 x 12.50", false)]
    [InlineData("line:0:text", "Champagne", false)]
    [InlineData("vat:0:rate", "25", true)]
    [InlineData("vat:0:rate", "250", false)]
    [InlineData("vat:1:amount", "1.00", false)]
    [InlineData("merchant", "Anybody", false)]
    public void A_correction_names_a_figure_of_the_receipt_and_gives_a_value_of_its_kind(string key, string value, bool isTaken) =>
        Assert.Equal(isTaken, Some.Of(Some.Cafe).WhyNotFix(key, value) == null);
}

public class PolicyTests
{
    private static Reading Meal(string total, string currency = "EUR", string date = "2026-12-15") =>
        new("Östra Kök", "SE556482019301", date, currency, true, Categories.Meals, [new ReadLine("Lunch", "1", total, total, "", false)], "", [], total);

    [Fact]
    public void A_receipt_at_its_categorys_limit_passes_and_one_cent_over_does_not()
    {
        Assert.Empty(Some.Policy(Meal("60.00")));
        var breach = Assert.Single(Some.Policy(Meal("60.01")));
        Assert.Equal(("limit", Keys.Total), (breach.Rule, breach.Key));
    }

    [Fact]
    public void The_limit_is_compared_in_euros_at_the_tables_rate()
    {
        // 672 SEK is 60.00 EUR at 11.2
        Assert.Empty(Some.Policy(Meal("672.00", "SEK")));
        Assert.Contains(Some.Policy(Meal("673.00", "SEK")), b => b.Rule == "limit");
        Assert.Empty(Some.Policy(Meal("673.00", "SEK") with { Category = Categories.Lodging }));
    }

    [Fact]
    public void A_receipt_is_old_from_the_91st_day()
    {
        Assert.Empty(Some.Policy(Meal("10.00", date: Dates.Plain(Some.Today.AddDays(-90)))));
        // 91 days before the 23rd is a Wednesday, so the weekend rule does not apply
        var breach = Assert.Single(Some.Policy(Meal("10.00", date: Dates.Plain(Some.Today.AddDays(-91)))));
        Assert.Equal(("old", Keys.Date), (breach.Rule, breach.Key));
    }

    [Fact]
    public void Alcohol_is_found_by_a_models_word_or_by_the_lists_and_neither_takes_the_other_away()
    {
        var meal = Meal("30.00");
        Reading With(string text, bool isAlcohol) => meal with { Lines = [new ReadLine("Lunch", "1", "20.00", "20.00", "", false), new ReadLine(text, "1", "10.00", "10.00", "", isAlcohol)] };

        Assert.Contains(Some.Policy(With("House WINE, glass", false)), b => b.Rule == "alcohol" && b.Key == Keys.LineAmount(1));
        Assert.Contains(Some.Policy(With("Digestif", true)), b => b.Rule == "alcohol");
        Assert.DoesNotContain(Some.Policy(With("Ginger lemonade", false)), b => b.Rule == "alcohol");
        Assert.DoesNotContain(Some.Policy(With("Winegum", false)), b => b.Rule == "alcohol");
    }

    [Theory]
    [InlineData("Stor stark öl", "SEK", true)]
    [InlineData("Starköl 50 cl", "SEK", true)]
    [InlineData("Olivenöl 0,5 l", "EUR", false)]
    [InlineData("Öl nativ", "EUR", false)]
    [InlineData("ALE -20 %", "EUR", false)]
    [InlineData("Ginger ale", "EUR", false)]
    [InlineData("White wine vinegar", "EUR", false)]
    [InlineData("Punaviini 12 cl", "EUR", true)]
    [InlineData("Rödvin, glas", "SEK", true)]
    [InlineData("Weißwein 0,2", "EUR", true)]
    [InlineData("Weissbier", "EUR", true)]
    [InlineData("Schwein, Kraut", "EUR", false)]
    [InlineData("Lager 0,5", "EUR", true)]
    public void The_word_list_knows_a_word_by_its_ending_and_by_the_receipts_currency(string text, string currency, bool isAlcohol) =>
        Assert.Equal(isAlcohol, Policy.IsAlcohol(new Line(text, null, null, null, null, false), currency));

    [Fact]
    public void Weekend_spending_is_asked_about_except_for_travel()
    {
        Assert.Contains(Some.Policy(Meal("10.00", date: "2026-12-19")), b => b.Rule == "weekend");
        Assert.Contains(Some.Policy(Meal("10.00", date: "2026-12-20")), b => b.Rule == "weekend");
        Assert.DoesNotContain(Some.Policy(Meal("10.00", date: "2026-12-18")), b => b.Rule == "weekend");
        Assert.DoesNotContain(Some.Policy(Meal("10.00", date: "2026-12-19") with { Category = Categories.Lodging }), b => b.Rule == "weekend");
    }

    [Fact]
    public void A_large_receipt_must_show_the_sellers_VAT_number()
    {
        var hotel = Meal("150.00") with { Category = Categories.Lodging, VatNumber = "" };
        Assert.Contains(Some.Policy(hotel), b => b.Rule == "vat-number");
        Assert.Empty(Some.Policy(hotel with { VatNumber = "SE559012345601" }));
        Assert.Empty(Some.Policy(Meal("149.99") with { Category = Categories.Lodging, VatNumber = "" }));
    }

    [Fact]
    public void The_same_merchant_date_and_total_is_a_duplicate_in_this_report_or_an_earlier_one()
    {
        var print = Policy.Print(Some.Of(Meal("10.00")).Figures())!;
        Assert.Equal(print, Policy.Print(Some.Of(Meal("10,00") with { Merchant = "  ÖSTRA  kök. " }).Figures()));

        Assert.Empty(Some.Policy(Meal("10.00")));
        Assert.Contains(Some.Policy(Meal("10.00"), new Earlier(print, false)), b => b.Rule == "duplicate");
        Assert.Contains(Some.Policy(Meal("10.00"), new Earlier(print, true)), b => b.Rule == "duplicate");
        Assert.NotEqual(Assert.Single(Some.Policy(Meal("10.00"), new Earlier(print, false))).Says, Assert.Single(Some.Policy(Meal("10.00"), new Earlier(print, true))).Says);

        Assert.Empty(Some.Policy(Meal("10.01"), new Earlier(print, false)));
        Assert.Empty(Some.Policy(Meal("10.00", date: "2026-12-16"), new Earlier(print, false)));
        Assert.Empty(Some.Policy(Meal("10.00", "USD"), new Earlier(print, false)));
        Assert.Empty(Some.Policy(Meal("10.00") with { Merchant = "Västra Kök" }, new Earlier(print, false)));
    }

    [Fact]
    public void Receipts_that_could_not_be_read_are_not_duplicates_of_each_other()
    {
        Assert.Null(Policy.Print(Some.Of(Meal("?")).Figures()));
        Assert.Null(Policy.Print(Some.Of(Meal("10.00") with { Merchant = " " }).Figures()));
        Assert.Null(Policy.Print(Some.Of(Meal("10.00", date: "")).Figures()));
    }

    [Fact]
    public void Every_category_has_a_limit()
    {
        // A remixer who adds a category without a limit would get receipts that no limit rule ever looks at
        Assert.All(Categories.All, category => Assert.True(Policy.Limits.ContainsKey(category)));
    }
}

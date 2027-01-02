public class ReportTests
{
    private static readonly Summary Sample = Report.Build(Samples.Trip(Some.Today), Some.Today, []);

    private static string Rules(int receipt) => string.Join(",", Sample.Receipts[receipt].Findings.Select(f => $"{f.Rule}@{f.Key}").Concat(Sample.Receipts[receipt].Breaches.Select(b => b.Rule)));

    [Fact]
    public void The_sample_trip_has_exactly_the_marks_it_was_written_to_have()
    {
        Assert.Equal("", Rules(0));
        Assert.Equal("", Rules(1));
        Assert.Equal("limit,alcohol", Rules(2));
        Assert.Equal("line@line:0:amount", Rules(3));
        Assert.Equal("", Rules(4));
        Assert.Equal("duplicate", Rules(5));
    }

    [Fact]
    public void The_sample_trip_is_a_recent_working_week_whatever_today_is()
    {
        for (var day = 0; day < 400; day++)
        {
            var today = Some.Today.AddDays(day);
            var monday = Samples.Monday(today);
            Assert.Equal(DayOfWeek.Monday, monday.DayOfWeek);
            Assert.InRange(today.DayNumber - monday.DayNumber, 7, 13);
            Assert.Equal(4, Report.Build(Samples.Trip(today), today, []).Flags);
        }
    }

    [Fact]
    public void Each_receipt_is_converted_once_and_the_categories_add_up_to_the_total()
    {
        Assert.Equal(599.92m, Sample.Total);
        Assert.Equal(Sample.Total, Sample.Receipts.Sum(r => r.InEuros!.Value));
        Assert.Equal(Sample.Total, Sample.ByCategory.Sum(c => c.InEuros));
        Assert.Equal([Categories.Meals, Categories.Lodging, Categories.Transport], Sample.ByCategory.Select(c => c.Category));
        Assert.Equal(88.84m, Sample.ByCategory[0].InEuros);
        Assert.Equal(3, Sample.ByCategory[2].Count);
        Assert.Equal(0, Sample.Unconverted);
    }

    [Fact]
    public void VAT_is_totalled_for_each_rate_in_euros()
    {
        Assert.Equal([0m, 6m, 12m, 25m], Sample.ByRate.Select(r => r.Rate));
        // 23.32 SEK is 2.08 EUR, twice
        Assert.Equal(4.16m, Sample.ByRate[1].VatInEuros);
        // 255.00, 60.86 and 21.11 SEK, each converted and then added: 22.77 + 5.43 + 1.88
        Assert.Equal(30.08m, Sample.ByRate[2].VatInEuros);
        Assert.Equal(16.43m, Sample.ByRate[3].BaseInEuros);
        Assert.All(Sample.ByRate, rate => Assert.Equal(0, rate.WithoutBase));
        Assert.Equal(0m, Sample.VatWithoutRate);
    }

    [Fact]
    public void A_base_that_is_not_printed_is_not_shown_as_zero_and_VAT_without_a_rate_is_counted_apart()
    {
        // Two rates and no printed base: nothing says what each rate is taken from
        var dinner = Some.Cafe with { Currency = "EUR", Vat = [new ReadVat("12", "", "10.00"), new ReadVat("25", "", "6.29")] };
        var summary = Report.Build([Some.Of(dinner)], Some.Today, []);
        Assert.All(summary.ByRate, rate => Assert.Null(rate.BaseInEuros));
        Assert.All(summary.ByRate, rate => Assert.Equal(1, rate.WithoutBase));
        Assert.Equal(16.29m, summary.ByRate.Sum(r => r.VatInEuros));

        // One of the rates has a base somewhere else: the known base is shown, and the row without one is counted
        var both = Report.Build([Some.Of(dinner), Some.Of(Some.Invoice) with { Id = "b" }], Some.Today, []);
        var quarter = Assert.Single(both.ByRate, r => r.Rate == 25m);
        Assert.Equal(77.50m, quarter.BaseInEuros);
        Assert.Equal((1, 25.67m), (quarter.WithoutBase, quarter.VatInEuros));

        var unrated = Report.Build([Some.Of(Some.Cafe with { Currency = "EUR", Vat = [new ReadVat("?", "", "16.29")] })], Some.Today, []);
        Assert.Empty(unrated.ByRate);
        Assert.Equal(16.29m, unrated.VatWithoutRate);
    }

    [Fact]
    public void A_correction_is_told_with_what_was_read_in_numbers_that_code_wrote()
    {
        var receipt = Some.Of(Some.Cafe, (Keys.Total, "158,00 kr"), (Keys.LineAmount(1), "74.00"), (Keys.Gross, "no"), (Keys.Date, "2026-12-16"));
        Assert.Equal(
            ["Date: 2026-12-15 > 2026-12-16", "Prices: with VAT > before VAT", "Line 2 amount: 68.00 > 74.00", "Total: 152.00 > 158.00"],
            receipt.Corrections().Select(c => $"{c.Name}: {c.Read} > {c.Now}"));
        Assert.Empty(Some.Of(Some.Cafe).Corrections());

        // What a model copied and could not be read as a number is not passed on as text
        var odd = Some.Of(Some.Cafe with { Total = "f*** you" }, (Keys.Total, "152.00"));
        Assert.Equal("not read", Assert.Single(odd.Corrections()).Read);

        var rows = Cells(Report.Csv(Report.Build([receipt], Some.Today, [])));
        Assert.Contains("Total: read 152.00, corrected to 158.00", rows[1][Report.CsvColumns.ToList().IndexOf("Corrections")], StringComparison.Ordinal);
    }

    [Fact]
    public void A_receipt_without_a_total_or_a_rate_is_left_out_of_every_sum_and_counted()
    {
        var receipts = new[] { Some.Of(Some.Invoice), Some.Of(Some.Cafe with { Total = "" }) with { Id = "b" }, Some.Of(Some.Cafe with { Currency = "XXX" }) with { Id = "c" } };
        var summary = Report.Build(receipts, Some.Today, []);
        Assert.Equal(96.88m, summary.Total);
        Assert.Equal(2, summary.Unconverted);
        Assert.Equal(1, Assert.Single(summary.ByCategory).Count);
    }

    [Fact]
    public void Only_the_later_of_two_same_receipts_is_the_duplicate_and_an_earlier_reports_receipt_makes_the_first_one_too()
    {
        var twice = new[] { Some.Of(Some.Cafe), Some.Of(Some.Cafe) with { Id = "b" } };
        var alone = Report.Build(twice, Some.Today, []);
        Assert.Empty(alone.Receipts[0].Breaches);
        Assert.Contains(alone.Receipts[1].Breaches, b => b.Rule == "duplicate");

        var after = Report.Build(twice, Some.Today, [Policy.Print(Some.Of(Some.Cafe).Figures())!]);
        Assert.Contains(after.Receipts[0].Breaches, b => b.Rule == "duplicate");
    }

    [Fact]
    public void A_report_that_changes_no_longer_has_the_fingerprint_that_was_approved()
    {
        var approved = Report.Digest([Some.Of(Some.Cafe), Some.Of(Some.Invoice)]);
        Assert.Equal(approved, Report.Digest([Some.Of(Some.Cafe), Some.Of(Some.Invoice)]));
        // A correction is shown to the approver as one, so it is another report even when the number is the same
        Assert.NotEqual(approved, Report.Digest([Some.Of(Some.Cafe, (Keys.Total, "152,00")), Some.Of(Some.Invoice)]));
        Assert.NotEqual(approved, Report.Digest([Some.Of(Some.Cafe, (Keys.Total, "152.01")), Some.Of(Some.Invoice)]));
        Assert.NotEqual(approved, Report.Digest([Some.Of(Some.Cafe, (Keys.Category, Categories.Other)), Some.Of(Some.Invoice)]));
        Assert.NotEqual(approved, Report.Digest([Some.Of(Some.Cafe)]));
        Assert.NotEqual(approved, Report.Digest([Some.Of(Some.Invoice), Some.Of(Some.Cafe)]));
    }

    private static readonly Dictionary<string, Func<Reading, Reading>> Changes = new()
    {
        ["merchant"] = r => r with { Merchant = "Nordlager Oy" },
        ["VAT number"] = r => r with { VatNumber = "SE556000111202" },
        ["date"] = r => r with { Date = "2026-12-13" },
        ["currency"] = r => r with { Currency = "SEK" },
        ["prices"] = r => r with { IsGross = true },
        ["category"] = r => r with { Category = Categories.Other },
        ["subtotal"] = r => r with { Subtotal = "77.51" },
        ["total"] = r => r with { Total = "96.89" },
        ["line text"] = r => r with { Lines = [r.Lines[0] with { Text = "Paper A3, box" }, r.Lines[1]] },
        ["line quantity"] = r => r with { Lines = [r.Lines[0] with { Quantity = "4" }, r.Lines[1]] },
        ["line price"] = r => r with { Lines = [r.Lines[0] with { UnitPrice = "12.51" }, r.Lines[1]] },
        ["line amount"] = r => r with { Lines = [r.Lines[0] with { Amount = "37.51" }, r.Lines[1]] },
        ["line rate"] = r => r with { Lines = [r.Lines[0] with { VatRate = "24" }, r.Lines[1]] },
        ["line alcohol"] = r => r with { Lines = [r.Lines[0] with { IsAlcohol = true }, r.Lines[1]] },
        ["a line less"] = r => r with { Lines = [r.Lines[0]] },
        ["VAT rate"] = r => r with { Vat = [r.Vat[0] with { Rate = "24" }] },
        ["VAT base"] = r => r with { Vat = [r.Vat[0] with { Base = "77.51" }] },
        ["VAT amount"] = r => r with { Vat = [r.Vat[0] with { Amount = "19.39" }] },
    };

    public static TheoryData<string> EveryKindOfFigure => [.. Changes.Keys];

    [Theory]
    [MemberData(nameof(EveryKindOfFigure))]
    public void An_approval_does_not_cover_a_report_in_which_any_kind_of_figure_changed(string what) =>
        Assert.NotEqual(Report.Digest([Some.Of(Some.Invoice)]), Report.Digest([Some.Of(Changes[what](Some.Invoice))]));

    /// <summary>Reads a CSV file back the way a spreadsheet does.</summary>
    private static List<List<string>> Cells(string csv)
    {
        var rows = new List<List<string>> { new() };
        var cell = new StringBuilder();
        var isQuoted = false;

        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];

            if (isQuoted)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    isQuoted = false;
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"')
            {
                isQuoted = true;
            }
            else if (c == ',')
            {
                rows[^1].Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n')
            {
                rows[^1].Add(cell.ToString());
                cell.Clear();
                rows.Add([]);
            }
            else if (c != '\r')
            {
                cell.Append(c);
            }
        }

        rows.RemoveAt(rows.Count - 1);
        return rows;
    }

    [Fact]
    public void The_CSV_has_one_row_for_each_receipt_with_plain_amounts_under_any_culture()
    {
        var before = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var rows = Cells(Report.Csv(Sample));
            Assert.Equal(7, rows.Count);
            Assert.All(rows, row => Assert.Equal(Report.CsvColumns.Count, row.Count));

            var hotel = rows[2];
            string Cell(string column) => hotel[Report.CsvColumns.ToList().IndexOf(column)];
            Assert.Equal("Hotell Stenbron", Cell("Merchant"));
            Assert.Equal("2125.00", Cell("Net"));
            Assert.Equal("255.00", Cell("VAT"));
            Assert.Equal("2380.00", Cell("Total"));
            Assert.Equal("11.2000", Cell("Rate per EUR"));
            Assert.Equal(Dates.Plain(Rates.Day), Cell("Rate date"));
            Assert.Equal("212.50", Cell("Total EUR"));
            Assert.Equal("0", Cell("Flags"));
            Assert.Equal(Dates.Plain(Samples.Monday(Some.Today).AddDays(2)), Cell("Date"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\",\"Pay\")")]
    [InlineData("+41 Café")]
    [InlineData("-Bar, the \"best\"")]
    [InlineData("@home")]
    public void A_merchant_whose_name_a_spreadsheet_would_run_or_split_comes_back_as_text(string merchant)
    {
        var rows = Cells(Report.Csv(Report.Build([Some.Of(Some.Cafe with { Merchant = merchant })], Some.Today, [])));
        Assert.Equal(2, rows.Count);
        Assert.Equal(Report.CsvColumns.Count, rows[1].Count);
        Assert.Equal("'" + merchant, rows[1][1]);
    }

    [Fact]
    public void A_negative_amount_stays_a_number()
    {
        var refund = Some.Cafe with { Lines = [new ReadLine("Refund", "1", "-20.00", "-20.00", "", false)], Vat = [], Total = "-20.00" };
        var rows = Cells(Report.Csv(Report.Build([Some.Of(refund)], Some.Today, [])));
        Assert.Equal("-20.00", rows[1][Report.CsvColumns.ToList().IndexOf("Total")]);
    }
}

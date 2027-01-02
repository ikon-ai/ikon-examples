public class SheetTests
{
    [Fact]
    public void AFileIsReadAsDatesTextAndNumbers()
    {
        var sheet = Some.Csv(Some.Sales);

        Assert.Equal([Kind.Date, Kind.Text, Kind.Number], sheet.Columns.Select(c => c.Kind));
        Assert.Equal(Grain.Month, sheet.Columns[0].Grain);
        Assert.Equal(24, sheet.Rows.Count);
        Assert.Equal(new DateTime(2025, 12, 1), sheet.Rows[^1][0]);
        Assert.Equal(200.0, sheet.Rows[^1][2]);
    }

    [Fact]
    public void ARowCalledTotalIsLeftOutSoThatNothingIsCountedTwice()
    {
        var sheet = Some.Csv("Region,Sales\nNorth,100\nSouth,50\nTotal,150\n");

        Assert.Equal(2, sheet.Rows.Count);
        Assert.Equal(1, sheet.Notes.TotalRows);
        Assert.Contains(Desk.Read(sheet).Limits, l => l.Contains("total", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ATitleAboveTheTableIsNotTakenForTheColumnNames()
    {
        var sheet = Some.Csv("Sales report,,\n,,\nMonth,Region,Sales\n2025-01,North,100\n2025-02,North,90\n");

        Assert.Equal(["Month", "Region", "Sales"], sheet.Columns.Select(c => c.Name));
        Assert.Equal(1, sheet.Notes.LinesAbove);
        Assert.Equal(2, sheet.Rows.Count);
    }

    [Fact]
    public void ACellThatIsTooLongIsCutAndCounted()
    {
        var sheet = Some.Csv("Name,Sales\nabcdefghij,1\nxy,2\n", limits: new SheetLimits(Cell: 6));

        Assert.Equal("abcdef", sheet.Rows[0][0]);
        Assert.Equal(1, sheet.Notes.CutCells);
        Assert.Contains(Desk.Read(sheet).Limits, l => l.Contains("cut", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(2, 400_000, 40)]
    [InlineData(20_000, 5, 40)]
    [InlineData(20_000, 400_000, 2)]
    public void AFileThatIsTooBigIsRefused(int rows, int cells, int columns)
    {
        var limits = new SheetLimits(Rows: rows, Cells: cells, Columns: columns);
        var text = "A,B,C\n" + string.Concat(Enumerable.Range(0, 40).Select(i => $"x{i},{i},{i * 2}\n"));

        Assert.Throws<PressException>(() => Some.Csv(text, limits: limits));
        Some.Csv(text);
    }

    [Fact]
    public void TooMuchTextIsRefused() => Assert.Throws<PressException>(() => Some.Csv("A,B\n" + string.Concat(Enumerable.Range(0, 50).Select(i => $"{new string('x', 30)},{i}\n")), limits: new SheetLimits(Text: 1000)));

    [Fact]
    public void AFileWithoutRowsIsRefused()
    {
        Assert.Throws<PressException>(() => Some.Csv("A,B\n"));
        Assert.Throws<PressException>(() => Some.Csv(""));
    }

    [Fact]
    public void AnExcelFileIsReadAndItsOtherSheetsAreCounted()
    {
        var sheet = Sheet.Open(Some.Workbook(), "cities.xlsx");

        Assert.Equal(["city", "people"], sheet.Columns.Select(c => c.Name));
        Assert.Equal(215000.0, sheet.Rows[0][1]);
        Assert.Equal(1, sheet.Notes.OtherSheets);
        Assert.Equal(1, sheet.Notes.LinesAbove);
    }

    [Fact]
    public void AnExcelFileThatUnpacksToTooMuchIsRefusedBeforeItIsRead()
    {
        var file = Some.Workbook(zip =>
        {
            using var big = zip.CreateEntry("xl/media/big.bin", CompressionLevel.Optimal).Open();
            big.Write(new byte[3_000_000]);
        });

        Assert.True(file.Length < 100_000);
        Assert.Throws<PressException>(() => Sheet.Open(file, "bomb.xlsx", new SheetLimits(Unpacked: 1_000_000)));
        file.Position = 0;
        Sheet.Open(file, "bomb.xlsx", new SheetLimits(Unpacked: 10_000_000));
    }

    [Fact]
    public void AnEncryptedWorkbookIsRefused()
    {
        var file = new MemoryStream([0xD0, 0xCF, 0x11, 0xE0, .. Encoding.Unicode.GetBytes("xxEncryptedPackagexx"), .. new byte[600]]);

        Assert.True(Sheet.IsEncrypted(file));
        Assert.Throws<PressException>(() => Sheet.Open(file, "secret.xlsx"));
    }

    [Fact]
    public void SomethingElseNamedExcelIsRefused() => Assert.Throws<PressException>(() => Some.Csv("not a workbook", "a.xlsx"));

    [Theory]
    [InlineData("1 200,50", true, 1200.5)]
    [InlineData("€1,200.50", false, 1200.5)]
    [InlineData("12%", false, 12.0)]
    [InlineData("-3.5", false, -3.5)]
    [InlineData("1,5", true, 1.5)]
    [InlineData("-€500", false, -500.0)]
    [InlineData("€-500", false, -500.0)]
    [InlineData("−$1,200.50", false, -1200.5)]
    [InlineData("+12%", false, 12.0)]
    public void NumbersAreReadAsPeopleWriteThem(string cell, bool commaDecimals, double number) => Assert.Equal(number, Cells.Number(cell, commaDecimals));

    [Theory]
    [InlineData("007")]
    [InlineData("0401234567")]
    [InlineData("12 apples")]
    [InlineData("1,5")]
    [InlineData("NaN")]
    [InlineData("--5")]
    [InlineData("€")]
    public void WhatIsNotAnAmountIsNotANumber(string cell) => Assert.Null(Cells.Number(cell, commaDecimals: false));

    [Fact]
    public void ASignOfMoneyIsTheColumnsUnit()
    {
        var sheet = Some.Csv("Shop,Sales\nA,€100\nB,€250\nC,€80\n");

        Assert.Equal("€", sheet.Columns[1].Unit);
        Assert.Equal(250.0, sheet.Rows[1][1]);
    }

    [Theory]
    [InlineData("Month,Sales\nJan,1\nFeb,2\nMarch,3\n", Grain.MonthOfYear)]
    [InlineData("Quarter,Sales\nQ1 2025,1\nQ2 2025,2\n2025 Q3,3\n", Grain.Quarter)]
    [InlineData("Year,Sales\n2023,1\n2024,2\n2025,3\n", Grain.Year)]
    [InlineData("Day,Sales\n3.1.2025,1\n4.1.2025,2\n15.2.2025,3\n", Grain.Day)]
    public void TimeIsReadInTheStretchesTheFileNames(string text, Grain grain)
    {
        var column = Some.Csv(text).Columns[0];

        Assert.Equal(Kind.Date, column.Kind);
        Assert.Equal(grain, column.Grain);
    }

    [Fact]
    public void AColumnOfYearsThatIsNotCalledAYearIsAnAmount() => Assert.Equal(Kind.Number, Some.Csv("Shop,Opened\nA,2001\nB,2010\n").Columns[1].Kind);

    [Fact]
    public void OneLossDoesNotTurnAColumnOfMoneyIntoText()
    {
        var sheet = Some.Csv("Shop,Profit\nA,\"$1,200\"\nB,$900\nC,-$300\n");

        Assert.Equal(Kind.Number, sheet.Columns[1].Kind);
        Assert.Equal("$", sheet.Columns[1].Unit);
        Assert.Equal([1200.0, 900.0, -300.0], sheet.Rows.Select(row => row[1]));
    }

    [Fact]
    public void YearsAreColumnNamesUnderATitleAndAFileWithoutNamesSaysSo()
    {
        var wide = Some.Csv("Sales by region\nRegion,2023,2024,2025\nNorth,120,130,150\nSouth,80,95,90\n");
        var bare = Some.Csv("North,120,130\nSouth,80,95\nEast,60,70\n");
        var opened = Some.Csv("Shop,Opened\nA,2001\nB,2010\n");

        Assert.Equal(["Region", "2023", "2024", "2025"], wide.Columns.Select(c => c.Name));
        Assert.Equal(2, wide.Rows.Count);
        Assert.Equal(1, wide.Notes.LinesAbove);
        Assert.Empty(wide.Notes.Said!);

        // No row of names: the first row is taken, and the closing part says that it holds numbers and is in no figure
        Assert.Equal(2, bare.Rows.Count);
        Assert.Contains(Desk.Read(bare).Limits, l => l.Contains("No row of the file looks like the names of its columns", StringComparison.Ordinal)); // wording: the limit has no kind to tell it by
        Assert.Equal(["Shop", "Opened"], opened.Columns.Select(c => c.Name));
    }

    [Fact]
    public void ARowHasTheNumberThatASpreadsheetProgramGivesIt()
    {
        var sheet = Some.Csv("Sales report,,\nMonth,Region,Sales\n2025-01,North,100\nTotal,,100\n2025-02,North,90\n2025-03,South,70\n");

        Assert.Equal([3, 5, 6], sheet.Lines);
    }

    [Fact]
    public void NumbersThatCanBeReadTwoWaysAreNotReadSilently()
    {
        // Whole euros with a point between thousands. Read as decimals, the total would be a thousand times too small
        var german = Some.Csv("Shop;Sales\nA;1.234\nB;12.500\nC;950\n");
        var weights = Some.Csv("Item,Weight\nA,0.250\nB,1.234\nC,0.500\n");
        var plain = Some.Csv("Item,Weight\nA,1.25\nB,1.234\nC,0.5\n");

        Assert.Equal([1234.0, 12500.0, 950.0], german.Rows.Select(row => row[1]));
        Assert.Contains(german.Notes.Said!, said => said.Contains("1.234", StringComparison.Ordinal) && said.Contains("1234", StringComparison.Ordinal));
        Assert.Contains(Desk.Read(german).Limits, limit => limit.Contains("1.234", StringComparison.Ordinal));
        Assert.Equal([0.25, 1.234, 0.5], weights.Rows.Select(row => row[1]));
        Assert.Single(weights.Notes.Said!);

        // 1.25 can only be a decimal, so nothing in that column is in doubt
        Assert.Equal(1.234, plain.Rows[1][1]);
        Assert.Empty(plain.Notes.Said!);
    }

    [Fact]
    public void DatesThatCanBeReadTwoWaysAreNotReadSilently()
    {
        // The first of twelve months as an American writes them. With the day first they would be the first twelve days of January... which is as even, so the file cannot settle it
        var both = Some.Csv("Date,Sales\n" + string.Concat(Enumerable.Range(1, 12).Select(m => $"{m}/1/2025,{m * 10}\n")));
        var american = Some.Csv("Date,Sales\n1/15/2025,10\n2/15/2025,20\n3/15/2025,30\n");
        var monthFirst = Some.Csv("Date,Sales\n1/5/2025,10\n2/5/2025,20\n3/5/2025,30\n4/5/2025,40\n1/6/2025,50\n");

        Assert.Contains(both.Notes.Said!, said => said.Contains("2/1/2025", StringComparison.Ordinal) && said.Contains("day first", StringComparison.Ordinal));
        Assert.Contains(Desk.Read(both).Limits, limit => limit.Contains("2/1/2025", StringComparison.Ordinal));

        // The 15th cannot be a month, so nothing is in doubt
        Assert.Equal(new DateTime(2025, 2, 15), american.Rows[1][0]);
        Assert.DoesNotContain(american.Notes.Said!, said => said.Contains("day first", StringComparison.Ordinal) || said.Contains("month first", StringComparison.Ordinal));

        // 1, 2, 3 and 4 May and 1 June come at uneven steps, and 5 January to 5 April and 6 January nearly so: neither reading is even, so the day comes first, and the story says so
        Assert.Equal(new DateTime(2025, 5, 2), monthFirst.Rows[1][0]);
        Assert.Contains(monthFirst.Notes.Said!, said => said.Contains("day first", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("2025-01-01,2025-02-01,2025-03-01,2025-04-01", Grain.Month)]
    [InlineData("2025-01-31,2025-02-28,2025-03-31,2025-04-30", Grain.Month)]
    [InlineData("2025-01-01,2025-04-01,2025-07-01,2025-10-01", Grain.Quarter)]
    [InlineData("2023-01-01,2024-01-01,2025-01-01", Grain.Year)]
    [InlineData("2025-01-06,2025-01-13,2025-01-20,2025-02-03", Grain.Week)]
    [InlineData("2025-01-06,2025-01-07,2025-01-20,2025-02-03", Grain.Day)]
    public void DatesThatStandForMonthsOrWeeksAreNotToldAsDays(string dates, Grain grain)
    {
        var sheet = Some.Csv("Date,Sales\n" + string.Concat(dates.Split(',').Select((d, i) => $"{d},{10 + i}\n")));

        Assert.Equal(grain, sheet.Columns[0].Grain);
        Assert.Equal(grain == Grain.Day ? 0 : 1, sheet.Notes.Said!.Count);
        Assert.Equal(grain, Desk.TimeOf(sheet)!.Grain);
    }

    [Fact]
    public void AWorkbooksMonthsPercentagesAndMoneyAreReadAsItShowsThem()
    {
        // Excel keeps "Jan 25" as 1 January, 15% as 0.15 and a price as a bare number: what they are is in the cell's format
        var rows = string.Concat(new[] { (45658, 0.1, 100), (45689, 0.15, 250), (45717, 0.2, 80), (45748, 0.25, 120) }.Select((r, i) =>
            FormattableString.Invariant($"""<row r="{i + 2}"><c r="A{i + 2}" s="2"><v>{r.Item1}</v></c><c r="B{i + 2}" s="1"><v>{r.Item2}</v></c><c r="C{i + 2}" s="3"><v>{r.Item3}</v></c></row>""")));
        var sheet = Sheet.Open(Some.Formatted("""<row r="1"><c r="A1" t="inlineStr"><is><t>Month</t></is></c><c r="B1" t="inlineStr"><is><t>Discount</t></is></c><c r="C1" t="inlineStr"><is><t>Takings</t></is></c></row>""" + rows), "book.xlsx");
        var amounts = Desk.Amounts(sheet);

        Assert.Equal(Grain.Month, sheet.Columns[0].Grain);
        Assert.Equal(new DateTime(2025, 2, 1), sheet.Rows[1][0]);
        Assert.Equal("%", sheet.Columns[1].Unit);
        Assert.Equal([10.0, 15.0, 20.0, 25.0], sheet.Rows.Select(row => row[1]));
        Assert.Equal("mean", amounts.First(a => a.Name == "Discount").Op);
        Assert.Equal("€", sheet.Columns[2].Unit);
        Assert.Equal(250.0, sheet.Rows[1][2]);
        Assert.Equal("Feb 2025", Some.Of(Desk.Read(sheet), "trend").Chart.Labels[1]);
    }

    [Theory]
    [InlineData("0%", "%")]
    [InlineData("0.00%", "%")]
    [InlineData("#,##0.00\\ [$€-40B]", "€")]
    [InlineData("[$-409]#,##0.00", "")]
    [InlineData("\"$\"#,##0.00", "$")]
    [InlineData("General", "")]
    [InlineData(null, "")]
    public void AWorkbooksFormatSaysWhichSignANumberCarries(string? format, string unit) => Assert.Equal(unit, Cells.FormatUnit(format));

    [Fact]
    public void ACellsTextIsCleanedOfWhatASentenceCannotHold() => Assert.Equal("a b c", Cells.Clean(" {a}\u200b «b»\nc "));
}

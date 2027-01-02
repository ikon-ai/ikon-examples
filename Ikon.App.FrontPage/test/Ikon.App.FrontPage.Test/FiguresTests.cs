public class FiguresTests
{
    private static readonly Sheet Sales = Some.Csv(Some.Sales);
    private static readonly Reading Read = Desk.Read(Sales);

    [Fact]
    public void EveryFigureOfTheReadyFilesComesOutOfTheRowsASecondTime()
    {
        foreach (var name in Some.Samples)
        {
            var sheet = Some.Sample(name);
            var reading = Desk.Read(sheet);

            Assert.Equal(0, reading.Refused);
            Assert.True(reading.Findings.Count >= 5, name);
        }
    }

    [Fact]
    public void AFigureOrATermThatIsOffDoesNotHold()
    {
        var change = Some.Fact(Some.Of(Read, "trend"), "change");

        Assert.True(Proofs.Holds(Sales, change));
        Assert.False(Proofs.Holds(Sales, change with { Value = change.Value * 1.001 }));
        Assert.False(Proofs.Holds(Sales, change with { Working = change.Working with { Terms = [change.Working.Terms[0] with { Value = 601 }, change.Working.Terms[1]] } }));
        Assert.False(Proofs.Holds(Sales, change with { Working = change.Working with { Terms = [change.Working.Terms[0] with { From = change.Working.Terms[0].From with { Where = [new Filter(0, "Nov 2025", Grain.Month)] } }, change.Working.Terms[1]] } }));
    }

    [Fact]
    public void AFindingWithAFigureThatDoesNotComeOutOfTheRowsAgainIsNotOffered()
    {
        // The second reading of the rows has another number for South in December, so every figure that it is part of comes out differently
        var other = Some.Csv(Some.Sales.Replace("2025-12,South,200", "2025-12,South,150"));
        var reading = Desk.Read(Sales, proof: other);

        Assert.True(reading.Refused > 0);
        Assert.True(reading.Findings.Count < Read.Findings.Count);
        Assert.All(reading.Findings.SelectMany(f => f.Facts), fact => Assert.True(Proofs.Holds(other, fact)));
    }

    [Fact]
    public void TheTrendIsWhatAPencilGives()
    {
        var trend = Some.Of(Read, "trend");

        Assert.Equal(2580, Some.Fact(trend, "total").Value);
        Assert.Equal(150, Some.Fact(trend, "first").Value);
        Assert.Equal(600, Some.Fact(trend, "last").Value);
        Assert.Equal(3.0, Some.Fact(trend, "change").Value, 12);
        Assert.Equal("300%", Some.Fact(trend, "change").Text);
        Assert.Equal(Says.Up, Some.Fact(trend, "change").Says);
        Assert.Equal(["Jan 2025", "Dec 2025"], Some.Fact(trend, "change").Marks);
        Assert.Equal(["Dec 2025"], Some.Fact(trend, "peak").Marks);
    }

    [Fact]
    public void TheOddMonthIsMeasuredAgainstTheMiddleOne()
    {
        var odd = Some.Of(Read, "outlier");

        Assert.Equal(600, Some.Fact(odd, "odd").Value);
        Assert.Equal(182.5, Some.Fact(odd, "typical").Value);
        Assert.Equal(600 / 182.5, Some.Fact(odd, "times").Value, 12);
        Assert.Equal("3.3 times", Some.Fact(odd, "times").Text);
        Assert.Contains(odd.Chart.Levels!, level => level.Value == 182.5);
    }

    [Fact]
    public void MonthsThatHardlyDifferHaveNoOddOneOut()
    {
        var sheet = Some.Csv("Month,Score\n" + string.Concat(Enumerable.Range(1, 8).Select(m => $"2025-0{m},{(m == 4 ? 104 : 100 + m % 2)}\n")));

        Assert.DoesNotContain(Desk.Read(sheet).Findings, f => f.Kind == "outlier");
    }

    [Fact]
    public void TheBiggestStepIsBetweenMonthsThatFollowEachOther()
    {
        var step = Some.Of(Read, "step");

        Assert.Equal(390, Some.Fact(step, "jump").Value);
        Assert.Equal(["Nov 2025", "Dec 2025"], Some.Fact(step, "jump").Marks);

        // Without November the jump to December spans a gap, so it is no step from one month to the next
        var gapped = Desk.Read(Some.Csv(string.Join('\n', Some.Sales.Split('\n').Where(line => !line.Contains("2025-11")))));
        Assert.DoesNotContain(gapped.Findings.Where(f => f.Kind == "step").SelectMany(f => f.Facts).SelectMany(f => f.Marks), mark => mark == "Dec 2025");
        Assert.Contains(gapped.Limits, limit => limit.Contains("Nov 2025", StringComparison.Ordinal));
        var chart = Some.Of(gapped, "trend").Chart;
        Assert.Null(chart.Series[0].Values[chart.Labels.ToList().IndexOf("Nov 2025")]);
    }

    [Fact]
    public void TheRankingAndItsSharesAreWhatAPencilGives()
    {
        var ranking = Some.Of(Read, "ranking");

        Assert.Equal(1790, Some.Fact(ranking, "top").Value);
        Assert.Equal(790, Some.Fact(ranking, "bottom").Value);
        Assert.Equal(1790.0 / 2580, Some.Fact(ranking, "share").Value, 12);
        Assert.Equal("69%", Some.Fact(ranking, "share").Text);
        Assert.Equal("2.3 times", Some.Fact(ranking, "times").Text);
        Assert.Equal(["North", "South"], ranking.Chart.Labels);
    }

    [Fact]
    public void TheRowsBehindANumberAreThoseItsWorkingNames()
    {
        var last = Some.Fact(Some.Of(Read, "trend"), "last").Working.Terms[0];
        var rows = Proofs.RowsOf(Sales, last.From).ToList();

        Assert.Equal([22, 23], rows.Select(r => r.Index));
        Assert.Equal(last.Value, rows.Sum(r => (double)r.Row[2]!));
    }

    [Fact]
    public void ABudgetIsSetAgainstWhatWasSpent()
    {
        var gap = Some.Of(Desk.Read(Some.Sample("department-budget.csv")), "gap");

        Assert.Equal(13_640_000, Some.Fact(gap, "planned").Value);
        Assert.Equal(13_768_000, Some.Fact(gap, "came").Value);
        Assert.Equal(128_000, Some.Fact(gap, "gap").Value);
        Assert.Equal(Says.Up, Some.Fact(gap, "gap").Says);
        Assert.Equal(188_000, Some.Fact(gap, "widest").Value);
        Assert.Equal(["Marketing"], Some.Fact(gap, "widest").Marks);
        Assert.Equal("pair", gap.Chart.Kind);
    }

    [Fact]
    public void WhatMovesTogetherIsMeasuredRowByRow()
    {
        // The score falls as the wait rises, with some noise: Pearson's r by the textbook formula
        var xs = new double[] { 2, 3, 3, 5, 6, 8, 9, 9, 11, 12, 14, 15 };
        var ys = new double[] { 9, 10, 7, 8, 5, 6, 4, 2, 3, 1, 2, 0 };
        var sheet = Some.Csv("Wait,Score\n" + string.Concat(xs.Zip(ys).Select(p => $"{p.First},{p.Second}\n")));
        var link = Some.Of(Desk.Read(sheet), "link");
        var r = xs.Zip(ys).Sum(p => (p.First - xs.Average()) * (p.Second - ys.Average())) / Math.Sqrt(xs.Sum(x => (x - xs.Average()) * (x - xs.Average())) * ys.Sum(y => (y - ys.Average()) * (y - ys.Average())));

        Assert.InRange(r, -0.97, -0.9);
        Assert.Equal(r, Some.Fact(link, "link").Value, 12);
        Assert.Equal(12, link.Chart.Grid!.Cells.Sum(cell => cell[2]));
    }

    [Fact]
    public void TheSameAmountWrittenTwiceIsNoLink()
    {
        var sheet = Some.Csv("Net,Gross\n" + string.Concat(Enumerable.Range(1, 15).Select(i => $"{i * 10},{i * 12}\n")));

        Assert.DoesNotContain(Desk.Read(sheet).Findings, f => f.Kind == "link");
    }

    [Theory]
    [InlineData(1234567.0, "", "1.23 million")]
    [InlineData(48200.0, "€", "€48,200")]
    [InlineData(-512.4, "", "−512")]
    [InlineData(3.456, "", "3.46")]
    [InlineData(12.0, "%", "12%")]
    [InlineData(0.0034, "", "0.0034")]
    [InlineData(-0.000512, "", "−0.00051")]
    public void AmountsArePrintedTheSameEverywhere(double value, string unit, string text) => Assert.Equal(text, Print.Number(value, unit));

    [Theory]
    [InlineData(0.1764, "17.6%")]
    [InlineData(-0.595, "60%")]
    [InlineData(2.38, "238%")]
    [InlineData(0.0004, "0.04%")]
    [InlineData(0.997, "99.7%")]
    [InlineData(0.99999, "99.9%")]
    [InlineData(1.0, "100%")]
    [InlineData(0.0, "0%")]
    public void AFallIsPrintedWithoutItsSign(double fraction, string text) => Assert.Equal(text, Print.Percent(fraction));

    [Fact]
    public void ALinkIsDrawnAsCountsInSquaresAndNeverAsTheNumbersOfARow()
    {
        var points = Enumerable.Range(0, 400).Select(i => (X: 1000.123 + i * 7.31, Y: 50.77 + i % 17 * 3.3)).ToList();
        var grid = Desk.GridOf(points);

        Assert.Equal(400, grid.Cells.Sum(cell => cell[2]));
        Assert.True(grid.Cells.Count <= grid.Columns * grid.Rows);
        Assert.All(grid.Cells, cell => Assert.True(cell[0] >= 0 && cell[0] < grid.Columns && cell[1] >= 0 && cell[1] < grid.Rows));

        // The edges are round numbers beyond the values, not the smallest and largest row
        Assert.Equal(1000, grid.XFrom);
        Assert.Equal(4000, grid.XTo);
        Assert.True(grid.YFrom <= 50.77 && grid.YFrom != 50.77);
        Assert.Equal(new Grid(16, 10, 5, 6, 0, 1, [[0, 0, 3]]).Cells.Sum(c => c[2]), Desk.GridOf([(5, 0), (5, 0), (5, 0)]).Cells.Sum(c => c[2]));
    }

    [Fact]
    public void AMonthThatTheFilesDaysDoNotFillIsNotToldAsAFall()
    {
        // Every day from 1 January to 5 June, ten a day: June has five days of rows, so a whole May beside it would look like a collapse
        var days = Enumerable.Range(0, 156).Select(i => new DateTime(2025, 1, 1).AddDays(i));
        var sheet = Some.Csv("Date,Sales\n" + string.Concat(days.Select(d => $"{d:yyyy-MM-dd},10\n")));
        var reading = Desk.Read(sheet);
        var trend = Some.Of(reading, "trend");

        Assert.Equal("May 2025", trend.Chart.Labels[^1]);
        Assert.DoesNotContain(reading.Findings.SelectMany(f => f.Facts).SelectMany(f => f.Marks), mark => mark == "Jun 2025");
        Assert.Contains(reading.Limits, limit => limit.Contains("5 Jun 2025", StringComparison.Ordinal) && limit.Contains("Jun 2025 is not a whole month", StringComparison.Ordinal));

        // The same file through 30 June has a whole June
        var whole = Desk.Read(Some.Csv("Date,Sales\n" + string.Concat(Enumerable.Range(0, 181).Select(i => $"{new DateTime(2025, 1, 1).AddDays(i):yyyy-MM-dd},10\n"))));
        Assert.Equal("Jun 2025", Some.Of(whole, "trend").Chart.Labels[^1]);
    }

    [Fact]
    public void TheBiggestStepBetweenDaysIsBetweenDaysThatFollowEachOther()
    {
        // 3 to 6 March, and then 20 March far above them: the jump to the 20th is not "from one day to the next"
        var reading = Desk.Read(Some.Csv("Date,Sales\n2025-03-03,10\n2025-03-04,12\n2025-03-05,11\n2025-03-06,15\n2025-03-20,90\n"));
        var step = Some.Of(reading, "step");

        Assert.Equal(["5 Mar 2025", "6 Mar 2025"], Some.Fact(step, "jump").Marks);
        Assert.Contains(reading.Limits, limit => limit.Contains("13 days", StringComparison.Ordinal));
    }

    [Fact]
    public void TheClosingPartIsAboutTheFindingsThatAreTold()
    {
        var sheet = Some.Sample("customer-survey.csv");
        var reading = Desk.Read(sheet);
        var link = Some.Of(reading, "link");
        var without = Editor.Edit(sheet, reading, new Draft { Parts = [.. reading.Findings.Where(f => f.Kind != "link").Take(5).Select(f => new DraftPart { Finding = f.Id })] });
        var with = Editor.Edit(sheet, reading, new Draft { Parts = [new DraftPart { Finding = link.Id }] });

        Assert.DoesNotContain(without.Limits, limit => limit.Contains("cause", StringComparison.Ordinal));
        Assert.Contains(with.Limits, limit => limit.Contains("cause", StringComparison.Ordinal));
    }
}

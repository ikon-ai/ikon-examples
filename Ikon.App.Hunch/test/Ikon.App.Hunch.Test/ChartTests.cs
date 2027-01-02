public class ChartTests
{
    private static readonly Chart Cities = new("c", "Cities", ChartKind.Bars, "SELECT city, sum(n) AS people FROM data GROUP BY city ORDER BY 2 DESC", "", "city");
    private static readonly Chart Years = new("y", "Years", ChartKind.Columns, "SELECT year, sum(n) FROM data GROUP BY year ORDER BY year", "", "year");

    private static Book Open() => Book.Open(new MemoryStream(Encoding.UTF8.GetBytes("city,year,n\nOulu,2024,10\nOulu,2025,20\nEspoo,2025,5\nTurku,2024,1\n")), "a.csv");

    [Fact]
    public void APickedBarKeepsItsNeighboursAndFiltersTheOtherCharts()
    {
        using var book = Open();
        var picks = new[] { new Pick("city", "Espoo", "Espoo") };
        var cities = Charts.Draw(book, Cities, picks);
        var years = Charts.Draw(book, Years, picks);

        Assert.Equal(["Oulu", "Espoo", "Turku"], cities.Labels);
        Assert.Equal("Espoo", cities.Picked);
        Assert.Equal(["2025"], years.Labels);
        Assert.Null(years.Picked);
        Assert.Equal([5d], years.Series[0].Values);
    }

    [Fact]
    public void LongRowsBecomeALineForEachNameWithGapsWhereNothingIsKnown()
    {
        using var book = Open();
        var drawing = Charts.Draw(book, new Chart("l", "", ChartKind.Line, "SELECT year, city, n FROM data ORDER BY year"), []);

        Assert.Equal(["2024", "2025"], drawing.Labels);
        Assert.Equal(["Oulu", "Espoo", "Turku"], drawing.Series.Select(s => s.Name));
        Assert.Equal([null, 5d], drawing.Series[1].Values);
    }

    [Theory]
    [InlineData(ChartKind.Number, "SELECT n FROM data")]
    [InlineData(ChartKind.Bars, "SELECT n, city FROM data")]
    [InlineData(ChartKind.Bars, "SELECT city FROM data")]
    [InlineData(ChartKind.Map, "SELECT city, n FROM data")]
    [InlineData(ChartKind.Line, "SELECT year, 1, 2, 3, 4, 5, 6 FROM data")]
    public void AnAnswerThatDoesNotFitItsChartIsRefused(ChartKind kind, string sql)
    {
        using var book = Open();
        Assert.Throws<HunchException>(() => Charts.Draw(book, new Chart("x", "", kind, sql), []));
    }

    [Fact]
    public void APickHasToGiveTheLabelsOfItsBars()
    {
        using var book = Open();
        var drawing = Charts.Draw(book, Years, []);

        Charts.CheckPick(book, Years, drawing);
        Assert.Throws<HunchException>(() => Charts.CheckPick(book, Years with { Pick = "city" }, drawing));
    }

    [Theory]
    [InlineData(1234, "", "1,234")]
    [InlineData(0.1234, "", "0.123")]
    [InlineData(4079601, "£", "£4.1M")]
    [InlineData(999_999, "", "1M")]
    [InlineData(-12_340, "€", "-€12.3k")]
    [InlineData(6.41, "%", "6.4%")]
    [InlineData(663, "km", "663 km")]
    public void NumbersAreShort(double value, string unit, string text) => Assert.Equal(text, Texts.Number(value, unit));

    [Theory]
    [InlineData("earthquakes")]
    [InlineData("nobel")]
    [InlineData("gift-shop")]
    public void EveryChartOfASampleHasSomethingToShowAndItsPicksWork(string id)
    {
        var sample = Samples.All.Single(s => s.Id == id);
        // The gift shop has 42,000 rows and no cell with a line break, so every 14th line is enough to draw from
        var lines = File.ReadLines(Path.Combine(AppContext.BaseDirectory, sample.Path));
        var some = id == "gift-shop" ? lines.Where((_, i) => i % 14 == 0) : lines;
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\n', some)));
        using var book = Book.Open(file, sample.Path);

        foreach (var chart in sample.Charts)
        {
            var drawing = Charts.Draw(book, chart, []);
            Assert.False(drawing.IsEmpty, chart.Title);
            Charts.CheckPick(book, chart, drawing);
        }
    }
}

/// <summary>A file that comes with the app, with its first board.</summary>
/// <param name="Credit">Who made the data and how it may be used, with a link.</param>
public sealed record Sample(string Id, string Name, string Credit, string Link, IReadOnlyList<Chart> Charts, IReadOnlyList<string> Questions)
{
    public string Path => $"samples/{Id}.csv";
}

public static class Samples
{
    private const string Decade = "(year / 10 * 10) || 's'";
    private const string Month = "substr(time, 1, 7)";
    private const string Weekday = "CASE strftime('%w', date) WHEN '0' THEN 'Sun' WHEN '1' THEN 'Mon' WHEN '2' THEN 'Tue' WHEN '3' THEN 'Wed' WHEN '4' THEN 'Thu' WHEN '5' THEN 'Fri' ELSE 'Sat' END";

    public static readonly IReadOnlyList<Sample> All =
    [
        new("earthquakes", "Earthquakes", "Every earthquake of magnitude 5 or more from December 2025 to November 2026. U.S. Geological Survey, public domain.", "https://earthquake.usgs.gov",
        [
            new("count", "Earthquakes", ChartKind.Number, "SELECT count(*) FROM data"),
            new("strongest", "Strongest", ChartKind.Number, "SELECT max(magnitude) FROM data"),
            new("deepest", "Deepest", ChartKind.Number, "SELECT max(\"depth km\") FROM data", "km"),
            new("map", "Where they were", ChartKind.Map, "SELECT longitude, latitude, magnitude FROM data ORDER BY magnitude"),
            new("regions", "Most shaken", ChartKind.Bars, "SELECT region, count(*) AS earthquakes FROM data GROUP BY region ORDER BY 2 DESC LIMIT 10", "", "region"),
            new("months", "By month", ChartKind.Columns, $"SELECT {Month}, count(*) AS earthquakes FROM data GROUP BY 1 ORDER BY 1", "", Month),
            new("depths", "How deep", ChartKind.Bars, "SELECT depth, count(*) AS earthquakes FROM data GROUP BY depth ORDER BY min(\"depth km\")", "", "depth"),
            new("sizes", "By magnitude", ChartKind.Columns, "SELECT printf('%.1f', magnitude), count(*) AS earthquakes FROM data GROUP BY 1 ORDER BY min(magnitude)", "", "printf('%.1f', magnitude)"),
        ],
        ["Where are the deepest earthquakes?", "Is one time of day more shaky?", "What were the ten strongest?"]),

        new("nobel", "Nobel prizes", "Every Nobel prize from 1901 on. Nobel Prize Outreach, CC0.", "https://www.nobelprize.org/about/developer-zone-2/",
        [
            new("count", "Laureates", ChartKind.Number, "SELECT count(*) FROM data"),
            new("women", "Women", ChartKind.Number, "SELECT 100.0 * sum(kind = 'Woman') / sum(kind <> 'Organisation') FROM data", "%"),
            new("age", "Median age", ChartKind.Number, "SELECT median(age) FROM data", "years"),
            new("ages", "Age at the prize", ChartKind.Line, $"SELECT {Decade}, avg(age) AS age FROM data WHERE age IS NOT NULL GROUP BY 1 ORDER BY 1"),
            new("born", "Born in", ChartKind.Bars, "SELECT \"born in\", count(*) AS laureates FROM data WHERE \"born in\" IS NOT NULL GROUP BY 1 ORDER BY 2 DESC LIMIT 10", "", "\"born in\""),
            new("decades", "By decade", ChartKind.Columns, $"SELECT {Decade}, count(*) AS laureates FROM data GROUP BY 1 ORDER BY 1", "", Decade),
            new("categories", "Prize", ChartKind.Bars, "SELECT category, count(*) AS laureates FROM data GROUP BY 1 ORDER BY 2 DESC", "", "category"),
            new("kinds", "Who", ChartKind.Bars, "SELECT kind, count(*) AS laureates FROM data GROUP BY 1 ORDER BY 2 DESC", "", "kind"),
        ],
        ["Which countries lose the most talent?", "Are women catching up?", "Who were the youngest laureates?"]),

        new("gift-shop", "Gift shop", "A British online shop's year: the 150 things that sold best, by day and country, without the cancelled orders. Daqing Chen, UCI Machine Learning Repository, CC BY 4.0.", "https://archive.ics.uci.edu/dataset/352/online+retail",
        [
            new("revenue", "Sales", ChartKind.Number, "SELECT sum(revenue) FROM data", "£"),
            new("sold", "Things sold", ChartKind.Number, "SELECT sum(sold) FROM data"),
            new("countries", "Countries", ChartKind.Number, "SELECT count(DISTINCT country) FROM data"),
            new("weeks", "Sales by week", ChartKind.Line, "SELECT date(date, 'weekday 0', '-6 days') AS week, sum(revenue) AS sales FROM data GROUP BY 1 ORDER BY 1", "£"),
            new("products", "Best sellers", ChartKind.Bars, "SELECT product, sum(revenue) AS sales FROM data GROUP BY 1 ORDER BY 2 DESC LIMIT 10", "£", "product"),
            new("months", "By month", ChartKind.Columns, "SELECT substr(date, 1, 7), sum(revenue) AS sales FROM data GROUP BY 1 ORDER BY 1", "£", "substr(date, 1, 7)"),
            new("abroad", "Sales abroad", ChartKind.Bars, "SELECT country, sum(revenue) AS sales FROM data WHERE country <> 'United Kingdom' GROUP BY 1 ORDER BY 2 DESC LIMIT 10", "£", "country"),
            new("weekdays", "By weekday", ChartKind.Columns, $"SELECT {Weekday}, sum(revenue) AS sales FROM data GROUP BY 1 ORDER BY min((strftime('%w', date) + 6) % 7)", "£", Weekday),
        ],
        ["What sells only at Christmas?", "Which products are growing?", "What do the French buy that the British don't?"]),
    ];
}

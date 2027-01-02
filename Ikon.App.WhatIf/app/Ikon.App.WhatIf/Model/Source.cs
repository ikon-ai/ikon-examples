/// <summary>A number that the AI found on a web page.</summary>
/// <param name="Page">Which of the pages it was given, from 0 on.</param>
/// <param name="Quote">The words on the page that give the number.</param>
public sealed record Find(Dial Dial, bool IsFound, double Value, int Page, string Quote);

public sealed record Finds(IReadOnlyList<Find> All);

public sealed record WebPage(string Title, string Link, string Text);

/// <summary>Numbers from public sources. One is used only when it stands on the page, word for word.</summary>
public static class Source
{
    /// <summary>What a public number may be off by, because it is about others and not about this business.</summary>
    private const double Doubt = 0.15;

    private const int LongestTitle = 70;

    /// <summary>What can be looked up at all. How many people walk by a door stands on no page.</summary>
    public static readonly IReadOnlySet<Dial> Findable = new HashSet<Dial> { Dial.Wage, Dial.SalesTax, Dial.SideCosts, Dial.Rent, Dial.Price, Dial.IncomeTax };

    /// <returns>Null when the page doesn't say it.</returns>
    public static Assumption? Check(Find find, IReadOnlyList<WebPage> pages, Mode mode)
    {
        if (!find.IsFound || !Findable.Contains(find.Dial) || find.Page < 0 || find.Page >= pages.Count || Dials.Allowed(find.Dial, mode, find.Value) != find.Value || find.Value <= 0)
        {
            return null;
        }

        var page = pages[find.Page];

        if (!Quotes.Gives(find.Quote, find.Value, page.Text, isCount: false) || !Uri.TryCreate(page.Link, UriKind.Absolute, out var link) || link.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        var doubt = find.Dial == Dial.SalesTax ? 0 : find.Value * Doubt;
        var title = page.Title.Length > LongestTitle ? page.Title[..LongestTitle].TrimEnd() : page.Title;
        return new Assumption(find.Value, find.Value - doubt, find.Value + doubt, Basis.Public, title.Length > 0 ? title : link.Host, page.Link);
    }

    /// <summary>Puts what was found in place of guesses. What somebody said or chose stays.</summary>
    public static Business Use(Business business, IReadOnlyDictionary<Dial, Assumption> found)
    {
        foreach (var (dial, known) in found)
        {
            if (business.Dials.GetValueOrDefault(dial)?.Basis != Basis.Guess)
            {
                continue;
            }

            business = business.With(dial, known);
            business = dial == Dial.Price ? business with { Anchor = business.Anchor with { Price = known.Value } } : business;
        }

        return business;
    }

    /// <summary>Reads the answer of NASA POWER's daily service.</summary>
    /// <returns>Null when it isn't one, or has too few days.</returns>
    public static Climate? ReadClimate(string json, string link)
    {
        try
        {
            using var answer = JsonDocument.Parse(json);
            var all = answer.RootElement.GetProperty("properties").GetProperty("parameter");
            var rain = all.GetProperty("PRECTOTCORR");
            var days = new List<(DateOnly, double, double)>();

            foreach (var day in all.GetProperty("T2M_MAX").EnumerateObject())
            {
                // -999 stands for a day without a record
                if (DateOnly.TryParseExact(day.Name, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && day.Value.GetDouble() is > -900 and var warmth && rain.GetProperty(day.Name).GetDouble() is > -900 and var wet)
                {
                    days.Add((date, warmth, wet));
                }
            }

            return Climate.FromDays(days, "NASA POWER, daily weather 2016 to 2025", link);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // Something else than records came back. The guess about the weather stays, and says that it is one
            return null;
        }
    }
}

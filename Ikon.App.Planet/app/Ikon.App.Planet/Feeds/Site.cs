namespace Planet.Feeds;

// Which site a report is on. Two reports corroborate each other only when two sites carry them: two
// pages of one site are one voice.
public static class Site
{
    private static readonly string[] SharedSecondLevels = ["co", "com", "org", "net", "gov", "ac", "edu"];

    // The registered name, so edition.cnn.com and cnn.com are one site. Null for no address.
    public static string? Of(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) || parsed.Host.Length == 0)
        {
            return null;
        }

        var labels = parsed.Host.ToLowerInvariant().Split('.');

        if (labels.Length <= 2)
        {
            return string.Join('.', labels);
        }

        // bbc.co.uk and abc.net.au are three labels long.
        var keep = labels[^1].Length == 2 && SharedSecondLevels.Contains(labels[^2]) ? 3 : 2;

        return string.Join('.', labels[^keep..]);
    }

    public static int CountDistinct(IEnumerable<Signal> reports)
    {
        // A report without an address counts for itself, which is how observations and tests come.
        return reports.Select(r => Of(r.Url) ?? r.Id).Distinct().Count();
    }
}

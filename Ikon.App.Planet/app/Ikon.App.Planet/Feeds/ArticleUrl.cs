namespace Planet.Feeds;

// Whether a search result is a report on an event or the front of a section that happens to be
// about the subject.
//
// Section fronts and encyclopedia pages come back as often as reports do, and carry no event, date or
// place. Several of them cluster into a story with nothing at its centre.
//
// The shape of the path is what separates them. A report is filed under a slug naming it; a section
// is filed under the name of the section.
public static class ArticleUrl
{
    // An encyclopaedia is never a report on today. It is the most common
    // non-article result for anything long-running.
    private static readonly string[] NeverArticles =
    [
        "wikipedia.org",
        "wikinews.org",
        "britannica.com",
    ];

    // A slug for one event names it, so it runs to several words. A section is one or two.
    private const int SlugWords = 4;

    // An opaque article id — bbc.com/news/articles/c9wpzd5k1x3o — carries no words at all, so it is
    // recognised by being long and carrying a digit, which no section name does.
    private const int OpaqueIdLength = 10;

    public static bool IsArticle(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https"))
        {
            return false;
        }

        var host = parsed.Host;

        if (NeverArticles.Any(h => host.EndsWith(h, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var segments = parsed.AbsolutePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // A bare host, or one segment under it, is a front page whatever it is called.
        if (segments.Length < 2)
        {
            return false;
        }

        var slug = segments[^1];

        return slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Length >= SlugWords
               || (slug.Length >= OpaqueIdLength && slug.Any(char.IsDigit));
    }
}

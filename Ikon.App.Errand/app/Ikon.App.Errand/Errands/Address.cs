using System.Globalization;

/// <summary>Which addresses may be opened and shown. <see cref="Web"/> also checks where a name really leads, at the moment it connects.</summary>
public static class Address
{
    // They show nothing without signing in, or have no text to quote
    private static readonly string[] Unreadable = ["facebook.com", "instagram.com", "tiktok.com", "pinterest.com", "youtube.com", "x.com", "twitter.com", "linkedin.com", "reddit.com"];

    private static readonly string[] Carriers = ["url", "u", "murl", "ued", "dest", "destination", "target"];

    /// <summary>The address without what isn't needed, or null when it must not be opened.</summary>
    public static string? Clean(string? address, string? from = null)
    {
        address = address?.Trim() ?? "";
        var isWhole = Uri.TryCreate(address, UriKind.Absolute, out var uri);

        // On some systems a path like /rooms is a whole address of a file
        if ((!isWhole || uri!.IsFile) && from != null && Uri.TryCreate(from, UriKind.Absolute, out var parent) && Uri.TryCreate(parent, address, out var joined))
        {
            uri = joined;
            isWhole = true;
        }

        if (!isWhole || uri == null || uri.Scheme is not ("http" or "https") || !uri.IsDefaultPort || uri.UserInfo.Length > 0 || uri.HostNameType != UriHostNameType.Dns || uri.AbsoluteUri.Length > 1000)
        {
            return null;
        }

        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();

        if (!host.Contains('.') || host.EndsWith(".local", StringComparison.Ordinal) || host.EndsWith(".internal", StringComparison.Ordinal) || host.EndsWith(".localhost", StringComparison.Ordinal))
        {
            return null;
        }

        return Inside(uri, host) ?? uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped);
    }

    // Links that count clicks for an advertiser carry the real address inside
    private static string? Inside(Uri uri, string host)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&'))
        {
            if (part.Split('=', 2) is [var name, var value] && Carriers.Contains(name.ToLowerInvariant()) && Uri.UnescapeDataString(value) is var inner && inner.StartsWith("http", StringComparison.OrdinalIgnoreCase) && Clean(inner) is { } real && HostOf(real) != HostOf($"https://{host}"))
            {
                return real;
            }
        }

        return null;
    }

    public static bool IsReadable(string url) => !Unreadable.Any(u => HostOf(url) == u || HostOf(url).EndsWith("." + u, StringComparison.Ordinal)) && !Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant().StartsWith(".pdf", StringComparison.Ordinal);

    public static string HostOf(string url)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant() : "";
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    /// <summary>A host as people are shown it: "mökit.fi" and not "xn--mkit-5qa.fi". A name with letters of another alphabet stays in its coded form, as such letters can look like Latin ones and pass for a site that everybody knows.</summary>
    public static string Shown(string host)
    {
        try
        {
            var idn = new IdnMapping();
            var coded = idn.GetAscii(host);
            var real = idn.GetUnicode(coded);
            return real.All(c => char.IsAscii(c) || c is >= '\u00c0' and <= '\u024f') ? real : coded;
        }
        catch (ArgumentException)
        {
            // It isn't a name that can be written in other letters
            return host;
        }
    }

    /// <summary>Whether two addresses are the same page.</summary>
    public static bool IsSame(string a, string b) => Plain(a) == Plain(b);

    /// <summary>The address that makes a browser scroll to the quoted words and mark them.</summary>
    public static string At(string url, string quote)
    {
        var words = quote.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var found = words.Length <= 8 ? Escape(words) : $"{Escape(words[..4])},{Escape(words[^4..])}";
        return $"{url}#:~:text={found}";
    }

    private static string Escape(string[] words) => Uri.EscapeDataString(string.Join(' ', words)).Replace("-", "%2D", StringComparison.Ordinal);

    private static string Plain(string url)
    {
        var uri = new Uri(url);
        var query = string.Join('&', uri.Query.TrimStart('?').Split('&').Where(p => p.Length > 0 && !p.StartsWith("utm_", StringComparison.Ordinal) && !p.StartsWith("srsltid", StringComparison.Ordinal) && !p.StartsWith("gclid", StringComparison.Ordinal)));
        return $"{HostOf(url)}{uri.AbsolutePath.TrimEnd('/')}?{query}".ToLowerInvariant();
    }
}

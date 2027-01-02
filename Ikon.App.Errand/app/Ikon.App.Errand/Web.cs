using System.Net;

/// <summary>Searches with the platform and opens pages. It reaches only the public internet, also after a redirect.</summary>
public sealed class Web : IWeb, IDisposable
{
    private static readonly WebScraperModel[] Readers = [WebScraperModel.Jina, WebScraperModel.Spider];

    private const int MostHops = 5;
    private const int LargestPage = 3_000_000;
    private const int TooFewWords = 500;

    // The guard looks at each address when it connects, so a name that leads to a private network is refused at every hop
    private readonly HttpClient _client;

    // The reader that worked last. When one is out of order, the next one takes over
    private volatile int _reader;

    static Web() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public Web()
    {
        var handler = SsrfGuard.CreateHandler();
        handler.AllowAutoRedirect = false;
        handler.AutomaticDecompression = DecompressionMethods.All;
        handler.ConnectTimeout = TimeSpan.FromSeconds(5);
        _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(9), MaxResponseContentBufferSize = LargestPage };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; ErrandReader/1.0)");
        _client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9,*/*;q=0.1");
    }

    public void Dispose() => _client.Dispose();

    public async Task<IReadOnlyList<Hit>> SearchAsync(string words, string country, string language, CancellationToken stop)
    {
        using var searcher = new WebSearcher(WebSearcherModel.Google);
        var found = await searcher.SearchPagesAsync(new SearchConfig { Query = words, CountryCode = country, Language = language, MaxResults = 10, Timeout = TimeSpan.FromSeconds(10) }, stop);
        return [.. found.Select(f => new Hit(f.Url, f.Title, f.Content))];
    }

    public async Task<PageText> OpenAsync(string url, CancellationToken stop)
    {
        var (last, page, isRefused) = await FetchAsync(url, stop);

        if (page != null && page.Text.Length >= TooFewWords)
        {
            return page;
        }

        if (isRefused)
        {
            throw new ClosedException("Not open to the public");
        }

        // Some pages are only drawn in a browser, which the platform's readers have
        for (var attempt = 0; attempt < Readers.Length; attempt++)
        {
            var reader = _reader;

            try
            {
                using var scraper = new WebScraper(Readers[reader]);
                var read = await scraper.ScrapeSinglePageAsync(new SinglePageScrapeConfig { Url = last, Timeout = TimeSpan.FromSeconds(12) }, stop);
                var drawn = PageText.FromMarkdown(Address.Clean(read.Url) ?? last, read.Title, read.Content);

                // What the page hides was seen only in its own code
                return drawn.Text.Length >= TooFewWords || (page == null && drawn.Text.Length > 80) ? drawn with { Hidden = page?.Hidden ?? "" } : page is { Text.Length: > 80 } ? page : throw new ClosedException("Couldn't be opened");
            }
            catch (Exception e) when (!stop.IsCancellationRequested && e is not ClosedException)
            {
                Log.Instance.Debug($"{Readers[reader]} could not open {Address.HostOf(last)}: {e.Message}");
                _reader = (reader + 1) % Readers.Length;
            }
        }

        return page is { Text.Length: > 80 } ? page : throw new ClosedException("Couldn't be opened");
    }

    /// <summary>Gets a page itself, one hop at a time.</summary>
    /// <returns>Where it ended, the page if it could be read, and whether the site keeps it for members.</returns>
    /// <exception cref="ClosedException">The address leads somewhere that is never opened.</exception>
    private async Task<(string Url, PageText? Page, bool IsRefused)> FetchAsync(string url, CancellationToken stop)
    {
        for (var hop = 0; hop <= MostHops; hop++)
        {
            try
            {
                // Also for the platform's reader, which gets the address when this can't read it
                await SsrfGuard.ResolvePublicAsync(new Uri(url).IdnHost, stop);
            }
            catch (Exception e) when (e is HttpRequestException or SocketException)
            {
                throw new ClosedException("Not a public address", e);
            }

            try
            {
                using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseContentRead, stop);

                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                {
                    url = Address.Clean(location.OriginalString, url) ?? throw new ClosedException("It leads to an address that isn't opened");
                    continue;
                }

                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    throw new ClosedException("The page is gone");
                }

                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired or HttpStatusCode.UnavailableForLegalReasons)
                {
                    return (url, null, true);
                }

                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType is not ("text/html" or "application/xhtml+xml" or null))
                {
                    return (url, null, false);
                }

                return (url, PageText.FromHtml(url, await ReadAsync(response)), false);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !stop.IsCancellationRequested)
            {
                Log.Instance.Debug($"{Address.HostOf(url)} didn't answer: {e.Message}");
                return (url, null, false);
            }
        }

        throw new ClosedException("It leads in circles");
    }

    private static async Task<string> ReadAsync(HttpResponseMessage response)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync();
        var named = response.Content.Headers.ContentType?.CharSet?.Trim('"') ?? "";

        if (named.Length == 0)
        {
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 2048));
            named = Regex.Match(head, "charset\\s*=\\s*[\"']?([\\w-]+)", RegexOptions.IgnoreCase).Groups[1].Value;
        }

        try
        {
            return (named.Length > 0 ? Encoding.GetEncoding(named) : Encoding.UTF8).GetString(bytes);
        }
        catch (ArgumentException)
        {
            // A name for an alphabet that doesn't exist is a mistake on the page, and most pages are UTF-8
            return Encoding.UTF8.GetString(bytes);
        }
    }
}

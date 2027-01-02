namespace Ikon.App.Platform.Patterns.Examples;

// The app files guide, as code that compiles.
//
// The holder is the one file the guide reads as — the shared names are its fields, and each
// `#region example:` is one fence that ExamplePinner regenerates into the guide.

file sealed class AppFilesExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private Audio Audio { get; } = new(app);

    public async Task RunAsync(string id, byte[] bytes)
    {
        #region example:app-files
        // Read a private file, shipped in private/ or written at runtime.
        var rules = await app.Files.Private.ReadTextAsync("rules.md");

        // Store a generated image and get the URL to show it.
        await app.Files.Public.WriteBytesAsync($"thumbnails/{id}.png", bytes, "image/png");
        var url = await app.Files.Public.GetUrlAsync($"thumbnails/{id}.png");
        #endregion

        Log.Instance.Debug($"{rules} {url}");
    }

    public async Task<IEnumerable<string>> ListShippedAsync()
    {
        #region example:app-files-list
        var shipped = (await app.Files.Private.ListAsync("handbooks")).Where(entry => entry.IsShipped).Select(entry => entry.Path);
        #endregion

        return shipped;
    }

    public async Task<long> ListByTagAsync()
    {
        long total = 0;

        #region example:app-files-enumerate
        await foreach (var entry in app.Files.Private.EnumerateAsync("reports", tags: ["invoice"]))
        {
            total += entry.Size ?? 0;
        }
        #endregion

        return total;
    }

    public async Task<List<string>> RestoreAsync()
    {
        var labels = new List<string>();

        #region example:app-files-restore
        await foreach (var deleted in app.Files.Private.EnumerateDeletedAsync("reports"))
        {
            labels.Add($"{deleted.Path}, until {deleted.RestorableUntil:d MMM}");
        }

        await app.Files.Private.RestoreAsync("reports/2026.pdf");
        #endregion

        return labels;
    }

    public async Task WriteTemporaryAsync(string id, byte[] csv)
    {
        #region example:app-files-temporary
        await app.Files.Private.WriteBytesAsync($"exports/{id}.csv", csv, new AppFileWriteOptions
        {
            MimeType = "text/csv",
            Tags = ["export"],
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(6),
            IsTemporary = true,
        });
        #endregion
    }

    public async Task<byte[]> ReadTileAsync(ScanTile tile)
    {
        #region example:app-files-read-part
        await using var scan = await app.Files.Private.OpenReadAsync("scans/harbour.bin");
        var points = new byte[tile.Length];
        scan.Position = tile.Offset;
        await scan.ReadExactlyAsync(points);
        #endregion

        return points;
    }

    public async Task ExportAsync(IAsyncEnumerable<StoredReport> reports)
    {
        #region example:app-files-write-produced
        await app.Files.Private.WriteStreamAsync("exports/reports.csv", async (target, ct) =>
        {
            await using var writer = new StreamWriter(target);

            await foreach (var report in reports.WithCancellation(ct))
            {
                await writer.WriteLineAsync($"{report.Id},{report.FileName}");
            }
        }, "text/csv");
        #endregion
    }

    public async Task PlayWrittenFileAsync()
    {
        #region example:app-files-play-written
        var bytes = await app.Files.Public.ReadBytesAsync("music/theme.mp3");
        Audio.Play(MediaTargets.Everyone, new MemoryStream(bytes), "audio/mpeg");
        #endregion
    }

    public async Task<string> OrganisationLogoAsync()
    {
        #region example:app-files-organisation
        var logoUrl = await app.Files.Organisation.Public.GetUrlAsync("brand/logo.png");
        #endregion

        return logoUrl;
    }

    public async Task SaveUnderItsNameAsync(StoredReport report)
    {
        #region example:app-files-download-name
        var url = await app.Files.Private.GetDownloadUrlAsync($"reports/{report.Id}", downloadName: report.FileName);
        await ClientFunctions.OpenExternalUrlAsync(url);
        #endregion
    }
}

file sealed record StoredReport(string Id, string FileName);

file sealed record ScanTile(long Offset, int Length);

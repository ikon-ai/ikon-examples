namespace Ikon.App.Platform.Patterns.Examples;

// The asset system guide, as one file that compiles.
//
// platform-dotnet/Ikon.Agentic.Docs/content/guides/asset-system.md reads top to bottom into a single source file: it hands
// the reader `assets` and `settingsUri` in the first two blocks and writes against them for the rest
// of the document. So the holder below is that file — the shared names are its fields, and each
// `#region example:` is one fence, regenerated into the guide by ExamplePinner.
file sealed class AssetGuideExamples
{
    private sealed record Settings(string Theme)
    {
        public static Settings Default => new("light");
    }

    private readonly Asset assets = Asset.Instance;
    private readonly AssetUri photoUri = new(AssetClass.CloudFile, "images/hero.png", spaceId: "space-42");
    private readonly AssetUri settingsUri = new(AssetClass.CloudJson, "config/app.json", spaceId: "space-42");
    private readonly Dictionary<AssetUri, Settings> cache = [];
    private readonly object settingsObject = new();
    private readonly AssetMetadata? cachedMetadata = new();

    public async Task WriteAsync()
    {
        #region example:asset-guide-write-async
        var assets = Asset.Instance;
        var reportUri = new AssetUri(AssetClass.CloudFile, "reports/latest.pdf", spaceId: "space-42");

        await using var source = File.OpenRead("./report.pdf");
        await assets.WriteAsync(
            reportUri,
            (target, ct) => source.CopyToAsync(target, ct),
            new AssetMetadata(mimeType: "application/pdf", size: source.Length));
        #endregion
    }

    public async Task WriteStreamAsync()
    {
        #region example:asset-guide-write-stream
        var assets = Asset.Instance;
        var photoUri = new AssetUri(
            assetClass: AssetClass.CloudFile,
            path: "images/hero.png",
            spaceId: "space-42");

        await using var writeStream = await assets.GetWriteStreamAsync(
            photoUri,
            metadata: new AssetMetadata(mimeType: "image/png"));
        await using var fileStream = File.OpenRead("./hero.png");
        await fileStream.CopyToAsync(writeStream);
        #endregion
    }

    public async Task SetTextAsync()
    {
        #region example:asset-guide-set-text
        var settingsUri = new AssetUri(AssetClass.CloudJson, "config/app.json", spaceId: "space-42");
        var payload = JsonSerializer.Serialize(settingsObject);
        await assets.SetTextAsync(
            settingsUri,
            payload,
            new AssetMetadata(lastModified: cachedMetadata?.LastModified));
        #endregion
    }

    public async Task ReadStreamAsync()
    {
        #region example:asset-guide-read-stream
        var download = await assets.GetReadStreamAsync(photoUri);
        using (download)
        {
            await using var destination = File.Create("./downloaded.png");
            await download.Content.CopyToAsync(destination);
        }

        var script = await assets.GetTextAsync(new AssetUri(AssetClass.EmbeddedFile, "Scripts/init.sql"));
        #endregion

        Log.Instance.Debug($"{script}");
    }
}

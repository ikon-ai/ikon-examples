namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: json-file-store — see docs/patterns/json-file-store.md.
// `app` gives the region the user scoping the AssetUris are keyed by; the record, index
// document, and reactive mirror below stand in for the app's real dashboard model.
internal sealed class JsonFileStore(IAppBase app) : IPatternDemo
{
    public string Slug => "json-file-store";
    public string Title => "JSON file store";
    public string Category => "Persistence";
    public void RenderDemo(IView view) => PatternDemoNote.RenderInfo(view, Title,
        "Backend pattern with no standalone UI: persists a JSON index as an app-scoped cloud file with plain writes and no concurrency check. See the source and docs/patterns/json-file-store.md.");

    private sealed record Dashboard(string Id, string Name);

    private sealed class DashboardIndex
    {
        public List<Dashboard> Dashboards { get; set; } = new();
    }

    private readonly ReactiveList<Dashboard> _dashboards = new();
    private readonly Reactive<bool> _isLoading = new(false);

    #region example:pattern-json-file-store
    private AssetUri DashboardIndexUri =>
        new(AssetClass.CloudFilePrivate, "monitor/dashboards.json");

    private AssetUri DashboardDataUri(string id) =>
        new(AssetClass.CloudFilePrivate, $"monitor/dashboard-{id}.json");

    private AssetUri ChatHistoryUri =>
        new(AssetClass.CloudFilePrivate, "chat-history.json",
            userId: app.GlobalState.PrimaryUserId);

    private async Task LoadDashboardsAsync()
    {
        using var loading = _isLoading.AsToken();
        try
        {
            var json = await Asset.Instance.GetTextAsync(DashboardIndexUri);

            if (!string.IsNullOrEmpty(json))
            {
                var index = JsonSerializer.Deserialize<DashboardIndex>(json);

                if (index != null)
                {
                    _dashboards.ReplaceAll(index.Dashboards); // ReactiveList — one notification
                }
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or JsonException)
        {
            // First read is expected-empty (or corrupt) — seed defaults rather than throwing; a backend outage must propagate, or this save would wipe the stored index
            _dashboards.Clear();
            await SaveDashboardsAsync();
        }
    }

    private async Task SaveDashboardsAsync()
    {
        var index = new DashboardIndex { Dashboards = _dashboards.ToList() };
        var json = JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true });
        await Asset.Instance.SetTextAsync(DashboardIndexUri, json);
    }
    #endregion
}

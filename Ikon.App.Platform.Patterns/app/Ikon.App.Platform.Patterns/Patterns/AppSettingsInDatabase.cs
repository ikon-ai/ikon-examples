using System.Text.Json;
using Dapper;

namespace Ikon.App.Platform.Patterns.Patterns;

// An app has no namespace, so its Cells names the class; inside Ikon.App.* it would name the namespace
using Cells = Ikon.App.Cells.Cells;

// Pattern: app-settings-in-database — see docs/patterns/app-settings-in-database.md.
// The doc quotes the example region below, which uses the revision cell of database-list-live-refresh.
// The demo draws the default settings; a running gallery creates the table at start and loads the
// stored ones. The render smoke test never starts the app and draws the defaults.
internal sealed class AppSettingsInDatabase(IApp<SessionIdentity, ClientParameters> app) : IPatternDemo
{
    public string Slug => "app-settings-in-database";
    public string Title => "App settings in the database";
    public string Category => "Multi-user & games";
    public void RenderDemo(IView view) => Render((UIView)view);

    public static AppSettingsInDatabase Started(IApp<SessionIdentity, ClientParameters> app)
    {
        var demo = new AppSettingsInDatabase(app);
        app.OnStarting(demo.StartAsync);
        return demo;
    }

    private async Task StartAsync()
    {
        if (SnapshotCapture.IsCaptureProcess)
        {
            return;
        }

        try
        {
            await StartSettingsAsync();
        }
        catch (Exception ex)
        {
            // The default settings still draw; only saving needs the table
            Log.Instance.Warning($"Creating the app-settings-in-database demo's app_settings table failed, so its defaults show and saving fails: {ex.Message}");
        }
    }

    #region example:pattern-app-settings-in-database
    // Every setting of the app in one record, stored as one JSON row: a new setting needs no migration,
    // and a row stored before it existed reads the setting's default
    public sealed record AppSettings(bool SignupsOpen = true, string Announcement = "", int ReminderHour = 9);

    // This instance's copy, which every render reads without waiting for the database
    private readonly Reactive<AppSettings> _settings = new(new AppSettings());

    // The revision cell of database-list-live-refresh, one for the settings
    private static IListRevisionCell SettingsRevision() =>
        Cells.Instance.Connect<IListRevisionCell>(new ListRevisionCell.SessionIdentity("app-settings"));

    private ReactiveEffect? _reloadSettings;

    private ClientProfiles Profiles { get; } = new(app);

    // Set as each client joins, in that client's scope: only an admin can use the switch and save
    private readonly ClientReactive<bool> _isAdmin = new(false);

    /// <summary>Call from app.OnStarting.</summary>
    private async Task StartSettingsAsync()
    {
        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();
            await db.ExecuteAsync("CREATE TABLE IF NOT EXISTS app_settings (id int PRIMARY KEY CHECK (id = 1), value jsonb NOT NULL)");
        }

        app.OnClientJoined(async ctx =>
        {
            _isAdmin.Value = !ctx.IsAnonymous && await Profiles.GetProfileAsync(ctx) is { } profile && profile.HasRole(UserRole.Admin);
        });

        // Loads the settings now, then again whenever another instance saves them
        _reloadSettings = new ReactiveEffect(async cancellationToken =>
        {
            await using var db = await app.DatabaseAsync();
            await db.OpenAsync(cancellationToken);
            var json = await db.QuerySingleOrDefaultAsync<string>("SELECT value::text FROM app_settings WHERE id = 1");

            // A newer bump started another reload: let that one set the value
            cancellationToken.ThrowIfCancellationRequested();
            _settings.Value = json == null ? new AppSettings() : JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }, SettingsRevision().Revision);
    }

    private const string OnlyAdmins = "Only an admin can change this";

    // The one place the settings change, whoever calls it: the switch, the app's AI or an MCP tool.
    // It checks the caller's role itself, because a disabled switch does not stop the app's AI or an MCP tool. The whole record
    // is written, so the last save wins
    private async Task SaveSettingsAsync(AppSettings settings, string? userId)
    {
        if (string.IsNullOrEmpty(userId) || await Profiles.GetProfileAsync(userId) is not { } profile || !profile.HasRole(UserRole.Admin))
        {
            throw new UserException(OnlyAdmins);
        }

        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();
            await db.ExecuteAsync("""
                INSERT INTO app_settings (id, value) VALUES (1, @value::jsonb)
                ON CONFLICT (id) DO UPDATE SET value = EXCLUDED.value
                """, new { value = JsonSerializer.Serialize(settings) });
        }

        // Only once the row is stored, so a failed write shows nowhere. The bump makes every
        // instance reload the row, this one included
        _settings.Value = settings;
        await SettingsRevision().BumpAsync();
    }

    private void Render(UIView view)
    {
        var settings = _settings.Value;

        view.Column([Card.Default, "p-5 gap-3 w-full max-w-md"], content: col =>
        {
            if (settings.Announcement.Length > 0)
            {
                col.Alert(settings.Announcement, tone: SemanticTone.Info);
            }

            col.Text([Text.H3], "Sign-ups");
            col.Switch(label: "Sign-ups open", value: settings.SignupsOpen, disabled: !_isAdmin.Value,
                onValueChange: async on => await SaveSettingsAsync(settings with { SignupsOpen = on }, app.CurrentClientContext?.UserId));
            col.Text([Text.Caption], settings.SignupsOpen ? "New people can create an account." : "Sign-up is closed for now.");

            if (!_isAdmin.Value)
            {
                col.Text([Text.Caption], OnlyAdmins);
            }
        });
    }
    #endregion
}

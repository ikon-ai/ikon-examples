using Dapper;

namespace Ikon.App.Platform.Patterns.Patterns;

// An app has no namespace, so its Cells names the class; inside Ikon.App.* it would name the namespace
using Cells = Ikon.App.Cells.Cells;

// Pattern: per-user-value-in-database — see docs/patterns/per-user-value-in-database.md.
// The doc quotes the two example regions below, which use the revision cell of database-list-live-refresh.
// A running gallery creates the table at start and loads each joining user's row. The render smoke test
// never starts the app and draws a streak of 0.
internal sealed class PerUserValueInDatabase(IApp<SessionIdentity, ClientParameters> app) : IPatternDemo
{
    public string Slug => "per-user-value-in-database";
    public string Title => "A user's value, the same in every instance";
    public string Category => "Multi-user & games";
    public void RenderDemo(IView view) => Render((UIView)view);

    public static PerUserValueInDatabase Started(IApp<SessionIdentity, ClientParameters> app)
    {
        var demo = new PerUserValueInDatabase(app);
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
            await StartStreaksAsync();
        }
        catch (Exception ex)
        {
            // The streak still draws, at 0; only check-ins need the table
            Log.Instance.Warning($"Creating the per-user-value-in-database demo's user_streaks table failed, so its streak stays at 0 and check-ins fail: {ex.Message}");
        }
    }

    #region example:pattern-per-user-value-in-database
    // Each user's streak in this instance, written per user, so a client reads only its own user's streak
    private readonly UserReactive<int> _streakDays = new(0);

    // One revision for every user's streak: a bump makes each instance reload the rows of its own users
    private static IListRevisionCell StreaksRevision() =>
        Cells.Instance.Connect<IListRevisionCell>(new ListRevisionCell.SessionIdentity("user-streaks"));

    // The revision each user's streak was last loaded at. A join and a bump can load one user at the
    // same time, and a load that read an older revision must not overwrite a newer one's value.
    private readonly UserReactive<long> _loadedRevision = new(-1);
    private readonly Lock _loadLock = new();

    private ReactiveEffect? _reloadStreaks;

    /// <summary>Call from app.OnStarting.</summary>
    private async Task StartStreaksAsync()
    {
        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();
            await db.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS user_streaks (
                    user_id text PRIMARY KEY, days int NOT NULL, last_day date NOT NULL)
                """);
        }

        // A user who opens the app reads their row, whichever instance they are in
        app.OnClientJoined(async ctx => await LoadStreaksAsync([ctx.UserId], StreaksRevision().Revision.Value));

        // A job or another instance changed rows: reload the users connected here
        _reloadStreaks = new ReactiveEffect(async cancellationToken =>
        {
            var revision = StreaksRevision().Revision.Value;
            var userIds = app.Clients.Select(client => client.UserId).Where(id => id.Length > 0).Distinct().ToList();
            await LoadStreaksAsync(userIds, revision, cancellationToken);
        }, StreaksRevision().Revision);
    }

    // The revision is read before the query, so a value is never marked newer than the row it came from
    private async Task LoadStreaksAsync(IReadOnlyList<string> userIds, long revision, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        await using var db = await app.DatabaseAsync();
        await db.OpenAsync(cancellationToken);
        var rows = (await db.QueryAsync<(string UserId, int Days)>(
            "SELECT user_id AS UserId, days AS Days FROM user_streaks WHERE user_id = ANY(@userIds)", new { userIds = userIds.ToArray() }))
            .ToDictionary(row => row.UserId, row => row.Days);

        cancellationToken.ThrowIfCancellationRequested();

        lock (_loadLock)
        {
            foreach (var userId in userIds)
            {
                if (_loadedRevision.ValueFor(userId) > revision)
                {
                    continue;
                }

                _loadedRevision.SetFor(userId, revision);
                _streakDays.SetFor(userId, rows.GetValueOrDefault(userId));
            }
        }
    }

    // Called from the user's own handler. Writes the row, then tells every instance, this one included,
    // to reload it
    private async Task CheckInAsync(string userId)
    {
        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();
            await db.ExecuteAsync("""
                INSERT INTO user_streaks (user_id, days, last_day) VALUES (@userId, 1, current_date)
                ON CONFLICT (user_id) DO UPDATE SET
                    days = CASE WHEN user_streaks.last_day = current_date THEN user_streaks.days
                                WHEN user_streaks.last_day = current_date - 1 THEN user_streaks.days + 1
                                ELSE 1 END,
                    last_day = current_date
                """, new { userId });
        }

        await StreaksRevision().BumpAsync();
    }

    private void Render(UIView view)
    {
        view.Column([Card.Default, "p-5 gap-3 w-full max-w-md"], content: col =>
        {
            col.Text([Text.H3], $"{_streakDays.Value} day streak");
            col.Button([Button.PrimaryMd], text: "Check in today", onClick: async () => await CheckInAsync(ReactiveScope.UserId));
        });
    }
    #endregion
}

// Abstract so neither the bundle scan nor the Patterns app registers its [Scheduled] method: [Scheduled]
// runs only on the app class, which the doc's app is.
file abstract class PerUserValueInDatabaseJobExample(IApp<SessionIdentity, ClientParameters> app)
{
    #region example:pattern-per-user-value-in-database-job
    // Runs in an instance of its own, where no user is: it changes rows, and the bump tells the users'
    // open instances to reload them
    [Scheduled(Daily = "03:00", TimeZone = "UTC")]
    public async Task ResetLapsedStreaksAsync()
    {
        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();
            await db.ExecuteAsync("UPDATE user_streaks SET days = 0 WHERE last_day < current_date - 1 AND days > 0");
        }

        await Cells.Instance.Connect<IListRevisionCell>(new ListRevisionCell.SessionIdentity("user-streaks")).BumpAsync();
    }
    #endregion
}

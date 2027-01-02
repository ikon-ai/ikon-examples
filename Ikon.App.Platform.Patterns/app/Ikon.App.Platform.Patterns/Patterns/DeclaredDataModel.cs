using Dapper;

namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: declared-data-model — see docs/patterns/declared-data-model.md.
// The doc quotes the example region below. Its [PersonalData] declarations are on PatternsApp, the
// gallery's app class, as an app puts them on its own. A running gallery creates the tables at start
// and loads the signed-in person's overdue tasks. The render smoke test never starts the app and
// draws the empty list.
internal sealed class DeclaredDataModel(IApp<SessionIdentity, ClientParameters> app) : IPatternDemo
{
    public string Slug => "declared-data-model";
    public string Title => "A declared data model";
    public string Category => "Data";
    public void RenderDemo(IView view) => Render((UIView)view);

    public static DeclaredDataModel Started(IApp<SessionIdentity, ClientParameters> app)
    {
        var demo = new DeclaredDataModel(app);
        app.OnStarting(demo.StartAsync);
        app.OnClientJoined(demo.LoadForClientAsync);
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
            await CreateTablesAsync(app);
        }
        catch (Exception ex)
        {
            // The empty list still draws; only loading tasks needs the tables
            Log.Instance.Warning($"Creating the declared-data-model demo's tables failed, so its list stays empty: {ex.Message}");
        }
    }

    private async Task LoadForClientAsync(Context ctx)
    {
        if (string.IsNullOrEmpty(ctx.UserId))
        {
            return;
        }

        try
        {
            _overdue.Value = await OverdueTasksAsync(ctx.UserId);
        }
        catch (Exception ex)
        {
            // Before the tables exist the list stays empty
            Log.Instance.Debug($"Loading the overdue tasks of user {ctx.UserId} failed: {ex.Message}");
        }
    }

    private readonly ClientReactive<IReadOnlyList<OverdueTask>> _overdue = new([]);

    #region example:pattern-declared-data-model
    // The whole model in one place, written before the code that uses it. One table per kind of thing
    // the app keeps, never one per feature. Each table says whose rows it holds:
    //   team_tasks     a piece of work. Whose: the team's. owner_id is who does it, and is cleared,
    //                  not deleted, when that person's account is erased (UserErased handler)
    //   task_comments  a remark on a task. Whose: its author's; erased with them ([PersonalData])
    //   team_members   who is in the team, their role in it and when they joined. Whose: the member's
    //                  ([PersonalData]). The role is the team's own; an app whose admins are app-wide
    //                  uses platform roles (profiles-and-roles) instead and drops this column; never use
    //                  both. An app with many teams adds team_id to every table, and this table's key
    //                  becomes (team_id, user_id)
    // The app's settings are one row of app_settings (app-settings-in-database). Nothing that can be
    // worked out is stored: a task's comment count and whether it is overdue are read from the rows.
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS team_tasks (
          id bigserial PRIMARY KEY,
          title text NOT NULL,
          owner_id text,
          state text NOT NULL DEFAULT 'open' CHECK (state IN ('open', 'doing', 'done')),
          due date);
        CREATE TABLE IF NOT EXISTS task_comments (
          id bigserial PRIMARY KEY,
          task_id bigint NOT NULL REFERENCES team_tasks (id),
          author_id text NOT NULL,
          body text NOT NULL,
          at timestamptz NOT NULL DEFAULT now());
        CREATE TABLE IF NOT EXISTS team_members (
          user_id text PRIMARY KEY,
          role text NOT NULL CHECK (role IN ('member', 'admin')),
          joined_at timestamptz NOT NULL DEFAULT now());
        """;

    // Called from the app's one UserErased handler (delete-account-and-data): the team keeps the tasks
    // the person did, without their id. An app with Undo clears the id in its changes table's before
    // and after copies too (undo-from-recorded-changes)
    private async Task ClearTaskOwnerAsync(string userId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await db.ExecuteAsync("UPDATE team_tasks SET owner_id = NULL WHERE owner_id = @userId", new { userId });
    }

    // On the app class, beside [App]: the columns that say whose a row is. Erasing that person's account
    // deletes the rows, and a data export of the account includes them
    //   [PersonalData("task_comments", "author_id")]
    //   [PersonalData("team_members", "user_id")]

    public sealed record OverdueTask(long Id, string Title, DateTime Due, long Comments);

    // A feature is a query over the model: "my overdue tasks" adds no table and stores no flag
    private async Task<IReadOnlyList<OverdueTask>> OverdueTasksAsync(string userId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        var rows = await db.QueryAsync<OverdueTask>("""
            SELECT t.id AS Id, t.title AS Title, t.due AS Due,
                   (SELECT count(*) FROM task_comments c WHERE c.task_id = t.id) AS Comments
            FROM team_tasks t
            WHERE t.owner_id = @userId AND t.state <> 'done' AND t.due < current_date
            ORDER BY t.due
            """, new { userId });
        return rows.ToList();
    }
    #endregion

    // This demo and one-core-three-readers create these tables as they start, at the same time; two
    // parallel CREATE TABLE IF NOT EXISTS of one table can fail in Postgres, so they take turns
    internal static async Task CreateTablesAsync(IApp<SessionIdentity, ClientParameters> app)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtext('declared-data-model'))", transaction: tx);
        await db.ExecuteAsync(Schema, transaction: tx);
        await tx.CommitAsync();
    }

    // Keeps the erasure step referenced, as the app's UserErased handler calls it
    internal Task ClearOwnerFor(string userId) => ClearTaskOwnerAsync(userId);

    private void Render(UIView view)
    {
        view.Column([Card.Default, "p-5 gap-3 w-full max-w-md"], content: col =>
        {
            col.Text([Text.H3], "My overdue tasks");

            if (_overdue.Value.Count == 0)
            {
                col.EmptyState(title: "Nothing overdue", description: "Tasks you own that are past their date show here.");
                return;
            }

            foreach (var task in _overdue.Value)
            {
                col.Row(["items-center justify-between gap-3"], key: task.Id.ToString(), content: row =>
                {
                    row.Text([Text.Body], task.Title);
                    row.Text([Text.Caption], $"{task.Due:yyyy-MM-dd} · {task.Comments} comments");
                });
            }
        });
    }
}

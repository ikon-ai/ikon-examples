using Dapper;

namespace Ikon.App.Platform.Patterns.Patterns;

// An app has no namespace, so its Cells names the class; inside Ikon.App.* it would name the namespace
using Cells = Ikon.App.Cells.Cells;

// Pattern: one-core-three-readers — see docs/patterns/one-core-three-readers.md.
// The doc quotes the example region below, which uses the revision cell of database-list-live-refresh.
// A running gallery creates the tables at start and loads the tasks. The render smoke test never starts
// the app and draws the empty list.
internal sealed class OneCoreThreeReaders(IApp<SessionIdentity, ClientParameters> app) : IPatternDemo
{
    public string Slug => "one-core-three-readers";
    public string Title => "One action for the screen, the app's AI and an agent";
    public string Category => "App structure";
    public void RenderDemo(IView view) => Render((UIView)view);

    public static OneCoreThreeReaders Started(IApp<SessionIdentity, ClientParameters> app)
    {
        var demo = new OneCoreThreeReaders(app);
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
            await StartTasksAsync();
        }
        catch (Exception ex)
        {
            // The empty list still draws; only completing a task needs the table
            Log.Instance.Warning($"Creating the one-core-three-readers demo's tables failed, so its list stays empty: {ex.Message}");
        }
    }

    // The tables are declared-data-model's, so this demo and that one show one model
    private async Task StartTasksAsync()
    {
        await DeclaredDataModel.CreateTablesAsync(app);

        _reloadTasks = new ReactiveEffect(async cancellationToken =>
        {
            await using var db = await app.DatabaseAsync();
            await db.OpenAsync(cancellationToken);
            var rows = await db.QueryAsync<TaskItem>("SELECT id AS Id, title AS Title, owner_id AS OwnerId, state AS State FROM team_tasks ORDER BY id");
            cancellationToken.ThrowIfCancellationRequested();
            _tasks.ReplaceAll(rows);
        }, TasksRevision().Revision);
    }

    private ReactiveEffect? _reloadTasks;

    private readonly ReactiveList<TaskItem> _tasks = new();


    #region example:pattern-one-core-three-readers
    // The revision every instance reloads the tasks on (database-list-live-refresh)
    private static IListRevisionCell TasksRevision() =>
        Cells.Instance.Connect<IListRevisionCell>(new ListRevisionCell.SessionIdentity("core-tasks"));

    public sealed record TaskItem(long Id, string Title, string? OwnerId, string State);

    // Why this person may not complete the task now, or null when they may. The button shows it as its
    // reason, an agent reads it as why the button is unavailable, and the action refuses with it
    private static string? WhyNotComplete(TaskItem task, string? userId) =>
        string.IsNullOrEmpty(userId) ? "Sign in to complete tasks"
        : task.State == "done" ? "Already done"
        : task.OwnerId != userId ? "Only the task's owner can complete it"
        : null;

    // The one place a task is completed: the button, the app's own AI and an outside agent all end
    // here. It reads the row again and locks it until it writes, because the copy a screen drew from
    // can be out of date, and another caller may be completing the same task at the same moment
    private async Task<string> CompleteTaskAsync(long taskId, string? userId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        var task = await db.QuerySingleOrDefaultAsync<TaskItem>(
            "SELECT id AS Id, title AS Title, owner_id AS OwnerId, state AS State FROM team_tasks WHERE id = @taskId FOR UPDATE", new { taskId }, tx)
            ?? throw new UserException("That task no longer exists");

        if (WhyNotComplete(task, userId) is { } why)
        {
            throw new UserException(why);
        }

        // Kept to one UPDATE so the example stays about the three callers; an app with Undo, as most need, writes through the
        // table's recorded write path here instead (undo-from-recorded-changes)
        await db.ExecuteAsync("UPDATE team_tasks SET state = 'done' WHERE id = @taskId", new { taskId }, tx);
        await tx.CommitAsync();
        await TasksRevision().BumpAsync();
        return $"Completed \"{task.Title}\"";
    }

    // Reader 1, the screen: it shows the reason and calls the action. It decides nothing itself
    private void RenderTask(UIView view, TaskItem task, string? userId)
    {
        var why = WhyNotComplete(task, userId);

        view.Row(["items-center justify-between gap-3 flex-wrap"], key: task.Id.ToString(), content: row =>
        {
            row.Text([Text.Body], task.Title);
            row.Column(["items-end gap-1"], content: side =>
            {
                side.Button([Button.OutlineSm], "Complete", disabled: why != null, disabledReason: why,
                    onClick: async () => await CompleteTaskAsync(task.Id, userId));

                if (why != null)
                {
                    side.Text([Text.Caption], why);
                }
            });
        });
    }

    // Reader 2, the app's own AI: the same action as a tool, run as the person who asked. A refusal is
    // the tool's answer, so the model can tell the person why. The user id comes from the handler
    // that starts the turn, never from the model's arguments
    private Tool CompleteTaskTool(string? userId) =>
        Tool.Of("complete_task", "Marks one of the person's tasks done, or says why it cannot",
            async (long taskId) =>
            {
                try
                {
                    return await CompleteTaskAsync(taskId, userId);
                }
                catch (UserException refused)
                {
                    return refused.Message;
                }
            });

    public sealed record HelperReply(string Reply);

    // The handler of the helper's Send button: who is asking is read here, where the client is known
    private async Task<string> AskHelperAsync(string request)
    {
        var userId = app.CurrentClientContext?.UserId;
        var answer = await Emerge.Run<HelperReply>(LLMModel.Claude55Sonnet, pass =>
        {
            pass.Command = request;
            pass.AddTool(CompleteTaskTool(userId));
        });
        return answer.Reply;
    }

    // Reader 3, an outside agent: [AgentUI] on the app class lets it use these pages. It presses the
    // same Complete button, reads the same reason, and gets the same refusal, with no code of its own
    #endregion

    private void Render(UIView view)
    {
        var userId = app.CurrentClientContext?.UserId;

        view.Column([Card.Default, "p-5 gap-3 w-full max-w-md"], content: col =>
        {
            col.Text([Text.H3], "Tasks");

            if (_tasks.Count == 0)
            {
                col.EmptyState(title: "No tasks yet", description: "Tasks added to the team_tasks table show here.");
                return;
            }

            foreach (var task in _tasks)
            {
                RenderTask(col, task, userId);
            }
        });
    }

    // Keeps the helper referenced, as the helper's Send button calls it
    internal Task<string> AskFor(string request) => AskHelperAsync(request);
}

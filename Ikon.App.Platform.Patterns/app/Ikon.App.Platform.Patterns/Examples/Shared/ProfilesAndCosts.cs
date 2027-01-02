using Dapper;
using Ikon.Common.Core.Protocol;

namespace Ikon.App.Platform.Patterns.Examples;

public sealed class ProfilesAndCostsExamples(IAppBase app)
{
    private ClientProfiles Profiles { get; } = new(app);

    #region example:profiles-custom-role
    private readonly ClientReactive<bool> _isReferee = new(false);

    public void ShowRefereeControls()
    {
        app.OnClientJoined(ctx =>
        {
            // The profile lookup runs in the background so the join is not held up by it, and the flag
            // is written for this client alone
            var cid = ctx.ClientSessionId;
            Task.Run(async () =>
            {
                try
                {
                    var profile = await Profiles.GetProfileAsync(ctx);
                    _isReferee.SetFor(cid, profile?.HasRole("referee") == true);
                }
                catch (Exception ex)
                {
                    Log.Instance.Warning($"Could not read the referee role of client {cid}: {ex.Message}");
                }
            }).ObserveInBackground();

            return Task.CompletedTask;
        });
    }
    #endregion

    #region example:profiles-grant-by-email
    public async Task<string> MakeRefereeAsync(string email)
    {
        try
        {
            // Works before the person has ever opened the app: they get the role when they first sign in
            bool holdsItNow = await Profiles.AddRoleByEmailAsync(email, "referee");

            return holdsItNow ? $"{email} is a referee" : $"{email} becomes a referee on first sign-in";
        }
        catch (BackendRequestException ex)
        {
            // The platform refused the invitation: keep the person on the app's own list, and say so
            Log.Instance.Warning($"Could not invite a referee: {ex.BackendMessage}");
            return $"{email} has no access yet";
        }
    }
    #endregion

    #region example:profiles-app-roles
    // Run once from app.OnStarting. A role is a row: (user id, "coach")
    private async Task CreateAppRolesTableAsync()
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS app_roles (
                user_id text NOT NULL,
                role text NOT NULL,
                PRIMARY KEY (user_id, role))
            """);
    }

    private async Task<bool> HasAppRoleAsync(string role)
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM app_roles WHERE user_id = @userId AND role = @role)",
            new { userId = ReactiveScope.UserId, role });
    }

    // The check runs on the server in every handler the role allows; a hidden button is not a check
    public async Task PublishLessonAsync(long lessonId)
    {
        if (!await HasAppRoleAsync("coach"))
        {
            throw new UnauthorizedAccessException($"User {ReactiveScope.UserId} is not a coach");
        }

        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("UPDATE lessons SET published = true WHERE id = @lessonId", new { lessonId });
    }
    #endregion

    #region example:profiles-project-roles
    // Each role may do everything the one before it may
    private enum ProjectRole { Viewer, Contributor, Owner }

    public sealed record ProjectTask(long Id, string Title);

    // Run once from app.OnStarting
    private async Task CreateProjectTablesAsync()
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS projects (id text PRIMARY KEY, name text NOT NULL);
            CREATE TABLE IF NOT EXISTS project_members (
                project_id text NOT NULL REFERENCES projects (id) ON DELETE CASCADE,
                user_id text NOT NULL,
                role text NOT NULL,
                PRIMARY KEY (project_id, user_id));
            CREATE TABLE IF NOT EXISTS project_tasks (
                id bigserial PRIMARY KEY,
                project_id text NOT NULL REFERENCES projects (id) ON DELETE CASCADE,
                title text NOT NULL);
            """);
    }

    // The project id comes from the client. A project that does not exist and one the caller is not a
    // member of get the same answer, so nobody can find out which ids exist
    private static async Task RequireProjectRoleAsync(DbConnection connection, string projectId, ProjectRole needed)
    {
        var role = await connection.QuerySingleOrDefaultAsync<string?>(
            "SELECT role FROM project_members WHERE project_id = @projectId AND user_id = @userId",
            new { projectId, userId = ReactiveScope.UserId });

        if (role is null)
        {
            throw new UserException("That project was not found");
        }

        if (Enum.Parse<ProjectRole>(role) < needed)
        {
            throw new UserException("Your role in this project does not allow that");
        }
    }

    // One statement, so there is never a project without an owner
    public async Task<string> CreateProjectAsync(string name)
    {
        var projectId = Guid.NewGuid().ToString("N");
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            WITH project AS (INSERT INTO projects (id, name) VALUES (@projectId, @name) RETURNING id)
            INSERT INTO project_members (project_id, user_id, role) SELECT id, @userId, @role FROM project
            """,
            new { projectId, name, userId = ReactiveScope.UserId, role = nameof(ProjectRole.Owner) });
        return projectId;
    }

    public async Task<IReadOnlyList<ProjectTask>> LoadTasksAsync(string projectId)
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await RequireProjectRoleAsync(connection, projectId, ProjectRole.Viewer);

        return [.. await connection.QueryAsync<ProjectTask>(
            "SELECT id, title FROM project_tasks WHERE project_id = @projectId ORDER BY id", new { projectId })];
    }

    public async Task RenameTaskAsync(string projectId, long taskId, string title)
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await RequireProjectRoleAsync(connection, projectId, ProjectRole.Contributor);

        // The WHERE names the project too, so the id of another project's task changes nothing
        await connection.ExecuteAsync(
            "UPDATE project_tasks SET title = @title WHERE id = @taskId AND project_id = @projectId",
            new { title, taskId, projectId });
    }
    #endregion

    #region example:profiles-read
    public async Task<string> GreetAsync(Context clientContext)
    {
        var profile = await Profiles.GetProfileAsync(clientContext);

        if (profile is null)
        {
            return "Welcome";
        }

        // VisibleName is empty until the person sets a preferred or first name, and Name is null until
        // the person or a sign-in provider gives one. A provider can send an email address as the name:
        // skip a Name with '@' wherever others see it. With neither, show a word ("there", "Member"):
        // a name made from part of an email address or user id gets build warning IKON090
        var name = profile.VisibleName is { Length: > 0 } visibleName ? visibleName
            : profile.Name is { } fullName && !fullName.Contains('@') ? fullName
            : "there";

        return profile.HasRole(UserRole.Admin)
            ? $"Welcome back, {name} (admin)"
            : $"Welcome back, {name}";
    }
    #endregion

    #region example:profiles-write
    public async Task SetPreferredNameAsync(Context clientContext, string preferredName)
    {
        // Only PreferredName is sent; every other field is left as it was.
        await Profiles.UpdateAsync(clientContext, data => data.PreferredName = preferredName);
    }
    #endregion

    #region example:profiles-ask-name
    private readonly ClientReactive<bool> _askName = new(false);
    private readonly ClientReactive<string> _typedName = new("");

    // Call it for each client that joins, in the background as ShowRefereeControls does
    public async Task CheckNameAsync(Context ctx)
    {
        var profile = await Profiles.GetProfileAsync(ctx);
        var hasName = profile is { VisibleName.Length: > 0 } || profile?.Name is { Length: > 0 } name && !name.Contains('@');
        _askName.SetFor(ctx.ClientSessionId, profile is not null && !ctx.IsAnonymous && !hasName);
    }

    // The page draws this in place of its content while _askName.Value is true
    private void RenderNameQuestion(UIView view)
    {
        view.Column([Layout.Column.Sm], content: view =>
        {
            view.TextField(label: "Your name, as the others see it", bind: _typedName, maxLength: 60);
            view.Button([Button.PrimaryMd], text: "Save", onClick: SaveNameAsync);
        });
    }

    private async Task SaveNameAsync()
    {
        var name = _typedName.Value.Trim();

        if (name.Length == 0 || name.Contains('@') || app.CurrentClientContext is not { } ctx)
        {
            throw new UserException("Write your name, not an email address");
        }

        await Profiles.UpdateAsync(ctx, data => data.PreferredName = name);
        _askName.Value = false;
    }
    #endregion

    #region example:profiles-attributes
    public async Task SetWeeklyDigestAsync(Context clientContext, bool weeklyDigest)
    {
        var attributes = await Profiles.GetAttributesAsync<ReaderAttributes>(clientContext)
            ?? new ReaderAttributes();

        attributes.WeeklyDigest = weeklyDigest;
        await Profiles.SetAttributesAsync(clientContext, attributes);
    }
    #endregion

    #region example:costs-total
    public async Task<double> CreditsThisMonthAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);

        return await app.Costs.GetTotalCreditsAsync(firstOfMonth, today, ct);
    }
    #endregion

    #region example:costs-daily
    public async Task<IReadOnlyList<DailyCost>> ImageCostsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var query = new CostQuery(from, to, Category: "image-generator");

        return await app.Costs.GetDailyCostsAsync(query, ct);
    }
    #endregion

    #region example:costs-by-scope
    public async Task<Dictionary<string, double>> CreditsPerTeamAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        // One row per day, event name and team id; usage under no "team" scope has a null ScopeId.
        var rows = await app.Costs.GetDailyCostsAsync(new CostQuery(from, to, GroupByScopeType: "team"), ct);

        return rows
            .GroupBy(row => row.ScopeId ?? "(no team)")
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Credits));
    }
    #endregion

    #region example:costs-budget
    public async Task<IReadOnlyList<string>> SummariseAsync(IReadOnlyList<string> documents, CancellationToken ct)
    {
        // The loop's bound: the whole batch stops at 5 credits, however long the documents are.
        using var budget = app.Costs.Budget("summaries", maxCredits: 5);
        var summaries = new List<string>();

        try
        {
            foreach (var document in documents)
            {
                summaries.Add(await Emerge.AskAsync($"Summarise in one sentence:\n{document}", ct));
            }
        }
        catch (Exception ex) when (SpendLimitExceededException.Find(ex) is { } denied)
        {
            // A denied call is a budget state to show, never one to retry into.
            summaries.Add(denied.Breach?.ResetsAt is { } resetsAt
                ? $"Paused until {resetsAt:HH:mm} UTC: spend limit reached"
                : "Paused: this batch's credit budget is spent");
        }

        return summaries;
    }
    #endregion

    #region example:costs-team-budget
    public async Task<string> AskForTeamAsync(string teamId, double monthlyCredits, string question, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);

        // What the team spent this month: the usage of every call made under its scope.
        var spent = await app.Costs.GetCreditsForScopeAsync("team", teamId, firstOfMonth, today, ct);

        // Checked here because a Budget denies a call only when the platform's spend mode is enforce.
        if (spent >= monthlyCredits)
        {
            return "Your team has used this month's AI budget.";
        }

        // Everything below is attributed to the team, and this one operation is capped at what is left.
        using var team = Log.Instance.UseScope(new CustomScope("team", teamId));
        using var budget = app.Costs.Budget("team-question", monthlyCredits - spent);

        return await Emerge.AskAsync(question, ct);
    }
    #endregion

    #region example:costs-spend-status
    public async Task<bool> AiAvailableAsync(CancellationToken ct)
    {
        var status = await app.Costs.GetSpendStatusAsync(ct);

        return status.Mode != "enforce" || status.Breaches.Count == 0;
    }
    #endregion
}

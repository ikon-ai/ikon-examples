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
        // Works before the person has ever opened the app: they get the role when they first sign in
        bool holdsItNow = await Profiles.AddRoleByEmailAsync(email, "referee");

        return holdsItNow ? $"{email} is a referee" : $"{email} becomes a referee on first sign-in";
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
        // skip a Name with '@' wherever others see it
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

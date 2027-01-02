using Ikon.Autopilot;

namespace Ikon.App.Platform.Patterns.Examples;

internal sealed partial class AgentGuideExamples
{
    private async Task DocAutopilotFileIssue(string orderId, string userId, Exception failure)
    {
        #region example:autopilot-file-issue
        // Every failure filed with this key counts as an occurrence of one issue, so the key names
        // the kind of problem, never a person's details
        await app.Autopilot.FileIssueAsync(new NewIssue
        {
            Title = "Payment provider refused a card",
            Detail = $"Order {orderId}: {failure.Message}",
            Key = "payments:refused",
            UserId = userId,
        });
        #endregion
    }

    private async Task<int> DocAutopilotUsageIssues()
    {
        #region example:autopilot-usage-issues
        // From a job that runs once a day. A second scan counts another occurrence of what it still finds
        var found = await app.Autopilot.FileUsageIssuesAsync(days: 30, routes: 10);
        #endregion
        return found.Count;
    }

    // Abstract, so the bundle does not record the example's schedule as one of the Patterns app's own
    private abstract class AutopilotSuggestExample(IApp<SessionIdentity, ClientParameters> app)
    {
        #region example:autopilot-suggest
        // When every open issue is already in a suggestion, this calls no model and costs nothing
        [Scheduled(Daily = "05:00", TimeZone = "Europe/Helsinki")]
        public async Task SuggestEveryMorning()
        {
            var suggestions = await app.Autopilot.SuggestAsync();
            Log.Instance.Info($"{suggestions.Count} new suggestions");
        }
        #endregion
    }

    // A class of its own, since the run looks for the method on the app class only
    private abstract class AutopilotOwnRunExample(IApp<SessionIdentity, ClientParameters> app)
    {
        #region example:autopilot-own-run
        [AutopilotRun]
        public async Task RunAutopilotAsync(int planFixes, CancellationToken ct)
        {
            var suggestions = await app.Autopilot.SuggestAsync(planFixes, ct);
            Log.Instance.Info($"Autopilot found or planned {suggestions.Count} suggestions");
        }
        #endregion
    }

    private async Task DocAutopilotReports(long reportId)
    {
        #region example:autopilot-reports
        foreach (var report in await app.Autopilot.ListReportsAsync(new IssueQuery { State = IssueState.Open, Limit = 20 }))
        {
            // Detail is what the person wrote; Transcript is what they said in a voice note
            Log.Instance.Info($"{report.Kind} on {report.Route}: {report.Issue.Detail} {report.Transcript}");
        }

        // The person who sent it sees the state and the note in the feedback sheet
        await app.Autopilot.SetReportStateAsync(reportId, ReportState.Planned, note: "Coming next week");
        #endregion
    }

    private async Task DocAutopilotReadAndSettle(string personId)
    {
        #region example:autopilot-read-and-settle
        var open = await app.Autopilot.ListIssuesAsync(new IssueQuery { State = IssueState.Open, Limit = 20 });

        foreach (var suggestion in await app.Autopilot.ListSuggestionsAsync(new SuggestionQuery { State = SuggestionState.Suggested }))
        {
            // Done and declined resolve the suggestion's open issues too
            await app.Autopilot.SetSuggestionStateAsync(suggestion.Id, SuggestionState.Declined, by: personId);
        }

        app.Autopilot.IssueFiled += issue => Log.Instance.Info($"Issue {issue.Id} filed: {issue.Title}");
        #endregion
    }
}

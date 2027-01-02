using Ikon.Common.Core;
using Ikon.Guard;

namespace Ikon.App.Platform.Patterns.Examples;

internal sealed partial class AgentGuideExamples
{
    private void DocGuardNote(int clientSessionId)
    {
        #region example:guard-note
        // The step's name is the app's own word for what happened; never put a person's details in it
        app.Guard.Note(clientSessionId, "export", "report");
        #endregion
    }

    private async Task DocGuardFlag(int clientSessionId, (string Id, string Name) team, (string Id, string TeamId) member)
    {
        #region example:guard-flag
        if (team.Id != member.TeamId)
        {
            await app.Guard.FlagAsync(clientSessionId, GuardPattern.OutsideTheirRecords, because: "other-team");
            return;
        }
        #endregion
    }

    private async Task DocGuardVerifyHuman(int clientSessionId)
    {
        #region example:guard-verify-human
        if (!await app.Guard.VerifyHumanAsync(clientSessionId))
        {
            return;
        }
        #endregion
    }

    private async Task DocGuardAlertness(int clientSessionId)
    {
        #region example:guard-alertness
        // An export waits for the human check only while something unusual is going on in the app
        if (app.Guard.Alertness != GuardAlertness.Calm && !await app.Guard.VerifyHumanAsync(clientSessionId))
        {
            return;
        }
        #endregion
    }

    private void DocGuardBait(UIView view, int clientSessionId)
    {
        #region example:guard-bait
        // A made-up feature that only a watched person sees. Nobody else would ever build it, so it proves the copy
        if (app.Guard.IsWatched(clientSessionId))
        {
            view.Column([Layout.Column.Sm], content: view =>
            {
                view.Text([Text.H3], "Moon calendar");
                view.Text([Text.Body], $"Plan feeding by the moon. Method {app.Guard.MarkFor(clientSessionId, "moon-calendar")}");
                view.Button([Button.SecondaryMd], text: "Open", onClick: async () =>
                    await app.Guard.FlagAsync(clientSessionId, GuardPattern.TookTheBait, because: "moon-calendar"));
            });
        }
        #endregion
    }

    private void DocGuardFlagged()
    {
        #region example:guard-flagged
        // Fires on the server where the step was taken, for every step: the judge's, the app's own flags,
        // the file limit and each automated browser that was paused
        app.Guard.Flagged += flag =>
        {
            Log.Instance.Warning($"Guard took client {flag.ClientSessionId} to {flag.Step} for {flag.Pattern}");
            return Task.CompletedTask;
        };
        #endregion
    }
}

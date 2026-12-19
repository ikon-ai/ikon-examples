using Ikon.Autopilot;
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

    private void DocGuardFlagged()
    {
        #region example:guard-flagged
        // Fires on the server where the step was taken, for the judge's steps and the app's own flags
        app.Guard.Flagged += async flag =>
        {
            await app.Autopilot.FileIssueAsync(new NewIssue
            {
                Title = "Unusual use",
                Key = $"guard:{flag.Pattern}",
                UserId = flag.UserId,
            });
        };
        #endregion
    }
}

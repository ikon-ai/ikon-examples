/// <summary>
/// Trying two ways of keeping the tree from where it is now: each play gets a copy of the tree and its
/// own crew, so the plays change nothing in the tree they started from and nothing in each other.
/// </summary>
public class TrialTests
{
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(120);

    private static async Task<double> PlayAsync(TrialContext<string> trial, Bonsai from)
    {
        var tree = await SeasonTests.KeepAsync(trial.NewCrew(), from.Copy(), days: 160, cutter: trial.Variant == "cut", wirer: false);
        return tree.Shape().Score;
    }

    [Fact]
    public async Task Cutting_scores_above_leaving_the_tree_alone_and_the_tree_tried_from_is_untouched()
    {
        var tree = new Bonsai();
        var before = tree.Survey();

        var report = await Crew.TrialsAsync(["leave", "cut"], repeats: 2, trial => PlayAsync(trial, tree)).WaitAsync(HangGuard);

        Assert.Equal(["cut", "leave"], report.Summary.Select(summary => summary.Variant));
        Assert.True(report.Summary[0].Mean > report.Summary[1].Mean);
        Assert.Equal(report.Summary[0].Min, report.Summary[0].Max);
        Assert.Equal(before, tree.Survey());
    }

    [Fact]
    public async Task Each_play_has_its_own_crews_calls_and_a_play_that_fails_is_a_failed_run()
    {
        var tree = new Bonsai();

        var report = await Crew.TrialsAsync(["cut", "none"], repeats: 1, trial =>
            trial.Variant == "none" ? throw new InvalidOperationException("No such way") : PlayAsync(trial, tree)).WaitAsync(HangGuard);

        var cut = report.Runs.Single(run => run.Variant == "cut");
        Assert.Contains(cut.Log, call => call is { Who: "Kenji", Tool: "cut" });
        Assert.DoesNotContain(cut.Log, call => call.Who == "Aiko");
        Assert.Equal("No such way", report.Runs.Single(run => run.Variant == "none").Error);
        Assert.Equal(1, report.Summary[1].Failed);
    }
}

/// <summary>Trials for the tests to start from.</summary>
public static class Stands
{
    public static readonly DateTimeOffset Noon = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    public static readonly Case Slice = new("The Matter of the Last Slice", "Sam ate the last slice", "Sam did not eat the last slice", ["Sam"], "Sam ate the last slice of pizza");

    /// <summary>Ann has brought the case against Sam, and nobody else is here.</summary>
    public static Trial Lobby() => Rules.Sit(Rules.File(new Trial(), Slice, new Party("ann", "Ann")), "sam", "Sam");

    public static Trial WithJury(this Trial trial, params string[] jurors) => jurors.Aggregate(trial, (t, j) => Rules.Sit(t, j, j.ToUpperInvariant()));

    public static Trial Started(this Trial trial, int seed = 7) => Rules.Start(trial, Noon, seed);

    /// <summary>Goes on to the first step of a kind for a side.</summary>
    public static Trial At(this Trial trial, StepKind kind, Side side = Side.Claim)
    {
        var at = Enumerable.Range(0, Rules.Order.Count).First(i => Rules.Order[i].Kind == kind && (Rules.Order[i].Side == side || kind is StepKind.Call or StepKind.Summing or StepKind.Vote or StepKind.Verdict));
        return Rules.Open(trial, at, Noon);
    }

    public static Trial Lawyer(this Trial trial, Side side, string words, bool isReady = false) => Rules.Say(trial, Speaker.Lawyer, side, words, isReady);

    /// <summary>Plays every step: each lawyer line and each statement comes from the two functions.</summary>
    public static Trial Played(this Trial trial, Func<Step, string> lawyer, Func<Step, string?> person, Func<Trial, Trial>? beforeVote = null)
    {
        for (var at = 0; at < Rules.Order.Count; at++)
        {
            trial = Rules.Open(trial, at, Noon.AddSeconds(at));
            var step = trial.Step!;

            if (step.IsLawyerLine)
            {
                trial = Rules.Say(trial, Speaker.Lawyer, step.Side, lawyer(step), false);
            }
            else if (step.IsForPerson && person(step) is { } said)
            {
                trial = Rules.Submit(trial, said);
            }
            else if (step.Kind == StepKind.Vote)
            {
                trial = Rules.CloseVote((beforeVote ?? (t => t))(trial));
            }
            else if (step.Kind == StepKind.Verdict)
            {
                trial = Rules.Sentence(trial, Ready.Chore(0), -1);
            }
        }

        return Rules.Close(trial);
    }
}

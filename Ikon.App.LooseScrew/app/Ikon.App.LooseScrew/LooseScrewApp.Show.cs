/// <summary>What the person's own pages are sent: the job as it stands, in the words of frontend-node/src/lib/loosescrew/types.ts.</summary>
public partial class LooseScrewApp
{
    private static readonly JsonSerializerOptions ViewFormat = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private static object Drawn(Card card) => new
    {
        card.Fault,
        card.Minutes,
        Items = card.Items.Select(i => new { i.Name, i.IsPart }),
        Steps = card.Steps.Select(s => new { s.Do, s.Result, s.Minutes, s.Caution, D = s.Diagram }),
    };

    private void Show()
    {
        string view;

        lock (_gate)
        {
            var job = _job;
            view = JsonSerializer.Serialize(new
            {
                Mode = job == null ? "bench" : "job",
                Moment = job?.Moment ?? "",
                Phase = job?.Phase.ToString().ToLowerInvariant() ?? "",
                Sample = job?.Sample ?? "",
                Photo = _thumb,
                Thing = job?.Seen?.Thing ?? "",
                Says = job?.Phase is Phase.Unsure or Phase.NoCard ? job.Says : job?.Seen?.Says ?? "",
                Question = job?.Asked is { } asked ? new { N = job.Answers.Count, Of = job.Seen!.Questions.Count, asked.Text, asked.Options } : null,
                Card = job?.Card is { } card ? Drawn(card) : null,
                Have = job?.Have.ToArray() ?? [],
                Step = job?.StepIndex ?? 0,
                Check = job?.Check is { } check ? new { Looks = check.Looks.ToString().ToLowerInvariant(), check.Says } : null,
                IsChecking = job != null && IsChecking(job),
                Stuck = _stuck ?? "",
                Refusals = job?.Hazards.Select(Safety.Refuse).Select(r => new { r.Why, r.Who, r.Now }) ?? [],
                Samples = Samples.All.Select(s => new { s.Key, s.Name, Minutes = s.Card.Minutes, Steps = s.Card.Steps.Count }),
                Line = _line is { } line ? new { line.Id, line.Seconds } : null,
                IsUnsaved = _isUnsaved,
                IsUnread = _isUnread,
            }, ViewFormat);
        }

        foreach (var client in Benches)
        {
            _view.SetFor(client, view);
        }
    }

    /// <summary>A few words about what the page shows, for a reader that cannot see the drawing.</summary>
    private string Summary()
    {
        lock (_gate)
        {
            return _job switch
            {
                null => "The workbench: photograph something broken, or try a sample job.",
                { Phase: Phase.Asking, Asked: { } asked } => $"Question: {asked.Text}",
                { Phase: Phase.Card, Card: { } card } => FormattableString.Invariant($"Job card: {card.Fault} {card.Steps.Count} steps, about {card.Minutes} minutes."),
                { Phase: Phase.Steps, Card: { } card } job => FormattableString.Invariant($"Step {job.StepIndex + 1} of {card.Steps.Count}: {card.Steps[job.StepIndex].Do}"),
                { Phase: Phase.Refused } job => $"Call a professional. {Safety.Refuse(job.Hazards[0]).Why}",
                { Phase: Phase.Done } => "Job done.",
                { Phase: Phase.Unsure } => "Not sure what this is.",
                { Phase: Phase.NoCard } => "Can't tell what is wrong.",
                { Phase: Phase.Looking } => "Looking",
                _ => "Writing the job card",
            };
        }
    }
}

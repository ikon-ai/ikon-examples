namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: background-job-progress — see docs/patterns/background-job-progress.md.
// The delay stands for the work on one note, so the demo's bar moves at a pace a person can follow.
internal sealed class BackgroundJobProgress : IPatternDemo
{
    public string Slug => "background-job-progress";
    public string Title => "Background job progress on open screens";
    public string Category => "Data";

    public void RenderDemo(IView view) => Render((UIView)view);

    #region example:pattern-background-job-progress
    private sealed record JobProgress(string Title, int Done, int Total, string? Error = null)
    {
        public bool Finished => Error != null || Done == Total;
    }

    private static readonly string[] Notes = ["Knee, week 1", "Knee, week 2", "Shoulder, first visit", "Shoulder, week 3"];

    // Shared by every screen of the instance and keyed by the job. The background task writes it without a
    // client scope, and a screen opened after the start, or after a reload, still finds the job
    private readonly ReactiveDictionary<string, JobProgress> _jobs = new();

    private Task StartSummaryAsync()
    {
        string jobId = Guid.NewGuid().ToString("N")[..8];
        _jobs[jobId] = new JobProgress($"Summary of {Notes.Length} notes", 0, Notes.Length);
        _ = Task.Run(() => SummariseAsync(jobId));
        return Task.CompletedTask;
    }

    private async Task SummariseAsync(string jobId)
    {
        try
        {
            for (int i = 0; i < Notes.Length; i++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(600));

                // Someone may have cleared the job while it ran
                if (!_jobs.TryGetValue(jobId, out var job))
                {
                    return;
                }

                _jobs[jobId] = job with { Done = i + 1 };
            }
        }
        catch (Exception ex)
        {
            Log.Instance.Warning($"Summary job {jobId} failed: {ex.Message}");
            if (_jobs.TryGetValue(jobId, out var job))
            {
                _jobs[jobId] = job with { Error = "Couldn't finish the summary. Start it again" };
            }
        }
    }

    private void Render(UIView view)
    {
        view.Column(["w-full gap-3"], content: view =>
        {
            bool running = _jobs.Values.Any(job => !job.Finished);
            view.Button([Button.PrimaryMd], "Summarise the notes", disabled: running,
                disabledReason: "A summary is already running", onClick: StartSummaryAsync);

            if (_jobs.Count == 0)
            {
                view.EmptyState([EmptyState.RootSm], title: "No summaries yet", description: "A summary's progress shows here on every open screen.");
            }

            foreach (var (jobId, job) in _jobs)
            {
                view.Column(["gap-1"], key: jobId, content: column =>
                {
                    column.Text([Text.Body], job.Error ?? (job.Finished ? $"{job.Title}: done" : $"{job.Title}: {job.Done} of {job.Total}"));
                    column.Progress(value: job.Total == 0 ? 100 : job.Done * 100.0 / job.Total);
                });
            }
        });
    }
    #endregion
}

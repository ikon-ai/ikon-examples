/// <summary>The check that everything the AI writes passes before anybody sees or hears it.</summary>
public partial class MinutesApp
{
    private const ClassificationModel Judge = ClassificationModel.OpenAIOmniModeration;
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan LongestBetweenChecks = TimeSpan.FromSeconds(30);

    // One classifier for the whole call, because opening one takes longer than a check. Opening it connects to the service, so that happens at the first check and not when the app starts
    private Task<Classifier>? _classifier;

    /// <summary>How many pieces wait because the check doesn't answer.</summary>
    private readonly Reactive<int> _waiting = new(0);

    /// <summary>Waits for as long as the check can't run, because nothing unchecked is shown.</summary>
    private async Task<bool> IsFineAsync(params IEnumerable<string> texts)
    {
        var words = string.Join("\n", texts.Where(t => !string.IsNullOrWhiteSpace(t)));

        if (words.Length == 0)
        {
            return true;
        }

        var clock = Stopwatch.StartNew();
        var tries = 0;

        try
        {
            while (true)
            {
                try
                {
                    var classifier = await ClassifierAsync().WaitAsync(LongestCheck, app.StoppingToken);
                    var judged = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheck, app.StoppingToken);
                    Log.Instance.Debug($"Checked {words.Length} characters for call {CallTag} in {clock.Elapsed.TotalSeconds:0.00} s");
                    return Moderation.IsFine(judged.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
                }
                catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
                {
                    Log.Instance.Warning($"Something for the table of call {CallTag} could not be checked, so it waits: {e.GetType().Name}");

                    if (++tries == TriesToShow)
                    {
                        Wait(1);
                    }

                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(LongestBetweenChecks.TotalSeconds, tries)), app.StoppingToken);
                }
            }
        }
        finally
        {
            if (tries >= TriesToShow)
            {
                Wait(-1);
            }
        }

        void Wait(int change)
        {
            lock (_gate)
            {
                _waiting.Value += change;
            }
        }
    }

    private Task<Classifier> ClassifierAsync()
    {
        lock (_gate)
        {
            return _classifier is null or { IsFaulted: true } ? _classifier = Task.Run(() => new Classifier(Judge)) : _classifier;
        }
    }

    private void LeaveOut(string pieceId)
    {
        Log.Instance.Info($"Left something out of call {CallTag}, because the check refused it");
        Change(call => Rules.LeaveOut(call, pieceId, Now));
    }
}

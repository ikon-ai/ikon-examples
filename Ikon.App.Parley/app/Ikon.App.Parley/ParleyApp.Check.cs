/// <summary>The check that a line, a translation and a name pass before anybody else reads or hears them.</summary>
public partial class ParleyApp
{
    private const ClassificationModel Judge = ClassificationModel.OpenAIOmniModeration;
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(4);
    private const int TriesToCheck = 2;

    private enum Checked
    {
        Fine,
        Refused,

        /// <summary>The check could not run. Nothing unchecked is shown, so this is treated as a refusal that the person can try again.</summary>
        Unknown,
    }

    // One classifier for the table, because opening one takes longer than a check. Opening it connects to the service, so that happens at the first check
    private Task<Classifier>? _classifier;

    private async Task<Checked> CheckAsync(params IEnumerable<string?> texts)
    {
        var words = string.Join("\n", texts.Where(t => !string.IsNullOrWhiteSpace(t)));

        if (words.Length == 0)
        {
            return Checked.Fine;
        }

        for (var tries = 1; ; tries++)
        {
            try
            {
                var classifier = await ClassifierAsync().WaitAsync(LongestCheck, app.StoppingToken);
                var judged = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheck, app.StoppingToken);

                // An answer without scores has checked nothing, so it is tried again like a check that failed
                return Moderation.IsFine(judged.Details.Select(d => (d.OriginalCategory, d.Score))) is { } isFine ? isFine ? Checked.Fine : Checked.Refused : throw new InvalidDataException("The check answered without scores");
            }
            catch (Exception e) when (tries < TriesToCheck && !app.StoppingToken.IsCancellationRequested)
            {
                Log.Instance.Debug($"A check at table {Tag} is tried again: {e.GetType().Name}");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Something at table {Tag} could not be checked, so nobody got it: {e.GetType().Name}");
                return Checked.Unknown;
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

    /// <summary>Tells every page of a person something, in the words of the given key.</summary>
    private void Tell(string userId, string key)
    {
        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            _problem.SetFor(client.SessionId, key);
        }
    }
}

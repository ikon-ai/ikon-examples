/// <summary>Checks on names and on what an AI wrote, before anybody else sees them.</summary>
public partial class PowderApp
{
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(8);

    /// <summary>Whether a name can be shown to strangers. A safety model judges sentences and hardly reacts to a bare name, so a language model looks as well.</summary>
    /// <exception cref="Exception">The check failed. A name that nobody could check is not used.</exception>
    private async Task<bool> IsFineNameAsync(string name)
    {
        var fit = IsForAllAgesAsync(name);
        var fine = JudgeNameAsync(name);
        await Task.WhenAll(fit, fine);
        return await fit && await fine;
    }

    private async Task<bool> JudgeNameAsync(string name)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        limit.CancelAfter(LongestCheck);
        var judged = await Emerge.Run<NameDraft>(LLMModel.Gemini38Flash, pass =>
        {
            pass.SystemPrompt = NameDraft.Guide;
            pass.Command = $"The name: {JsonSerializer.Serialize(name)}";
            pass.ReasoningEffort = ReasoningEffort.Minimal;
        }, limit.Token).AsTask();
        return judged.IsFine;
    }

    /// <exception cref="Exception">The check failed twice. What nobody could check is not used.</exception>
    private async Task<bool> IsForAllAgesAsync(string text)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(TimeSpan.FromSeconds(4), app.StoppingToken);
                return Words.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e) when (attempt == 1 && !app.StoppingToken.IsCancellationRequested)
            {
                Log.Instance.Warning($"A check in room {app.SessionIdentity.Room} is tried again: {e.Message}");
            }
        }
    }

    /// <returns>The mountain with a name that everybody may see, and whether that is settled.</returns>
    private async Task<(Mountain Mountain, bool IsChecked)> WithFineNameAsync(Mountain mountain)
    {
        try
        {
            return (await IsFineNameAsync(mountain.Name) ? mountain : mountain with { Name = Words.PlainMountain }, true);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The name of mountain {mountain.Id} could not be checked, so it gets a plain one: {e.Message}");
            return (mountain with { Name = Words.PlainMountain }, false);
        }
    }
}

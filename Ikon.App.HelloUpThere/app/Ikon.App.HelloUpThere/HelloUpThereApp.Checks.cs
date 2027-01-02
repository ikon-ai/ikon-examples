/// <summary>Checks on names, on what visitors say and on what an AI wrote, before anybody else sees or hears them.</summary>
public partial class HelloUpThereApp
{
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(8);

    /// <summary>Whether a name can be shown to others and said aloud. A safety model judges sentences and hardly reacts to a bare name, so a language model looks as well.</summary>
    /// <exception cref="Exception">The check failed. A name that nobody could check is not used.</exception>
    private async Task<bool> IsFineNameAsync(string userId, string name)
    {
        var fit = IsForAllAgesAsync(name, $"the name of user {userId}");
        var fine = JudgeNameAsync(name);
        await Task.WhenAll(fit, fine);
        return await fit && await fine;
    }

    private async Task<bool> JudgeNameAsync(string name)
    {
        var judged = await Emerge.Run<NameDraft>(LLMModel.Gemini38Flash, pass =>
        {
            pass.SystemPrompt = NameDraft.Guide;
            pass.Command = $"The name: {JsonSerializer.Serialize(name)}";
            pass.ReasoningEffort = ReasoningEffort.Minimal;
            pass.MaxWallTime = LongestCheck;
        });
        return judged.IsFine;
    }

    /// <summary>Whether words can be shown and said. What nobody could check can't.</summary>
    private async Task<bool> IsFitAsync(LiveWorld live, string words)
    {
        var clock = Stopwatch.StartNew();

        try
        {
            var isFit = await IsForAllAgesAsync(words, $"words in world {live.Id}");
            Log.Instance.Debug($"Words in world {live.Id} were checked in {clock.ElapsedMilliseconds} ms: {(isFit ? "fit" : "refused")}");
            return isFit;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Words in world {live.Id} could not be checked and are not used: {e.Message}");
            return false;
        }
    }

    /// <param name="what">What is checked, for the log: whose or where, never the text.</param>
    /// <exception cref="Exception">The check failed twice.</exception>
    private async Task<bool> IsForAllAgesAsync(string text, string what)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(TimeSpan.FromSeconds(4), app.StoppingToken);
                return Fitness.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e) when (attempt == 1 && !app.StoppingToken.IsCancellationRequested)
            {
                Log.Instance.Debug($"The check of {what} is tried again: {e.Message}");
            }
        }
    }
}

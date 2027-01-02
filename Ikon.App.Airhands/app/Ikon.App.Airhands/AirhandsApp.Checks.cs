/// <summary>Checks on what an AI wrote, before anybody sees it.</summary>
public partial class AirhandsApp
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
                Log.Instance.Warning($"A check in room {app.SessionIdentity.Room} failed and is tried again: {e.Message}");
            }
        }
    }

    /// <returns>The name when it may be shown, and an empty one when it may not or when nobody could check it.</returns>
    private async Task<string> FineNameAsync(string? name)
    {
        if (Words.CleanName(name) is not { } clean)
        {
            return "";
        }

        try
        {
            return await IsFineNameAsync(clean) ? clean : "";
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A name in room {app.SessionIdentity.Room} could not be checked, so the piece has none: {e.Message}");
            return "";
        }
    }

    /// <returns>The lines that may be shown. One that may not, or that nobody could check, is empty.</returns>
    private async Task<IReadOnlyList<string>> FineLinesAsync(IReadOnlyList<string?> lines)
    {
        var clean = lines.Select(l => Words.CleanLine(l) ?? "").ToList();

        try
        {
            var fine = await Task.WhenAll(clean.Select(async l => l.Length > 0 && await IsForAllAgesAsync(l)));
            return [.. clean.Select((l, i) => fine[i] ? l : "")];
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Lines in room {app.SessionIdentity.Room} could not be checked, so none is shown: {e.Message}");
            return [.. clean.Select(_ => "")];
        }
    }
}

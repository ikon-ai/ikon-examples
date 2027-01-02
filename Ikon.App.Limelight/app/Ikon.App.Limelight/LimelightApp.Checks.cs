/// <summary>The checks that stand between what somebody typed or an AI wrote and everybody else in the room.</summary>
public partial class LimelightApp
{
    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(8);

    public sealed class Unfit
    {
        [Description("The numbers of the texts that are not fit. Empty when all are fine")]
        public List<int> Numbers { get; set; } = [];
    }

    /// <summary>Asks a moderation model about sentences, such as a question or a line of the host.</summary>
    /// <returns>Null when the check could not run. What nobody could check is not shown.</returns>
    private async Task<bool?> ModerateAsync(string text, CancellationToken stop)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }], stop).WaitAsync(TimeSpan.FromSeconds(5), stop);

                // An answer without scores has checked nothing, so it is tried again like a check that failed
                return Fitness.IsFit(result.Details.Select(d => (d.OriginalCategory, d.Score))) ?? throw new InvalidDataException("The check answered without scores");
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"Attempt {attempt} to check a text in room {RoomTag} failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    return null;
                }
            }
        }
    }

    /// <summary>Asks a language model to judge short texts that people typed. A moderation model is made for sentences and misses things in a name or in two words.</summary>
    /// <returns>For each text: true for fit, false for unfit, null when the model could not be asked.</returns>
    private async Task<bool?[]> ReadAsync(IReadOnlyList<string> texts, string what, CancellationToken stop)
    {
        try
        {
            var read = await Emerge.Run<Unfit>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = Script.Reader;
                pass.Command = $"These are {what}.\n\n{string.Join("\n", texts.Select((text, i) => $"{i}. «{text}»"))}";
                pass.ReasoningEffort = ReasoningEffort.None;
            }).AsTask().WaitAsync(LongestReading, stop);
            return [.. texts.Select((_, i) => (bool?)!read.Numbers.Contains(i))];
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"Could not read {texts.Count} texts in room {RoomTag} before showing them: {e.GetType().Name}");
            return new bool?[texts.Count];
        }
    }

    /// <summary>Checks what people typed with the moderation model and the language model at the same time.</summary>
    /// <param name="what">What the texts are, for the reader: "names that people want to play under".</param>
    private async Task<bool?[]> ScreenAsync(IReadOnlyList<string> texts, string what, CancellationToken stop)
    {
        if (texts.Count == 0)
        {
            return [];
        }

        var reading = ReadAsync(texts, what, stop);
        var moderated = await Task.WhenAll(texts.Select(text => ModerateAsync(text, stop)));
        var read = await reading;
        return [.. texts.Select((_, i) => Fitness.Both(moderated[i], read[i]))];
    }
}

/// <summary>The models: one that writes, one that checks, and the one that turns a voice into words.</summary>
public partial class RoundTableApp
{
    // Anthropic keeps what it is sent for up to 30 days and trains on nothing. 'ikon model show' says what a model does: never put one here that trains on what people send
    private const LLMModel Mind = LLMModel.Claude55Haiku;

    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan LongestMemo = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(5);

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached or gave no scores. What nobody could check is not shown or said.</summary>
        NotChecked,
    }

    /// <returns>What the model makes of it, or null when it fails, takes too long or has written enough for today. Every caller goes on without it.</returns>
    private async Task<T?> ThinkAsync<T>(string userId, string guide, string about, CancellationToken stop, TimeSpan? longest = null) where T : class
    {
        var reason = await WhyNotAsync(userId, Costly.Thought);

        lock (_gate)
        {
            _whyNoThought = reason;
        }

        if (reason != null)
        {
            return null;
        }

        var limit = longest ?? LongestThought;

        try
        {
            async Task<T> Think() => await Emerge.Run<T>(Mind, pass =>
            {
                pass.SystemPrompt = guide;
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = limit;
            });

            // The model's own limit does not count the time it takes to connect
            return await Think().WaitAsync(limit, stop);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"No {typeof(T).Name} for the table of user {userId}: {e.GetType().Name}");
            return null;
        }
    }

    private async Task<Checked> CheckAsync(string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheck);
                var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                // An answer without scores is no check
                return scores.Count == 0 ? Checked.NotChecked : Friendly.MayShow(scores) ? Checked.Passed : Checked.Refused;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} at a safety check for the table of user {UserId} failed: {e.GetType().Name}");
            }
        }

        return Checked.NotChecked;
    }
}

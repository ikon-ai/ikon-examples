/// <summary>The models: a quick one that writes the other side's words, one that writes the comments, and one that checks what may be shared.</summary>
public partial class DryRunApp
{
    // Zero retention and no training on Amazon Bedrock in the EU or the United States (data/ai/ai_models.json). The route without a region is not used
    private const LLMModel Coach = LLMModel.Claude55Haiku;
    private static readonly ModelRegion[] CoachRegions = [ModelRegion.Eu, ModelRegion.Us];

    // The other side has to answer within a breath, so its words come from an open model that Groq runs: about a second for a turn where the one above took nearly three.
    // Groq keeps nothing and trains on nothing (data/ai/ai_models.json). Code checks every move and line it writes, whatever the model
    private const LLMModel Quick = LLMModel.GptOss120B;

    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan LongestReview = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(5);

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached or gave no scores. What nobody could check is not shared.</summary>
        NotChecked,
    }

    /// <returns>What the model makes of it, or null when it fails, takes too long or has written enough for today. Every caller goes on without it.</returns>
    /// <param name="counted">The day's count for this call, when it was asked for ahead of it. Otherwise it is counted here.</param>
    private async Task<T?> ThinkAsync<T>(string userId, string guide, string about, CancellationToken stop, TimeSpan? longest = null, Task<string?>? counted = null) where T : class
    {
        if (await (counted ?? WhyNotAsync(userId, Costly.Thought)) != null)
        {
            return null;
        }

        var limit = longest ?? LongestThought;
        using var thinking = CancellationTokenSource.CreateLinkedTokenSource(stop);

        try
        {
            // The model's own limit does not count the time it takes to connect, so the wait has the limit too
            var isQuick = typeof(T) == typeof(TurnForm);
            return await Emerge.Run<T>(isQuick ? Quick : Coach, new LLMContext(), pass =>
            {
                pass.SystemPrompt = guide;
                pass.Command = about;
                pass.ReasoningEffort = isQuick ? ReasoningEffort.Low : ReasoningEffort.None;

                if (!isQuick)
                {
                    pass.Regions = CoachRegions;
                }

                pass.MaxWallTime = limit;
            }, thinking.Token).AsTask().WaitAsync(limit, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // A cancellation that did not come from the caller is a failure like any other, and the caller goes on without the model
            Log.Instance.Warning($"No {typeof(T).Name} in the room of user {userId}: {e.GetType().Name}");
            return null;
        }
        finally
        {
            // A call that was given up does not run on
            await thinking.CancelAsync();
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
                Log.Instance.Warning($"Attempt {attempt} at a safety check in the room of user {UserId} failed: {e.GetType().Name}");
            }
        }

        return Checked.NotChecked;
    }
}

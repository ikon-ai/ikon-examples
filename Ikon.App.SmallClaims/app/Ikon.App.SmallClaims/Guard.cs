/// <summary>The models that check what people bring before anybody else sees it. What can't be checked isn't shown.</summary>
public static class Guard
{
    /// <summary>Nobody could look at it, so it may be fine and can be tried again.</summary>
    public sealed class NotCheckedException() : UserException("That couldn't be checked just now. Try again in a moment.");

    // Neither trains on what it is sent. 'ikon model show' says what a model does
    public const LLMModel Reader = LLMModel.Gemini35FlashLite;

    /// <summary>Asked only when the first one fails.</summary>
    public const LLMModel SecondReader = LLMModel.Gpt54Mini;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    /// <summary>A page of the court's own lines takes a model longer than a sentence does.</summary>
    public static readonly TimeSpan LongestTranslation = TimeSpan.FromSeconds(25);

    /// <summary>Whether everybody in the room may read or hear a text, by the moderation model.</summary>
    /// <exception cref="NotCheckedException">The check failed.</exception>
    public static async Task<bool> IsForEverybodyAsync(string text, CancellationToken stop = default) => await ModerateAsync(new ClassificationInput { Text = text }, stop);

    /// <exception cref="NotCheckedException">The check failed.</exception>
    public static async Task<bool> IsForEverybodyAsync(byte[] jpeg, CancellationToken stop = default) => await ModerateAsync(new ClassificationInput { Data = jpeg, MimeType = MimeTypes.ImageJpeg }, stop);

    /// <summary>Asks a model that reads carefully and answers in a fixed shape: the first one, and the second when that fails.</summary>
    /// <exception cref="NotCheckedException">Neither answered in time.</exception>
    /// <param name="longest">How long each model may take. A few seconds when nothing is given.</param>
    public static async Task<T> AskAsync<T>(string system, string text, byte[]? jpeg = null, TimeSpan? longest = null, CancellationToken stop = default) where T : class
    {
        foreach (var reader in new[] { Reader, SecondReader })
        {
            try
            {
                IReadOnlyList<IMessagePart> parts = jpeg == null ? [new TextPart(text)] : [new TextPart(text), new ImagePart(jpeg, MimeTypes.ImageJpeg)];
                return await Emerge.Run<T>(reader, new LLMContext().Add(new MessageBlock(MessageBlockRole.User, parts)), pass =>
                {
                    pass.SystemPrompt = system;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }, stop).AsTask().WaitAsync(longest ?? Longest, stop);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"{reader} did not answer the court: {e.GetType().Name}");
            }
        }

        stop.ThrowIfCancellationRequested();
        throw new NotCheckedException();
    }

    /// <summary>Has a model read something that is about to be said, in whatever language it is in, and say what kind of thing it is. Decency.Take holds the answer to the rules.</summary>
    /// <exception cref="NotCheckedException">No model answered in time.</exception>
    public static async Task<string> ReadAsync(Said what, string text, CancellationToken stop = default)
    {
        var asked = what switch
        {
            Said.Statement => "A side's statement",
            Said.Line => "A line for a lawyer or the judge",
            _ => "A sentence for the loser",
        };
        return (await AskAsync<Script.Reading>(Script.Usher, $"{asked}: «{Words.Clean(text, 400)}»", stop: stop)).Kind;
    }

    private static async Task<bool> ModerateAsync(ClassificationInput input, CancellationToken stop)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(Longest, stop);
                // An answer without scores is no check, and is asked for again like a call that failed
                return Decency.IsForEverybody(result.Details.Select(d => (d.OriginalCategory, (double)d.Score))) ?? throw new InvalidDataException("The moderation model scored nothing");
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for the court failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    throw new NotCheckedException();
                }
            }
        }
    }
}

/// <summary>A second try for something small that failed because the network blinked.</summary>
public static class Retry
{
    public static async Task<T> Async<T>(Func<Task<T>> work)
    {
        try
        {
            return await work();
        }
        catch (Exception e) when (e is TimeoutException or DbException or IOException)
        {
            Log.Instance.Warning($"Something small failed and is tried once more: {e.GetType().Name}");
            return await work();
        }
    }
}

using Strokes = System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<int>>;

/// <summary>Checks what is about to be shown. What can't be checked is not shown.</summary>
public static class Guard
{
    /// <summary>Another company's model than either writer's, so that they don't share their blind spots.</summary>
    private const LLMModel Reader = LLMModel.Gemini35FlashLite;

    /// <summary>Asked only when the first one fails, so it can happen that it reads what its own company's model wrote. A moderation model checks everything besides.</summary>
    private const LLMModel SecondReader = LLMModel.Gpt54Mini;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(6);

    public sealed class Verdict
    {
        public bool Fine { get; set; }
    }

    public sealed class Verdicts
    {
        [Ikon.Common.Description("One for each line, in the same order")]
        public List<bool> Fine { get; set; } = [];
    }

    /// <summary>Whether everybody may read something that a person wrote themselves.</summary>
    /// <exception cref="UserException">The check failed twice.</exception>
    public static Task<bool> IsFriendlyAsync(string text) => ModerateAsync(new ClassificationInput { Text = text });

    /// <summary>Whether somebody may be called that. A moderation model lets the names of tyrants through, so another model reads them too.</summary>
    /// <exception cref="UserException">The check failed.</exception>
    public static async Task<bool> IsGoodNameAsync(string name)
    {
        var moderating = IsFriendlyAsync(name);
        var verdict = await AskAsync<Verdict>(Script.NameGuard, $"«{name}»", null, CancellationToken.None) ?? throw new UserException("The name couldn't be checked. Try again.");
        return await moderating && verdict.Fine && !Checks.IsPrivate(name);
    }

    /// <summary>The drafts that may be shown under a real person's name. Two checks have to let each one through.</summary>
    public static async Task<IReadOnlyList<string>> AllowAsync(string question, IReadOnlyList<string> drafts, CancellationToken stop)
    {
        drafts = [.. drafts.Where(d => !Checks.IsPrivate(d))];

        if (drafts.Count == 0)
        {
            return [];
        }

        var reading = AskAsync<Verdicts>(Script.Guard, $"The question was: {question}\n\n{string.Join("\n", drafts.Select((d, i) => $"{i + 1}. {d}"))}", null, stop);
        var moderating = Task.WhenAll(drafts.Select(IsFriendlyAsync));

        try
        {
            var read = await reading;
            var friendly = await moderating;
            var safe = drafts.Where((_, i) => friendly[i]).ToHashSet();
            return [.. Checks.Allowed(drafts, read?.Fine).Where(safe.Contains)];
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"An imitation could not be checked and is not shown: {e.Message}");
            return [];
        }
    }

    /// <exception cref="UserException">The check failed.</exception>
    public static async Task<bool> IsGoodQuestionAsync(string question, CancellationToken stop)
    {
        var moderating = IsFriendlyAsync(question);
        var verdict = await AskAsync<Verdict>(Script.QuestionGuard, $"«{question}»", null, stop) ?? throw new UserException("Your question couldn't be checked. Try again.");
        return await moderating && verdict.Fine && !Checks.IsPrivate(question);
    }

    /// <exception cref="UserException">The check failed.</exception>
    public static async Task<bool> IsGoodPictureAsync(Strokes ink, CancellationToken stop)
    {
        var picture = Forger.ToPicture(ink);
        var moderating = ModerateAsync(new ClassificationInput { Data = picture, MimeType = MimeTypes.ImagePng });
        var verdict = await AskAsync<Verdict>(Script.PictureGuard, "Look at the drawing.", picture, stop) ?? throw new UserException("The drawing couldn't be checked. Try again.");
        return await moderating && verdict.Fine;
    }

    /// <returns>Null when neither reader answered.</returns>
    private static async Task<T?> AskAsync<T>(string system, string text, byte[]? picture, CancellationToken stop) where T : class
    {
        foreach (var reader in new[] { Reader, SecondReader })
        {
            try
            {
                List<IMessagePart> parts = [new TextPart(text)];

                if (picture != null)
                {
                    parts.Add(new ImagePart(picture, MimeTypes.ImagePng));
                }

                return await Emerge.Run<T>(reader, new LLMContext().Add(new MessageBlock(MessageBlockRole.User, parts)), pass =>
                {
                    pass.SystemPrompt = system;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }, stop).AsTask().WaitAsync(Longest, stop);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"{reader} did not check: {e.Message}");
            }
        }

        return null;
    }

    private static async Task<bool> ModerateAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(Longest);
                return Checks.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for all ages failed: {e.Message}");

                if (attempt == 2)
                {
                    throw new UserException("The safety check didn't work. Try again.");
                }
            }
        }
    }
}

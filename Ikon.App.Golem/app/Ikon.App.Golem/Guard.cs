/// <summary>Reads a figure before a link to it is made. What can't be read gets no link.</summary>
public sealed class Guard : IChecker
{
    private const LLMModel Reader = LLMModel.Gemini35FlashLite;

    /// <summary>Asked only when the first one fails.</summary>
    private const LLMModel SecondReader = LLMModel.Gpt54Mini;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    public sealed class Verdict
    {
        public bool Fine { get; set; }
    }

    public async Task<bool> IsFineAsync(string words, byte[] picture)
    {
        var moderating = ModerateAsync(words, picture, Portrait.MimeType);
        var verdict = await AskAsync(words, picture);
        return await moderating && verdict.Fine;
    }

    /// <summary>Whether the sculptor may be asked for this. It is only for the person's own table, so what can't be checked is modelled.</summary>
    /// <param name="picture">A JPEG, when the person showed one.</param>
    public static async Task<bool> MayBeAskedAsync(string words, byte[]? picture)
    {
        try
        {
            return await ModerateAsync(words, picture, MimeTypes.ImageJpeg);
        }
        catch (Exception e)
        {
            // A link to the figure has its own check, which refuses when it can't run
            Log.Instance.Warning($"A wish for a figure was not checked before it was modelled: {e.GetType().Name}");
            return true;
        }
    }

    private static async Task<Verdict> AskAsync(string words, byte[] picture)
    {
        Exception? last = null;

        foreach (var reader in new[] { Reader, SecondReader })
        {
            try
            {
                IReadOnlyList<IMessagePart> parts = [new TextPart($"«{words}»"), new ImagePart(picture, Portrait.MimeType)];
                return await Emerge.Run<Verdict>(reader, new LLMContext().Add(new MessageBlock(MessageBlockRole.User, parts)), pass =>
                {
                    pass.SystemPrompt = Sculpting.Checking;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }).AsTask().WaitAsync(Longest);
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"{reader} did not check a figure: {e.GetType().Name}");
                last = e;
            }
        }

        throw new InvalidOperationException("No model checked the figure", last);
    }

    private static async Task<bool> ModerateAsync(string words, byte[]? picture, string type)
    {
        var inputs = new List<ClassificationInput>();

        if (words.Length > 0)
        {
            inputs.Add(new ClassificationInput { Text = words });
        }

        if (picture != null)
        {
            inputs.Add(new ClassificationInput { Data = picture, MimeType = type });
        }

        if (inputs.Count == 0)
        {
            return true;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync(inputs).WaitAsync(Longest);
                return Sharing.IsForEverybody(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e) when (attempt < 2)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for everybody failed: {e.GetType().Name}");
            }
        }
    }
}

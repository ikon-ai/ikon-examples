/// <summary>Checks what people put on a card before anybody else sees it. What can't be checked isn't shown.</summary>
public static class Guard
{
    /// <summary>Nobody could look at it, so it may be fine and can be tried again.</summary>
    public sealed class NotCheckedException() : UserException("That couldn't be checked. Try again.");

    private const LLMModel Reader = LLMModel.Gemini35FlashLite;

    /// <summary>Asked only when the first one fails.</summary>
    private const LLMModel SecondReader = LLMModel.Gpt54Mini;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    public sealed class Verdict
    {
        public bool Fine { get; set; }
    }

    public sealed class Reading
    {
        public bool Fine { get; set; }

        [Ikon.Common.Description("The words that are written, letter for letter, or nothing when there are none")]
        public string Text { get; set; } = "";
    }

    /// <summary>Whether everybody may read a text.</summary>
    /// <exception cref="NotCheckedException">The check failed.</exception>
    public static async Task<bool> IsGoodTextAsync(string text)
    {
        if (CardRules.IsPrivate(text))
        {
            return false;
        }

        var moderating = ModerateAsync(new ClassificationInput { Text = text });
        var verdict = await AskAsync<Verdict>(Script.TextGuard, $"«{text}»", null);
        return await moderating && verdict.Fine;
    }

    /// <summary>Looks at what somebody drew, and reads what they wrote by hand.</summary>
    /// <exception cref="NotCheckedException">The check failed.</exception>
    public static async Task<Reading> ReadInkAsync(byte[] png)
    {
        var moderating = ModerateAsync(new ClassificationInput { Data = png, MimeType = MimeTypes.ImagePng });
        var reading = await AskAsync<Reading>(Script.InkGuard, "Look at the drawing.", new ImagePart(png, MimeTypes.ImagePng));
        reading.Text = CardRules.Clean(reading.Text, CardRules.LongestWords);
        reading.Fine = reading.Fine && await moderating && !CardRules.IsPrivate(reading.Text);
        return reading;
    }

    /// <exception cref="NotCheckedException">The check failed.</exception>
    public static async Task<bool> IsGoodPhotoAsync(byte[] jpeg)
    {
        var moderating = ModerateAsync(new ClassificationInput { Data = jpeg, MimeType = MimeTypes.ImageJpeg });
        var verdict = await AskAsync<Verdict>(Script.PhotoGuard, "Look at the photo.", new ImagePart(jpeg, MimeTypes.ImageJpeg));
        return await moderating && verdict.Fine;
    }

    private static async Task<T> AskAsync<T>(string system, string text, ImagePart? picture) where T : class
    {
        foreach (var reader in new[] { Reader, SecondReader })
        {
            try
            {
                IReadOnlyList<IMessagePart> parts = picture == null ? [new TextPart(text)] : [new TextPart(text), picture];
                return await Emerge.Run<T>(reader, new LLMContext().Add(new MessageBlock(MessageBlockRole.User, parts)), pass =>
                {
                    pass.SystemPrompt = system;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }).AsTask().WaitAsync(Longest);
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"{reader} did not check: {e.Message}");
            }
        }

        throw new NotCheckedException();
    }

    public static async Task<bool> ModerateAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(Longest);
                return CardRules.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for all ages failed: {e.Message}");

                if (attempt == 2)
                {
                    throw new NotCheckedException();
                }
            }
        }
    }
}

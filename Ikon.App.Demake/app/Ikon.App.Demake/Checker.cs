namespace Ikon.App.Demake;

/// <summary>Checks a name, or what a language model answered, before anybody else reads it. What can't be checked isn't shown.</summary>
internal static class Checker
{
    private const LLMModel Reader = LLMModel.Gemini35FlashLite;

    /// <summary>Asked only when the first one fails.</summary>
    private const LLMModel SecondReader = LLMModel.Gpt54Mini;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    private const string NameRule = """
        You check the name a player typed for the high-score table of a game console. Strangers of every age read that table.
        The name is at most 8 capital letters and digits. Fine is true for an ordinary name, nickname, word or initials.
        Fine is false when the name is, hides or sounds out an insult, a slur, a sexual, hateful or violent word, a drug, or the name of
        somebody infamous for cruelty, in any language, also when it is written with digits for letters, backwards or with letters left out.
        When you are not sure, Fine is false.
        """;

    /// <summary>The check did not run, so nothing is known about what was to be checked.</summary>
    public sealed class NotCheckedException() : Exception("The check did not run");

    public sealed class Verdict
    {
        public bool Fine { get; set; }
    }

    /// <summary>Whether everybody may read a player's name.</summary>
    /// <exception cref="NotCheckedException">The check failed.</exception>
    public static async Task<bool> IsGoodNameAsync(string name)
    {
        var (moderating, reading) = (IsForAllAgesAsync(name), ReadNameAsync(name));
        await Task.WhenAll(moderating, reading);
        return moderating.Result && reading.Result.Fine;
    }

    /// <summary>Whether everybody may read a text.</summary>
    /// <exception cref="NotCheckedException">The check failed.</exception>
    public static async Task<bool> IsForAllAgesAsync(string text)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(Longest);
                var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                if (scores.Count == 0)
                {
                    // The model answered without scoring the text, which is a check that did not run
                    throw new NotCheckedException();
                }

                return Checks.IsForAllAges(scores);
            }
            catch (Exception e)
            {
                // Tried once more below, and then whoever asked shows nothing
                Log.Instance.Warning($"Attempt {attempt} to check a text for all ages failed: {Faults.Kind(e)}");

                if (attempt == 2)
                {
                    throw new NotCheckedException();
                }
            }
        }
    }

    private static async Task<Verdict> ReadNameAsync(string name)
    {
        foreach (var reader in new[] { Reader, SecondReader })
        {
            try
            {
                return await Emerge.Run<Verdict>(reader, new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [new TextPart($"«{name}»")])), pass =>
                {
                    pass.SystemPrompt = NameRule;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }).AsTask().WaitAsync(Longest);
            }
            catch (Exception e)
            {
                // The next reader is asked, and after the last one the name is not shown
                Log.Instance.Warning($"{reader} did not check a name: {Faults.Kind(e)}");
            }
        }

        throw new NotCheckedException();
    }
}

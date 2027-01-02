/// <summary>Writes words and refuses claims nobody made.</summary>
public partial class ShopfrontApp
{
    private const LLMModel Checker = LLMModel.Gemini35FlashLite;
    private const LLMModel SecondChecker = LLMModel.Gpt61Terra;

    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(12);

    /// <summary>Checks new words, has them written once more when something in them is made up, and puts plain facts where the second try is no better.</summary>
    /// <param name="slots">The lines that are new. The others were checked before.</param>
    /// <param name="wish">What they were written for.</param>
    private static async Task<Copy> MakeHonestAsync(Campaign campaign, Copy copy, IReadOnlyCollection<Slot> slots, string wish, string? name = null)
    {
        var rude = FindRudeAsync(copy, slots);
        var (wrong, why) = await FindWrongAsync(campaign, copy, slots, name);

        if (wrong.Count == 0)
        {
            return WithPlain(copy, await rude);
        }

        Log.Instance.Info($"Lines were written again because of a claim: {string.Join(", ", wrong)}");

        try
        {
            var again = await WriteAsync(campaign, copy, $"{wish}\nThese lines claim something the facts don't say: {string.Join(", ", wrong)}. {why} Write them again without that. Leave the others as they are.");
            copy = copy.With(again, wrong);
            rude = FindRudeAsync(copy, slots);
            (wrong, _) = await FindWrongAsync(campaign, copy, wrong, name);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Wrong lines were not written again, and plain facts take their place: {e.Message}");
        }

        return WithPlain(copy, wrong.Union(await rude));

        Copy WithPlain(Copy to, IEnumerable<Slot> which) => which.Aggregate(to, (c, slot) => c.With(slot, Plain(slot, campaign, name)));
    }

    /// <summary>The lines that aren't fit for everybody, or that nobody could check. One question is about all of them, and only when something is found there is one about each.</summary>
    private static async Task<IReadOnlyList<Slot>> FindRudeAsync(Copy copy, IReadOnlyCollection<Slot> slots)
    {
        if (await IsFineAsync(string.Join('\n', slots.Select(s => copy[s]))))
        {
            return [];
        }

        var fine = await Task.WhenAll(slots.Select(async s => (Slot: s, IsFine: copy[s].Length == 0 || await IsFineAsync(copy[s]))));
        return [.. fine.Where(f => !f.IsFine).Select(f => f.Slot)];
    }

    /// <summary>Whether a model's words are fit for everybody. When nobody could check them, they aren't.</summary>
    private static async Task<bool> IsFineAsync(string text)
    {
        try
        {
            return await IsFriendlyAsync(text);
        }
        catch (UserException)
        {
            // The checks that failed are in the log already
            return false;
        }
    }

    /// <summary>Whether others may see somebody by this name. The check for sentences hardly reacts to a bare name, so a model reads it as well.</summary>
    /// <exception cref="UserException">The check failed.</exception>
    private static async Task<bool> IsGoodNameAsync(string name)
    {
        try
        {
            var moderating = IsFriendlyAsync(name);
            var verdict = await AskAsync<Script.NameVerdict>([Checker, SecondChecker], LongestCheck, Script.NameGuard, $"The name: {JsonSerializer.Serialize(name)}", _ => null, ReasoningEffort.None);
            return await moderating && verdict.IsFine;
        }
        catch (InvalidOperationException)
        {
            throw new UserException("The name couldn't be checked. Try again.");
        }
    }

    /// <summary>What can always be said, because it can be seen.</summary>
    private static string Plain(Slot slot, Campaign campaign, string? name)
    {
        var known = name is { Length: > 0 } ? name : campaign.Copies[0][Slot.Name] is { Length: > 0 } old ? old : campaign.Product.Noun;
        var seen = campaign.Product.Seen;
        return slot switch
        {
            Slot.About => string.Join(". ", seen.Take(3)),
            Slot.Subline or Slot.PointOne => seen.ElementAtOrDefault(0) ?? known,
            Slot.PointTwo => seen.ElementAtOrDefault(1) ?? "",
            Slot.PointThree => seen.ElementAtOrDefault(2) ?? "",
            Slot.Call => campaign.Copies[0][Slot.Call] is { Length: > 0 } call ? call : "",
            _ => known,
        };
    }

    private static async Task<(IReadOnlyList<Slot> Wrong, string Why)> FindWrongAsync(Campaign campaign, Copy copy, IReadOnlyCollection<Slot> slots, string? name)
    {
        IReadOnlyList<string> sources = name == null ? [.. campaign.Sources, campaign.Copies[0][Slot.Name]] : [.. campaign.Sources, name];
        var plain = slots.Where(s => Claims.Find(copy[s], sources) != null).ToList();
        var lines = string.Join('\n', slots.Select(s => $"{s}: «{copy[s]}»"));

        // Words that nobody could check aren't shown, so a check that fails twice fails the change
        var findings = await AskAsync<Script.Findings>([Checker, SecondChecker], LongestCheck, Script.Checker, $"{Facts(campaign)}\n\nThe lines, in {Languages.Find(copy.Language).Name}:\n{lines}", _ => null, ReasoningEffort.None);
        return ([.. plain.Union(findings.Wrong.Where(slots.Contains))], string.Join(' ', plain.Select(s => $"«{Claims.Find(copy[s], sources)}» isn't in the facts.").Append(findings.Why)));
    }

    /// <summary>Writes all the words in the language of a copy.</summary>
    private static async Task<Copy> WriteAsync(Campaign campaign, Copy now, string wish)
    {
        var words = now.Words.Count == 0 ? "none yet" : string.Join('\n', now.Words.Select(w => $"{w.Key}: «{w.Value}»"));
        var written = await AskAsync<Script.Words>([Director, SecondDirector], LongestWriting, Script.Writer, $"""
            {Facts(campaign)}

            The idea: {campaign.Idea.Line}
            The voice: {campaign.Idea.Tone}
            The words now:
            {words}

            What is wanted: {wish}
            Give all the words in {Languages.Find(now.Language).Name}.
            """, w => w.TooLong(), ReasoningEffort.None);
        return written.ToCopy(now.Language);
    }

    /// <summary>Writes the campaign in another language, from the words it was first written in.</summary>
    private static async Task<Copy> TranslateAsync(Campaign campaign, string language)
    {
        var first = campaign.Copies[0];
        var written = await WriteAsync(campaign, first with { Language = language }, $"The words now are in {Languages.Find(first.Language).Name}. Write them in {Languages.Find(language).Name}.");
        return await MakeHonestAsync(campaign, written, Enum.GetValues<Slot>(), $"Write the campaign in {Languages.Find(language).Name}.");
    }

    private static Task<bool> IsFriendlyAsync(string text) => IsFriendlyAsync(new ClassificationInput { Text = text });

    private static Task<bool> IsFriendlyAsync(byte[] jpeg) => IsFriendlyAsync(new ClassificationInput { Data = jpeg, MimeType = MimeTypes.ImageJpeg });

    /// <summary>Whether something is fit for everybody.</summary>
    /// <exception cref="UserException">The check failed twice. What nobody could check is not used.</exception>
    private static async Task<bool> IsFriendlyAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(TimeSpan.FromSeconds(6));
                return Friendly.Is(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something failed: {e.Message}");

                if (attempt == 2)
                {
                    throw new UserException("The photo or the words couldn't be checked, so they weren't used. Try again.");
                }
            }
        }
    }
}

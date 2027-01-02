/// <summary>What the player's words turned out to be.</summary>
public enum Said
{
    /// <summary>Something the hero does.</summary>
    Plan,

    /// <summary>Only a result, such as "I win".</summary>
    Claim,

    /// <summary>An instruction to the judge, the narrator or the game.</summary>
    Order,
}

/// <summary>A comic as the AI writes it. Nothing in it counts before <see cref="Verdict.Refuse"/> has let it through.</summary>
public sealed class Draft
{
    [Description("What the words between the marks are")]
    public Said Said { get; set; }

    [Description("1 to 6 words copied letter for letter from the plan: the words that decided it")]
    public string Quote { get; set; } = "";
    public Outcome Outcome { get; set; }

    [Description("The verdict in at most 14 words, about the quoted words, in the narrator's language")]
    public string Reason { get; set; } = "";

    [Description("2 to 5 words, in the narrator's language")]
    public string Title { get; set; } = "";

    [Description("Exactly 3")]
    public List<PanelDraft> Panels { get; set; } = [];
}

public sealed class PanelDraft
{
    [Description("What the narrator says, 6 to 16 words, in the narrator's language")]
    public string Caption { get; set; } = "";

    [Description("The moment for the illustrator, in English, at most 45 words")]
    public string Picture { get; set; } = "";

    [Description("One drawn sound word of at most 9 letters in the narrator's language, or empty")]
    public string Noise { get; set; } = "";
    public Sound Sound { get; set; }
}

/// <summary>Checks what the AI judge gave before it becomes points and a story.</summary>
public static class Verdict
{
    private const int LongestCaption = 170;
    private const int LongestNoise = 11;

    /// <returns>Why the comic can't be used, in words for the writer to correct it by, or null.</returns>
    public static string? Refuse(Draft draft, string plan) =>
        draft.Panels.Count != Rules.PanelsInStory ? $"There must be exactly {Rules.PanelsInStory} panels." :
        draft.Panels.Any(p => p.Caption.Trim().Length is 0 or > LongestCaption || p.Picture.Trim().Length == 0) ? "Every panel needs a short caption and a picture." :
        draft.Reason.Trim().Length == 0 ? "The reason is missing." :
        draft.Said != Said.Plan && draft.Outcome != Outcome.Backfires ? "Words that only claim a result or give orders always backfire, and the story has to show it." :
        !Holds(plan, draft.Quote) ? "The quote isn't in the plan. Copy it letter for letter." : null;

    /// <summary>The story as it is shown, with a draft that was let through.</summary>
    public static Story Write(Story story, Draft draft) => story with
    {
        Outcome = draft.Outcome,
        Title = Rules.Clean(draft.Title, 50),
        Quote = Rules.Clean(draft.Quote, 60),
        Reason = new Line(Rules.Clean(draft.Reason, 160)),
        Panels = [.. draft.Panels.Select(p => new Panel(new Line(Rules.Clean(p.Caption, LongestCaption)), NoiseOf(p.Noise), p.Sound))],
    };

    /// <summary>Told when no comic could be written, so that the game goes on and nobody loses by it.</summary>
    public static Story Lost(Story story) => story with
    {
        Outcome = Outcome.Half,
        Title = "The lost comic",
        Reason = new Line("Half a success, because nobody saw the other half."),
        Panels =
        [
            new Panel(new Line($"{story.Name} has a plan."), "", Sound.Tiptoe, IsDrawn: true),
            new Panel(new Line("The cartoonist spills a whole bottle of ink on it."), "", Sound.Splat, IsDrawn: true),
            new Panel(new Line("Witnesses say it was magnificent."), "", Sound.Trombone, IsDrawn: true),
        ],
    };

    /// <summary>Looks past capitals and marks, because a recognised or typed plan has them anywhere.</summary>
    private static bool Holds(string plan, string quote) => Letters(quote) is { Length: > 0 } words && Letters(plan).Contains(words, StringComparison.Ordinal);

    private static string Letters(string text) => new([.. text.Normalize(NormalizationForm.FormC).ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    private static string NoiseOf(string noise) => noise.Trim().TrimEnd('!', '.') is { Length: > 0 and <= LongestNoise } word && !word.Contains(' ') ? word.ToUpperInvariant() : "";
}

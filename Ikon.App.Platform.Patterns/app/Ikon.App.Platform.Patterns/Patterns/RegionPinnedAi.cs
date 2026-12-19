namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: region-pinned-ai — see docs/patterns/region-pinned-ai.md.
// The example region below is the canonical body the doc extracts.
internal sealed class RegionPinnedAi : IPatternDemo
{
    public string Slug => "region-pinned-ai";
    public string Title => "Keeping AI calls inside a region";
    public string Category => "Platform mechanics";
    public void RenderDemo(IView view) => PatternDemoNote.RenderInfo(view, Title,
        "Server-side pattern with no UI: pinning AI calls to a data-residency region, and "
        + "checking the model actually serves it. See the source and docs/patterns/region-pinned-ai.md.");

    #region example:pattern-region-pinned-ai
    // Leaving Global out of the list is what keeps the call in the EU.
    private static readonly ModelRegion[] EuOnly = [ModelRegion.Eu];

    /// <summary>
    /// Unless the organisation's region policy is EU-only, residency is per-CLIENT: the regions
    /// are a constructor argument, so an app with a residency obligation constructs its
    /// generators rather than using the static one-shots, which run wherever the platform defaults.
    /// </summary>
    private static async Task<ImageGeneratorResult?> GenerateInEuAsync(string prompt)
    {
        const ImageGeneratorModel Model = ImageGeneratorModel.Gemini31FlashImage;

        // Ask BEFORE constructing. A model that serves no listed region makes the constructor
        // throw; checking first surfaces that at startup rather than at request time.
        var supported = ImageGenerator.GetSupportedRegions(Model);

        if (!supported.Contains(ModelRegion.Eu))
        {
            Log.Instance.Error($"{Model} serves none of the required regions — refusing to generate");
            return null;
        }

        using var generator = new ImageGenerator(Model, EuOnly);
        return await generator.GenerateAsync(prompt);
    }
    #endregion

    #region example:pattern-region-pinned-llm
    // An LLM call takes its regions on the pass. Leaving Global out of the list is what keeps it in the EU.
    private static async Task<string> AnswerInEuAsync(string question, CancellationToken ct)
    {
        const LLMModel Model = LLMModel.Claude55Sonnet;

        if (!Emerge.GetSupportedRegions(Model).Contains(ModelRegion.Eu))
        {
            throw new InvalidOperationException($"{Model} is not served in the EU");
        }

        return await Emerge.Run<string>(Model, pass =>
        {
            pass.Command = question;
            pass.Regions = [ModelRegion.Eu];
        }, ct);
    }
    #endregion

    #region example:pattern-region-pinned-outside-eu
    // The United States first, then anywhere: Global matches every region, so a model with no US
    // route still answers, from wherever it is served. Without Global such a call throws
    // RegionNotSupportedException instead.
    private static async Task<string> AnswerNearUsAsync(string question, CancellationToken ct)
    {
        return await Emerge.Run<string>(LLMModel.Claude55Sonnet, pass =>
        {
            pass.Command = question;
            pass.Regions = [ModelRegion.Us, ModelRegion.Global];
        }, ct);
    }
    #endregion
}

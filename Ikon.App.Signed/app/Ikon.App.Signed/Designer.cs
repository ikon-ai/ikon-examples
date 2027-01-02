/// <summary>Makes the front of a card from what somebody says about it.</summary>
public static class Designer
{
    private const LLMModel Thinker = LLMModel.Gemini38Flash;

    /// <summary>Another company's, for when the first one is late or refuses.</summary>
    private const LLMModel SecondThinker = LLMModel.Gpt54Mini;
    private const ImageGeneratorModel Painter = ImageGeneratorModel.GptImage26Flare;
    private const ImageGeneratorModel SecondPainter = ImageGeneratorModel.NanoBanana3;
    private const int Width = 1024;
    private const int Height = 1440;
    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan LongestPainting = TimeSpan.FromSeconds(50);

    /// <summary>The papers of a front. A title in foil can be read on each of them.</summary>
    private static readonly (string Name, string Paper, string Inside, string Foil)[] Papers =
    [
        ("deep teal", "#0B4B57", "#FFF8EA", "gold"),
        ("midnight blue", "#1C2A5E", "#FBF7EE", "silver"),
        ("forest green", "#17513A", "#FFF9E8", "gold"),
        ("plum", "#5A1F4E", "#FFF4F1", "copper"),
        ("brick red", "#8E2A22", "#FFF6E4", "gold"),
        ("aubergine", "#35204F", "#FBF6FF", "gold"),
        ("petrol", "#12455F", "#F6FAF4", "copper"),
        ("chocolate", "#4A2A1D", "#FFF5E6", "gold"),
    ];

    public sealed class Idea
    {
        [Ikon.Common.Description("False when the wish is cruel, hateful, sexual or no wish for a card at all")]
        public bool Fits { get; set; }

        [Ikon.Common.Description("Whom the card is for, as the person said it. Empty when they didn't say")]
        public string Name { get; set; } = "";
        public string Occasion { get; set; } = "";
        public string Title { get; set; } = "";

        [Ikon.Common.Description("Code of the language the person used, such as en, fi or es")]
        public string Language { get; set; } = "";
        public string Paper { get; set; } = "";

        [Ikon.Common.Description("0 joyful and bold, 1 elegant, 2 round and cute, 3 handwritten and warm")]
        public int Lettering { get; set; }
        public string Song { get; set; } = "";

        [Ikon.Common.Description("What the picture shows, in English")]
        public string Picture { get; set; } = "";
    }

    /// <param name="said">What the maker said now.</param>
    /// <param name="before">The front that they want changed, or null for a new card.</param>
    /// <returns>The front without its picture, and what to paint on it.</returns>
    /// <exception cref="UserException">There is no card in it.</exception>
    public static async Task<(Front Front, string Picture)> ThinkAsync(string said, Front? before)
    {
        var command = before == null
            ? $"The person said: «{said}»"
            : $"The card so far: for {before.Name}, because of {before.Occasion}, with the title «{before.Title}», on {PaperOf(before.Paper).Name} paper. The person first said: «{before.Said}»\nNow they want this changed: «{said}»\nKeep what they don't mention.";

        foreach (var thinker in new[] { Thinker, SecondThinker })
        {
            try
            {
                var idea = await Emerge.Run<Idea>(thinker, pass =>
                {
                    pass.SystemPrompt = Script.Designer([.. Papers.Select(p => p.Name)]);
                    pass.Command = command;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }).AsTask().WaitAsync(LongestThought);

                if (!idea.Fits)
                {
                    throw new UserException("Say who the card is for, and what for.");
                }

                var name = CardRules.Clean(idea.Name.Length > 0 ? idea.Name : before?.Name, CardRules.LongestName);

                if (name.Length == 0)
                {
                    throw new UserException("Who is it for? Say the name too.");
                }

                var paper = PaperOf(idea.Paper);
                var front = new Front(name, CardRules.Clean(idea.Occasion, 60), CardRules.Clean(idea.Title, 32), before == null ? said : $"{before.Said} {said}", idea.Language is { Length: >= 2 and <= 8 } ? idea.Language : "en",
                    paper.Paper, paper.Inside, paper.Foil, Math.Clamp(idea.Lettering, 0, 3), Styles.Find(idea.Song).Id);
                return (front with { Title = front.Title.Length == 0 ? name : front.Title }, $"{Script.Picture(idea.Picture, paper.Name)}");
            }
            catch (Exception e) when (e is not UserException)
            {
                Log.Instance.Warning($"{thinker} did not think of a front: {e.Message}");
            }
        }

        throw new UserException("That didn't work. Try again.");
    }

    /// <returns>The picture as a JPEG, or null when nobody could paint it. The front then has a plain pattern.</returns>
    public static async Task<byte[]?> PaintAsync(string picture)
    {
        foreach (var painter in new[] { Painter, SecondPainter })
        {
            try
            {
                using var generator = new ImageGenerator(painter);
                var painted = (await generator.GenerateImageAsync(new ImageGeneratorConfig { Prompt = picture, Width = Width, Height = Height, Timeout = LongestPainting }))[0];
                var jpeg = ImageUtils.EncodeJpeg(await painted.GetDataAsync(), Height, 88).Bytes;

                if (await Guard.ModerateAsync(new ClassificationInput { Data = jpeg, MimeType = MimeTypes.ImageJpeg }))
                {
                    return jpeg;
                }

                Log.Instance.Warning($"A front by {painter} is not for all ages");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"{painter} did not paint a front: {e.Message}");
            }
        }

        return null;
    }

    private static (string Name, string Paper, string Inside, string Foil) PaperOf(string nameOrColor) =>
        Papers.FirstOrDefault(p => p.Name.Equals(nameOrColor, StringComparison.OrdinalIgnoreCase) || p.Paper == nameOrColor) is { Name: not null } known ? known : Papers[0];
}

/// <summary>Measures how well the words of a song turn out. How to run it is in signed-spec.md.</summary>
public partial class SignedApp
{
    /// <summary>Writes the words of a song about this card several times, and keeps none of them.</summary>
    /// <param name="writer">The model that writes. Empty for the usual one.</param>
    [RequireRole("admin")]
    [Function(Name = "measure", Description = "Writes songs about this card with a model, and tells how it went", Visibility = FunctionVisibility.External)]
    public async Task<string> MeasureAsync(string writer = "", int times = 1)
    {
        var card = _card ?? throw new UserException("Open a card first.");
        var front = card.Front ?? throw new UserException("The card has no front yet.");
        var model = writer.Length == 0 ? Songwriter.Writer : Enum.Parse<LLMModel>(writer);
        var sources = CardRules.Sources(card);
        var told = new StringBuilder();

        await Task.WhenAll(Enumerable.Range(0, Math.Clamp(times, 1, 6)).Select(async _ =>
        {
            var clock = Stopwatch.StartNew();
            var text = new StringBuilder();

            try
            {
                var written = await Songwriter.WriteAsync(front, sources, model);
                text.AppendLine($"{clock.Elapsed.TotalSeconds:0} s, {written.Rounds} rounds, {written.Lyrics.Couplets.Count} pairs, {written.Refused.Count} refused");

                foreach (var line in written.Lyrics.InOrder())
                {
                    text.AppendLine($"  {line.Text}   [{string.Join(", ", line.From.Select(id => card.Find(id)?.Name))}]");
                }

                text.AppendLine($"  Refused: {string.Join(" | ", written.Refused)}");
            }
            catch (UserException e)
            {
                text.AppendLine($"{clock.Elapsed.TotalSeconds:0} s: {e.Message}");
            }

            lock (told)
            {
                told.Append(text);
            }
        }));
        return told.ToString();
    }
}

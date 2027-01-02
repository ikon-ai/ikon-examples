using SkiaSharp;
using Strokes = System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<int>>;

/// <summary>The Ringer at work: a model writes or draws, and plain code corrects it to the person's counted habits. It knows nothing about the game.</summary>
public static class Forger
{
    public const LLMModel Writer = LLMModel.Claude55Sonnet;

    /// <summary>Takes over when the first writer is late or fails.</summary>
    public const LLMModel SecondWriter = LLMModel.Gpt54Mini;
    public const LLMModel Artist = LLMModel.Claude55Sonnet;
    public const LLMModel SecondArtist = LLMModel.Gemini38Flash;

    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(9);
    private static readonly TimeSpan LongestDrawing = TimeSpan.FromSeconds(35);

    public sealed class Draft
    {
        [Ikon.Common.Description("Exactly 3", minArrayItems: 3)]
        public List<string> Drafts { get; set; } = [];
    }

    public sealed class Drawing
    {
        [Ikon.Common.Description("The strokes in the order in which a person would draw them")]
        public List<Stroke> Strokes { get; set; } = [];
    }

    public sealed class Stroke
    {
        [Ikon.Common.Description("Two words at most: what this line is")]
        public string Part { get; set; } = "";

        [Ikon.Common.Description("x, y, x, y ... from 0 to 1000")]
        public List<int> Points { get; set; } = [];
    }

    /// <summary>Writes as somebody. The draft nearest to their habits comes first.</summary>
    public static async Task<IReadOnlyList<string>> WriteAsync(string question, Kind kind, IReadOnlyList<Sample> samples, CancellationToken stop, LLMModel writer = Writer)
    {
        var habits = Habits.Of(Script.Typed(samples));
        var drafts = await DraftAsync(writer, kind == Kind.Say ? Script.Forger + Script.Spoken : Script.Forger, Script.Task(question, samples, kind), stop);
        return kind == Kind.Say
            ? [.. drafts.Select(Habits.Spoken).Where(d => d.Length > 0)]
            : [.. drafts.Select(habits.Wear).Where(d => d.Length > 0).OrderBy(habits.GapTo)];
    }

    /// <summary>Writes as one more guest at the table.</summary>
    public static async Task<IReadOnlyList<string>> WriteAsGuestAsync(string question, IReadOnlyList<IReadOnlyList<Sample>> table, CancellationToken stop) =>
        [.. (await DraftAsync(Writer, Script.Guest, Script.GuestTask(question, table), stop)).Select(d => Rules.Clean(d, Rules.LongestAnswer)).Where(d => d.Length > 0)];

    /// <summary>Draws as somebody. Empty when no model could.</summary>
    public static async Task<Strokes> DrawAsync(string question, Player player, CancellationToken stop)
    {
        var hand = Hand.Of(Rules.DrawingsOf(player));

        foreach (var artist in new[] { Artist, SecondArtist })
        {
            try
            {
                var drawing = await Emerge.Run<Drawing>(artist, pass =>
                {
                    pass.SystemPrompt = Script.Artist;
                    pass.Command = Script.DrawingTask(question, player, hand);
                    pass.ReasoningEffort = ReasoningEffort.None;
                }, stop).AsTask().WaitAsync(LongestDrawing, stop);
                var ink = Rules.Clean([.. drawing.Strokes.Select(IReadOnlyList<int> (s) => s.Points)]);

                if (ink.Count > 1)
                {
                    return hand.Draw(ink, Random.Shared);
                }
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"{artist} did not draw: {e.Message}");
            }
        }

        return [];
    }

    private static async Task<IReadOnlyList<string>> DraftAsync(LLMModel writer, string system, string task, CancellationToken stop)
    {
        foreach (var model in writer == Writer ? new[] { Writer, SecondWriter } : [writer])
        {
            try
            {
                var draft = await Emerge.Run<Draft>(model, pass =>
                {
                    pass.SystemPrompt = system;
                    pass.Command = task;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }, stop).AsTask().WaitAsync(LongestWriting, stop);

                if (draft.Drafts.Count > 0)
                {
                    return [.. draft.Drafts.Take(3)];
                }
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"{model} did not write: {e.Message}");
            }
        }

        return [];
    }

    /// <summary>The drawing as a picture, for the models that check it.</summary>
    public static byte[] ToPicture(Strokes ink)
    {
        const int Size = 512;
        using var bitmap = new SKBitmap(Size, Size);
        using var canvas = new SKCanvas(bitmap);
        using var pen = new SKPaint { Color = SKColors.Black, StrokeWidth = 8, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true };
        canvas.Clear(SKColors.White);

        foreach (var stroke in ink)
        {
            for (var i = 0; i + 1 < stroke.Count; i += 2)
            {
                var from = Math.Max(0, i - 2);
                canvas.DrawLine(At(stroke[from]), At(stroke[from + 1]), At(stroke[i]) + 0.1f, At(stroke[i + 1]), pen);
            }
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();

        static float At(int v) => v * Size / 1000f;
    }
}

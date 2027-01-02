/// <summary>One part of the programme: what it is called, how long it may take, and which passages of the document it is about.</summary>
/// <param name="Seconds">Its time budget. Code sets it, never a model.</param>
/// <param name="Passages">The numbers of its passages. Every turn of the segment is held to these.</param>
public sealed record Segment(string Title, int Seconds, IReadOnlyList<int> Passages);

/// <summary>What a model proposes as a running order. <see cref="RunningOrder.Prove"/> decides what of it is used.</summary>
public sealed class OrderForm
{
    [System.ComponentModel.Description("The segments of the programme, in the order they are broadcast")]
    public List<SegmentForm> Segments { get; set; } = [];
}

public sealed class SegmentForm
{
    [System.ComponentModel.Description("What the segment is called on the running order: 2 to 6 plain words taken from its passages, with no figure")]
    public string Title { get; set; } = "";

    [System.ComponentModel.Description("The numbers of the 1 to 4 passages that this segment discusses")]
    public List<int> Passages { get; set; } = [];

    [System.ComponentModel.Description("How much there is to say about it: 1 little, 2 ordinary, 3 a lot")]
    public int Weight { get; set; } = 2;
}

/// <summary>The running order. A model proposes it, and this code proves it, repairs it or replaces it, and sets every time budget.</summary>
public static class RunningOrder
{
    public static readonly IReadOnlyList<int> Lengths = [5, 10, 20];

    public const int MostPassagesInSegment = 4;
    public const int MostTitleWords = 7;

    /// <summary>No segment is shorter than this: it is the time three turns take.</summary>
    public const int ShortestSegment = 40;

    public static bool IsLength(int minutes) => Lengths.Contains(minutes);

    /// <summary>How many segments a programme of this length has when the document has enough passages.</summary>
    public static int SegmentsFor(int minutes) => minutes switch
    {
        <= 5 => 4,
        <= 10 => 6,
        _ => 10,
    };

    /// <summary>The shortest programme, however little the document has.</summary>
    public const int ShortestProgramme = 120;

    /// <summary>
    /// How long the programme is in seconds: the length that was chosen, or less when the document is too short to carry it.
    /// A second of talk needs about five letters of document, or the hosts start to go round in circles.
    /// </summary>
    public static int SecondsFor(int minutes, Source source)
    {
        var carries = source.Passages.Sum(p => p.Text.Length) / 5 / 10 * 10;
        return Math.Min(minutes * 60, Math.Max(ShortestProgramme, carries));
    }

    /// <summary>What a segment is called when the model's own title can't be used.</summary>
    public static string PartTitle(int index) => $"Part {(index + 1).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Why a title a model wrote is not shown, or null. A title is held to its passages like a spoken turn.</summary>
    public static string? WhyNotTitle(string title, Source source, IReadOnlyList<int> passages)
    {
        var words = Lines.WordCount(title);

        if (words is < 1 or > MostTitleWords || title.Length > 60 || title.Any(c => char.IsControl(c) || c is '[' or ']' or '<' or '>' or '{' or '}' or '«' or '»'))
        {
            return "it is not a short plain title";
        }

        return Lines.WhyNotSay(title, Grounding.OfSource(source.TextsOf(passages)));
    }

    /// <summary>
    /// Makes a running order that holds: every segment has 1 to 4 passages that exist, no passage is in two segments, there are at least two segments and no more than the length allows,
    /// and the budgets add up exactly to the programme's length (<see cref="SecondsFor"/>). What a model proposed is used as far as it holds. With fewer than two usable segments, <see cref="Fallback"/> takes its place.
    /// </summary>
    /// <param name="form">What a model proposed, or null when it proposed nothing.</param>
    /// <returns>The order, and whether the model's own proposal had to be repaired or replaced.</returns>
    public static (IReadOnlyList<Segment> Order, bool IsRepaired) Prove(OrderForm? form, Source source, int minutes)
    {
        var total = SecondsFor(minutes, source);

        // No more segments than the passages and the time allow: a segment takes three turns at least
        var most = Math.Min(Math.Min(SegmentsFor(minutes), source.Passages.Count), Math.Max(1, total / ShortestSegment));
        var taken = new HashSet<int>();
        var kept = new List<(string Title, List<int> Passages, int Weight)>();
        var isRepaired = false;

        foreach (var proposed in form?.Segments ?? [])
        {
            if (kept.Count >= most)
            {
                isRepaired = true;
                break;
            }

            var passages = (proposed.Passages ?? []).Where(n => source.Find(n) != null && !taken.Contains(n)).Distinct().Take(MostPassagesInSegment).ToList();
            isRepaired |= passages.Count != (proposed.Passages?.Count ?? 0);

            if (passages.Count == 0)
            {
                continue;
            }

            taken.UnionWith(passages);
            var title = Sources.CleanTitle(proposed.Title);

            if (WhyNotTitle(title, source, passages) != null)
            {
                title = "";
                isRepaired = true;
            }

            kept.Add((title, passages, Math.Clamp(proposed.Weight, 1, 3)));
        }

        if (kept.Count < Math.Min(2, most))
        {
            return (Fallback(source, minutes), true);
        }

        // A segment with more to read gets more time, and the model's weight moves that up or down
        var seconds = Budgets([.. kept.Select(k => k.Weight * Math.Sqrt(Math.Max(1, source.TextsOf(k.Passages).Sum(t => t.Length))))], total);
        return ([.. kept.Select((k, i) => new Segment(k.Title.Length > 0 ? k.Title : PartTitle(i), seconds[i], k.Passages))], isRepaired);
    }

    /// <summary>A running order that needs no model: the document's passages in their order, shared out evenly.</summary>
    public static IReadOnlyList<Segment> Fallback(Source source, int minutes)
    {
        var total = SecondsFor(minutes, source);
        var count = Math.Max(1, Math.Min(Math.Min(SegmentsFor(minutes), source.Passages.Count), total / ShortestSegment));

        // With more passages than the segments can hold, the document is read from its beginning
        var usable = Math.Min(source.Passages.Count, count * MostPassagesInSegment);
        var groups = new List<List<int>>();

        for (var i = 0; i < count; i++)
        {
            var from = i * usable / count;
            var to = (i + 1) * usable / count;
            groups.Add([.. Enumerable.Range(from + 1, to - from)]);
        }

        var seconds = Budgets([.. groups.Select(g => Math.Sqrt(Math.Max(1, source.TextsOf(g).Sum(t => t.Length))))], total);
        return [.. groups.Select((g, i) => new Segment(PartTitle(i), seconds[i], g))];
    }

    /// <summary>Shares out the programme's seconds by weight: whole seconds, none below the shortest segment where the total allows it, and a sum that is the total exactly.</summary>
    public static IReadOnlyList<int> Budgets(IReadOnlyList<double> weights, int total)
    {
        var count = weights.Count;

        if (count == 0)
        {
            return [];
        }

        var floor = Math.Min(ShortestSegment, total / count);
        var spare = total - floor * count;
        var sum = weights.Sum(w => Math.Max(0.0001, w));
        var seconds = weights.Select(w => floor + (int)Math.Floor(spare * Math.Max(0.0001, w) / sum)).ToArray();

        // What rounding down left over goes to the segments in their order
        for (var i = 0; seconds.Sum() < total; i = (i + 1) % count)
        {
            seconds[i]++;
        }

        return seconds;
    }
}

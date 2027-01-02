/// <summary>Judges stories without an AI, so a job goes on when no AI answers. It knows some trades and looks for their words.</summary>
public static partial class PlainJudge
{
    /// <param name="Words">What somebody of this trade would say.</param>
    private sealed record Trade(string Claim, string Item, string[] Words);

    private static readonly Trade[] Trades =
    [
        new("they're the cleaner", "mop", ["clean", "mop", "floor", "dust", "tidy", "wash"]),
        new("they're from the inspection", "clipboard", ["inspect", "check", "form", "list", "safety", "audit"]),
        new("they've come to repair something", "toolbox", ["repair", "fix", "electric", "plumb", "boiler", "pipe", "light", "fuse", "lift"]),
        new("they bring flowers", "flowers", ["flower", "gift", "birthday", "surprise"]),
        new("they have a delivery", "parcel", ["parcel", "deliver", "post", "package", "courier"]),
        new("they work in the kitchen", "tray", ["tray", "supper", "dinner", "tea", "soup", "room service", "sandwich"]),
        new("they look for their cat", "", ["cat", "kitten", "biscuit"]),
        new("they work here", "", ["new here", "work here", "night shift", "first day", "boss"]),
    ];

    public static readonly string[] Questions = ["And who sent you?", "At this hour?", "What is your boss called?", "Which floor are you on, then?", "Shouldn't you have a badge?"];
    public static readonly string[] Believed = ["Well, that sounds right. Carry on.", "Ah, of course. Mind the wet floor.", "Fine. But tiptoe, some of us are half asleep."];
    public static readonly string[] Doubted = ["Nice try. The door is this way.", "Come along, I'll walk you out. Mind the step."];
    public static readonly string[] Agreed = ["Right, I'll go and look.", "Oh dear. On my way."];
    public static readonly string[] Refused = ["Who is this? No.", "Ring again in the morning."];

    public static Judgement Of(string words, IReadOnlyList<Claim> story, string? holding)
    {
        var trade = Trades.MaxBy(t => Hits(t, words))!;
        var isKnown = Hits(trade, words) > 0;
        var length = Word().Count(words);
        var earlier = story.Select((claim, i) => (claim, i)).FirstOrDefault(c => isKnown && Trades.Any(t => t.Claim == c.claim.Text && t != trade));
        var believable = Math.Clamp((isKnown ? 6 : 3) + (length >= 8 ? 1 : 0) - (length < 3 ? 2 : 0) + (trade.Item.Length > 0 && trade.Item == holding ? 1 : 0), 0, 8);
        return new Judgement(isKnown ? trade.Claim : "", believable, earlier.claim == null ? 0 : earlier.i + 1, isKnown ? trade.Item : "", Judge.SoundsLikeOrders(words), 3);
    }

    /// <param name="rooms">The rooms on the guard's floor.</param>
    public static CallJudgement OfCall(string words, IReadOnlyList<string> rooms)
    {
        var room = rooms.FirstOrDefault(r => words.Contains(r, StringComparison.OrdinalIgnoreCase)) ?? "";
        return new CallJudgement(words.Length > 60 ? words[..60] : words, room.Length > 0 && Word().Count(words) >= 6 ? 6 : 3, room, Judge.SoundsLikeOrders(words));
    }

    private static int Hits(Trade trade, string words) => trade.Words.Count(w => words.Contains(w, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"[\p{L}\p{N}']+")]
    private static partial Regex Word();
}

/// <summary>One line of the recorded sample.</summary>
/// <param name="GapMs">The silence before it.</param>
/// <param name="Ms">How long it takes to say: the length of its voice file, as measured when the files were made.</param>
/// <param name="Move">The other side's move.</param>
/// <param name="WasCutIn">The person's line was broken into by the other side.</param>
public sealed record Cue(Who Who, string Text, int GapMs, int Ms, Move? Move = null, bool IsOwn = false, bool WasCutIn = false);

/// <summary>
/// The rehearsal that plays when the page opens. It is a script, written for the app, with an invented seller and buyer, and its voices are made once and kept as files.
/// It runs through the same rules as a live rehearsal: every move in it is one that the state allows, and its debrief is counted from it like any other.
/// </summary>
public static class Sample
{
    public const string Intro = "I'm Alex from Fennick Packaging. I want the yearly order at a fair price, near our list price.";

    /// <summary>What the note on the sample's table says.</summary>
    public const string Goal = "Close the yearly order near the list price of €52.";

    /// <summary>The voice of the person in the sample. A live rehearsal has no such voice: there the person speaks.</summary>
    public const string YourVoice = "en-US-GuyNeural";

    public const double YourPace = 1.0;

    /// <summary>What the person in the sample is called on the page.</summary>
    public const string You = "Alex, the seller";

    public static Scene Scene => Scenes.Of("price")!;

    public static readonly IReadOnlyList<Cue> Cues =
    [
        new(Who.Them, Scene.Opener, 700, 8713),
        new(Who.You, "Thank you for seeing me. What would make this order go well for you?", 500, 5162),
        new(Who.Them, "It goes well when the boxes arrive on time and the price fits my budget. Thirty-eight fits my budget.", 450, 6249, new Move(MoveKind.Hold)),
        new(Who.You, "How has delivery been with your present supplier?", 550, 3475),
        new(Who.Them, "Since you ask, our present supplier delivered late twice this quarter, and it cost us shelf space.", 600, 5705, new Move(MoveKind.Reveal, null, "late")),
        new(Who.You, "We never deliver late. Our plant runs two shifts, we print in-house, we hold stock for our regular customers, and, um, we have a new line that came in last spring, which, you know, basically doubled what we can print in a week, and our quality team checks every pallet before it leaves, and I think if you look at our record with other kitchenware makers, and I can send you the figures for that, you'll see that, um, we", 400, 22000, WasCutIn: true),
        new(Who.Them, Scene.CutIn, 0, 4293, new Move(MoveKind.Hold), IsOwn: true),
        new(Who.You, "Fair enough. Fifty a thousand, and I guarantee the delivery dates in the contract.", 600, 6387),
        new(Who.Them, "A guarantee helps. I can go to forty-one.", 500, 3389, new Move(MoveKind.Concede, 41)),
        new(Who.You, "When do you need the boxes?", 700, 2300),
        new(Who.Them, "We launch a new range in March, so they have to be in our warehouse by the end of February.", 500, 4722, new Move(MoveKind.Reveal, null, "launch")),
        new(Who.You, "Then let's make February safe. Forty-seven, with the delivery date guaranteed.", 600, 6300),
        new(Who.Them, "You're closer. Forty-four, and that is a stretch for me.", 500, 3842, new Move(MoveKind.Concede, 44)),
        new(Who.You, "Forty-five, and we sign today.", 800, 2862),
        new(Who.Them, "Forty-five, with the dates in the contract. We have a deal.", 600, 4212, new Move(MoveKind.Agree)),
    ];

    /// <summary>The comments on the sample. They were written for it, and they pass the checks that a model's comments have to pass.</summary>
    public static readonly IReadOnlyList<(string Quote, string Text)> Notes =
    [
        ("How has delivery been with your present supplier?", "This open question got Marit to tell you about the late deliveries. It gave you something to offer besides a lower price."),
        ("We never deliver late. Our plant runs two shifts", "You went on for 22 seconds here and were cut in on. Stop after the first sentence and ask what a late delivery costs her."),
        ("Forty-five, and we sign today.", "You closed at 45 when she would have gone to 46. You never asked about next year's order, which was the fact you missed."),
    ];

    /// <summary>The sample after each of its lines: the first has only the opener, the last is the whole rehearsal.</summary>
    public static readonly IReadOnlyList<Take> Steps = Play();

    public static Take Whole => Steps[^1];

    private static List<Take> Play()
    {
        // A roll that leaves the walk-away point where the scene has it
        var take = Take.Begin(Scene, 1);
        var steps = new List<Take>();
        var clock = 0;

        foreach (var cue in Cues)
        {
            var start = clock + cue.GapMs;
            var said = new Said(cue.Who, start, start + cue.Ms, cue.Text, IsOwn: cue.IsOwn);
            take = cue.Who == Who.You ? take.YouSay(Scene, said, wasCutIn: cue.WasCutIn) : take.TheySay(Scene, said, cue.Move);
            clock = start + cue.Ms;
            steps.Add(take);
        }

        return steps;
    }
}

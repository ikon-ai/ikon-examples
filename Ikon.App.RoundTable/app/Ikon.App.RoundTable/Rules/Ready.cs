/// <summary>The table's own lines, about no decision in particular. They are spoken once and kept as sound, so they come at once.</summary>
public static class Ready
{
    /// <summary>Said the moment a decision is put to the table, while it is being read.</summary>
    private static readonly string[] Welcomes =
    [
        "Right. Let's take this one properly.",
        "Good. Give us a moment to read it.",
        "Let's hear every side of this.",
        "All right. Nobody agree too quickly.",
        "This one deserves an argument.",
    ];

    /// <summary>Said by whoever answers the person, while their answer is being written.</summary>
    private static readonly string[][] Holds =
    [
        ["Hm. Let me test that.", "Noted. One moment.", "I heard that. Let me think."],
        ["Good, that helps. One moment.", "Right. Let me use that.", "Yes. Give me a second."],
        ["Let me put that in the sums.", "Noted. One moment.", "That matters. Let me think."],
        ["I'm glad you said that. One moment.", "Right. Let me think about who that touches.", "Noted. Give me a second."],
        ["Let me place that in the longer run.", "Noted. One moment.", "That matters later too. Let me think."],
    ];

    /// <summary>Said in place of a turn that could not be written or did not pass its checks.</summary>
    private static readonly string[][] Stock =
    [
        ["I'm not persuaded yet. Show me what happens when this goes wrong.", "I still want to see the evidence before anybody commits.", "Nothing I've heard so far removes the risk."],
        ["We'd learn more from a small trial than from another hour of talk.", "I'd rather start small and find out than wait and guess.", "Waiting has a cost too, and nobody has counted it."],
        ["I want to see the costs side by side before I move.", "Until somebody shows me the cash, I stay where I am.", "The sums have to work in a bad month too."],
        ["Ask the people this lands on. They'll notice first.", "I keep coming back to who is served by this.", "Whatever we choose, somebody has to explain it to the customer."],
        ["Think about what this commits us to years from now.", "The question is what kind of company this makes us.", "Some of this is easy to start and hard to undo."],
    ];

    /// <summary>What would change a mind, when the memo's own line for an adviser could not be used.</summary>
    private static readonly string[] Minds =
    [
        "Evidence that it holds up when things go wrong.",
        "A small trial that shows it works in practice.",
        "Numbers that work in a bad month as well as a good one.",
        "Hearing from the people it lands on.",
        "A clear view of what it commits the company to later.",
    ];

    public const string Memo = "That's enough to write down. Here is where we stand.";

    public const string Adjourned = "We'll have to stop here for now.";

    public static string Welcome(int seed) => Welcomes[Tally.Mix(seed, 3, 1) % Welcomes.Length];

    public static string Hold(Seat seat, int pick) => Holds[(int)seat][Math.Abs(pick) % Holds[(int)seat].Length];

    public static string Line(Seat seat, int pick) => Stock[(int)seat][Math.Abs(pick) % Stock[(int)seat].Length];

    public static string Mind(Seat seat) => Minds[(int)seat];

    /// <summary>Every line with every adviser who may say it, so that the tests can hold all of them to the rules for a spoken line.</summary>
    public static IEnumerable<(Seat Seat, string Words)> Everything()
    {
        foreach (var seat in Enum.GetValues<Seat>())
        {
            foreach (var words in Welcomes.Concat(Holds[(int)seat]).Concat(Stock[(int)seat]).Append(Memo).Append(Adjourned).Concat(Enum.GetValues<Kind>().Select(Topics.Spoken).Distinct()))
            {
                yield return (seat, words);
            }
        }
    }
}

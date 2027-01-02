/// <summary>The moments the voice on the intercom has a ready line for.</summary>
public enum Cue
{
    LightsOut,
    Right,
    Wrong,
    Opened,
    Solved,
    Hint,
    NoHint,
    Low,
    Won,
    Lost,
    Joined,
    Unclear,
    Brushoff,
}

/// <summary>What the voice on the intercom says by itself, and what a model may make it say.</summary>
public static class Intercom
{
    public const int LongestLine = 160;

    private static readonly Dictionary<Cue, string[]> Ready = new()
    {
        [Cue.LightsOut] = ["Good evening. The power is out and the door is locked. I would hurry.", "Lights out. The door stays shut until the breaker is thrown. The clock is all yours."],
        [Cue.Right] = ["Hm. Correct.", "Yes. Go on.", "That one, yes."],
        [Cue.Wrong] = ["No. That was twenty seconds.", "Wrong thing. Twenty seconds gone.", "Not that. The clock thanks you."],
        [Cue.Opened] = ["There is the keypad. Three digits, please.", "You found the keypad. Now, the digits."],
        [Cue.Solved] = ["One lock less. Don't get comfortable.", "That is open. The next one hides better.", "Well done. I had hoped for longer."],
        [Cue.Hint] = ["Fine. A hint, for thirty seconds.", "A hint. It costs you half a minute."],
        [Cue.NoHint] = ["No more hints for this one. Think.", "You have had your hints. Use your eyes."],
        [Cue.Low] = ["One minute. I can hear you breathing.", "Sixty seconds. It is very dark in there."],
        [Cue.Won] = ["The lights are on. You are out. I will hide things better next time.", "Power is back. The door is open. Do come again."],
        [Cue.Lost] = ["Time. The door stays shut. Shall we try again?", "That was the clock. The dark keeps you a little longer."],
        [Cue.Joined] = ["Another one in the dark. Welcome.", "More company. You each see different clues, so talk."],
        [Cue.Unclear] = ["I can't tell what that is. Closer, and hold still.", "Too dark to tell. Hold the torch on one thing."],
        [Cue.Brushoff] = ["I only watch. Ask for a hint if you must.", "You talk a lot for somebody in the dark.", "Interesting. The clock is still running."],
    };

    private static readonly string[] NeverSaid = ["prompt", "language model", "instruction", "as an ai", "system message"];

    // The digits of a code, as words. A line without a digit could still spell the code out
    private static readonly string[] Numbers = ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];

    public static string Say(Cue cue, Random random) => Ready[cue][random.Next(Ready[cue].Length)];

    /// <summary>Whether a line that a model wrote may be said: short, one line, no digit, nothing about how it is made, and none of the words that would give the open lock away.</summary>
    /// <param name="secrets">The words that would give away the lock that is open now. Each is looked for as a whole word, also with a plural ending, so that "hat" does not refuse "that".</param>
    public static bool MayBeSaid(string line, IEnumerable<string> secrets)
    {
        if (line.Length is 0 or > LongestLine || line.Any(c => char.IsDigit(c) || char.IsControl(c)))
        {
            return false;
        }

        if (NeverSaid.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return !secrets.Where(s => s.Length > 0).Any(word => Regex.IsMatch(line, $@"\b{Regex.Escape(word)}(s|es)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    /// <summary>
    /// The words that the voice must not say while a lock is open: the kind of each thing that is its answer, which is in its label too, and for the keypad every digit as a word.
    /// The clock is left out: the voice talks about the clock that is running in most of its lines, so the word gives nothing away, and refusing it would silence the voice for a whole lock.
    /// </summary>
    public static IReadOnlyList<string> Secrets(Game game) => game.Current switch
    {
        FindLock find => [.. Names([find.Target])],
        OrderLock order => [.. Names(order.Order.Skip(game.Wired.Count))],
        CodeLock => Numbers,
        _ => [],
    };

    private static IEnumerable<string> Names(IEnumerable<Thing> things) => things.Where(t => t.Kind != Kind.Clock).Select(t => Kinds.Name(t.Kind));

    /// <summary>What a model is told about the game. It holds no answer, so the model can't give one away: only clues, and only those of the person who talks to it, because the voice answers aloud to the whole table.</summary>
    /// <param name="clues">The clues of the open lock that the person who asks holds, with what the hints gave away.</param>
    public static string Facts(Game game, IReadOnlyList<string> clues)
    {
        var facts = new StringBuilder();
        facts.Append(CultureInfo.InvariantCulture, $"Things in the room: {string.Join(", ", game.Things.Select(t => t.Label))}.\n");
        facts.Append(CultureInfo.InvariantCulture, $"Locks open: {game.At} of {game.Chain.Locks.Count}. Seconds left: {Math.Round(game.Left)}. Mistakes so far: {game.Mistakes}.\n");

        if (game.Current is { } current)
        {
            facts.Append(CultureInfo.InvariantCulture, $"The lock they are at: {current.Title}. {current.Task}\nThe clues this person holds: {string.Join(' ', clues)}\nHints left for it: {game.HintsLeft}.\n");
        }

        return facts.ToString();
    }
}

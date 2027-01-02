/// <summary>
/// Understands the plain things people say to a band, so that these happen without waiting for an AI. It answers only when it knows
/// every word that matters. All other wishes go to the AI.
/// </summary>
public static partial class Words
{
    private static readonly Dictionary<string, string> StyleWords = new()
    {
        ["swing"] = "swing", ["jazz"] = "swing", ["bossa"] = "bossa", ["bossa nova"] = "bossa", ["folk"] = "folk", ["campfire"] = "folk", ["ballad"] = "ballad", ["disco"] = "disco",
        ["reggae"] = "reggae", ["funk"] = "funk", ["funky"] = "funk", ["waltz"] = "waltz", ["lullaby"] = "lullaby",
    };

    private static readonly Dictionary<string, Player> PlayerWords = new()
    {
        ["drums"] = Player.Drums, ["drum"] = Player.Drums, ["drummer"] = Player.Drums, ["bass"] = Player.Bass, ["chords"] = Player.Chords, ["horn"] = Player.Horn,
    };

    private static readonly Dictionary<string, string> SoundWords = new()
    {
        ["trumpet"] = "trumpet", ["sax"] = "sax", ["saxophone"] = "sax", ["clarinet"] = "clarinet", ["flute"] = "flute", ["guitar"] = "guitar", ["piano"] = "piano", ["electric piano"] = "epiano",
        ["vibraphone"] = "vibes", ["marimba"] = "marimba", ["kalimba"] = "kalimba", ["music box"] = "bells", ["double bass"] = "bass", ["bass guitar"] = "deep",
    };

    private static readonly Dictionary<string, Direction> Wishes = new()
    {
        ["faster"] = new(Speed: 1.15), ["slower"] = new(Speed: 0.87), ["speed up"] = new(Speed: 1.15), ["slow down"] = new(Speed: 0.87),
        ["sad"] = new(Mood: Mood.Sad), ["sadder"] = new(Mood: Mood.Sad), ["happy"] = new(Mood: Mood.Happy), ["happier"] = new(Mood: Mood.Happy),
        ["louder"] = new(Energy: 1), ["more energy"] = new(Energy: 1), ["wilder"] = new(Energy: 1), ["calmer"] = new(Energy: -1), ["quieter"] = new(Energy: -1), ["softer"] = new(Energy: -1),
        ["higher"] = new(Shift: 2), ["lower"] = new(Shift: -2),
    };

    [GeneratedRegex(@"[^\p{L}\s]")]
    private static partial Regex NotLetters { get; }

    [GeneratedRegex(@"\b(please|now|a|an|the|it|make|more|much|bit|little|play|as|like|in|style|to|do|this|be|let|lets|can|you|and|then|some|of|me|give|with|go|music|feel)\b|\s+")]
    private static partial Regex Filler { get; }

    /// <summary>What the words ask for, or null when they need more thought than this.</summary>
    public static Direction? Read(string words)
    {
        var said = NotLetters.Replace(words.ToLowerInvariant().Replace("'", ""), " ").Trim();
        said = Regex.Replace(said, @"\s+", " ");
        var core = string.Join(' ', Filler.Split(said).Where(w => w.Trim().Length > 0 && !Filler.IsMatch(w)));

        // "make it a bossa nova", "more sad"
        if (Wishes.TryGetValue(core, out var wish) || Wishes.TryGetValue(said, out wish))
        {
            return wish;
        }

        if (StyleWords.TryGetValue(core, out var style))
        {
            return new Direction(Style: style);
        }

        // "let the trumpet take it", "trumpet solo"
        if (Regex.Match(said, @"^(?:let )?(?:the )?([\p{L} ]+?) (?:take (?:it|over|the tune|the lead)|solo|leads?)$") is { Success: true } takes && Who(takes.Groups[1].Value) is { } lead)
        {
            return lead.Player == Player.Drums ? new Direction(Energy: 1, In: [Player.Drums]) : new Direction(Lead: lead.Player, Sounds: lead.Sound);
        }

        // "drums out", "no drums", "without the bass"
        if (Regex.Match(said, @"^(?:the )?([\p{L} ]+?) (?:out|off|away|stop|be quiet)$|^(?:no|without|drop|stop|mute|remove) (?:the )?([\p{L} ]+)$") is { Success: true } leaves && Who(leaves.Groups[1].Value + leaves.Groups[2].Value) is { } leaver)
        {
            return new Direction(Out: [leaver.Player]);
        }

        // "drums in", "add a flute", "bring back the bass"
        if (Regex.Match(said, @"^(?:the )?([\p{L} ]+?) (?:in|on|back)$|^(?:add|bring back|bring in) (?:the |a |some )?([\p{L} ]+)$") is { Success: true } comes && Who(comes.Groups[1].Value + comes.Groups[2].Value) is { } comer)
        {
            return new Direction(In: [comer.Player], Sounds: comer.Sound);
        }

        return null;
    }

    private static (Player Player, IReadOnlyList<string>? Sound)? Who(string word) =>
        PlayerWords.TryGetValue(word, out var player) ? (player, null) : SoundWords.TryGetValue(word, out var sound) ? (Sounds.Find(sound).Player, [sound]) : null;
}

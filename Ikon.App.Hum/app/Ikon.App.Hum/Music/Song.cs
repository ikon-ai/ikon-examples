/// <summary>A second tune that somebody hummed for a player.</summary>
public sealed record Part(Player Player, IReadOnlyList<Note> Notes);

/// <summary>How the band plays a tune. The rules make one at once, and people and the AI change it.</summary>
/// <param name="Energy">0 for very calm, 1 for usual, up to 3 for wild.</param>
/// <param name="Lead">Who plays the tune.</param>
/// <param name="IsLeadFixed">Somebody asked for this lead, so nobody else takes over between rounds.</param>
/// <param name="Out">Who does not play.</param>
/// <param name="Enters">The round in which each player comes in, 0 for the first, in the order of <see cref="Player"/>.</param>
/// <param name="Sounds">Instruments that differ from the style's own.</param>
/// <param name="Chords">Wished chords, bar by bar, by their names in the key.</param>
public sealed record Plan(string Style, int Energy, Player Lead, bool IsLeadFixed, IReadOnlyList<Player> Out, IReadOnlyList<int> Enters, IReadOnlyList<string> Sounds, IReadOnlyList<string> Chords)
{
    public static Plan For(Tune tune) => new(Styles.For(tune).Id, 1, Player.Horn, false, [], [0, 0, 0, 0, 1], [], []);

    /// <summary>What a player plays: what somebody asked for, else what the style names, else the player's first instrument.</summary>
    public Sound SoundOf(Player player) =>
        Sounds.Concat(Styles.Find(Style).Sounds.Reverse()).Select(global::Sounds.Find).FirstOrDefault(s => s.Player == player) ?? global::Sounds.All.First(s => s.Player == player);
}

/// <summary>Everything about a piece of music, small enough to keep as text.</summary>
public sealed record Song(string Name, Tune Tune, Plan Plan, IReadOnlyList<Part> Parts)
{
    /// <summary>A song as the band plays it at once, before anybody has thought about it.</summary>
    public static Song From(Tune tune)
    {
        var plan = Plan.For(tune);
        var style = Styles.Find(plan.Style);
        return new Song("", TuneRules.Rebar(tune, style.Meter), plan, []);
    }
}

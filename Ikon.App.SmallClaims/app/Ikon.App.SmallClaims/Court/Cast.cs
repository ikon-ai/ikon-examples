/// <param name="Id">A voice of Azure Speech.</param>
/// <param name="Pitch">1 is the voice as it is.</param>
/// <param name="Pace">How fast they speak, whatever the pitch.</param>
public sealed record Voice(string Id, double Pitch = 1, double Pace = 1);

/// <param name="Key">What the picture in frontend-node/src/lib/smallclaims calls them.</param>
/// <param name="Manner">Who they are, for the AI that writes what they say.</param>
public sealed record Character(string Key, string Name, string Manner, Voice Voice);

/// <summary>Everybody who works at the court, and the puppets that fill empty seats.</summary>
public static class Cast
{
    public static readonly Character Judge = new("judge", "Judge Crumble",
        "Judge Crumble, a round, weary felt judge in a cotton-wool wig who has been promised lunch for hours. Dry, brief and fair, he measures everything in sandwiches and wants this over before the soup goes cold. He is fond of everybody in the room",
        new("en-US-BrianMultilingualNeural", Pitch: 0.9, Pace: 0.98));

    public static readonly Character Puff = new("puff", "Sir Percival Puff",
        "Sir Percival Puff, a pompous barrister with a monocle and a moustache like a feather duster. He speaks as if every crumb were a constitutional matter, loves long words, says 'I put it to you' when he asks a question and at no other time, and is outraged on his client's behalf. He is grand, never nasty",
        new("en-US-ChristopherMultilingualNeural", Pitch: 0.88, Pace: 0.96));

    public static readonly Character Sly = new("sly", "Ms. Fennel Sly",
        "Ms. Fennel Sly, a sly fox of a lawyer in a green jacket. She is quiet, quick and amused, asks innocent little questions that are traps, and enjoys a loophole more than a win. She teases arguments and is charming to people",
        new("en-US-AvaMultilingualNeural", Pitch: 1.03, Pace: 1.06));

    /// <summary>Sit in for a side that nobody has taken.</summary>
    public static readonly Character Sock = new("sock", "Sock", "Sock, a striped sock puppet who is certain about everything and has a grandmother for every occasion", new("en-US-AndrewMultilingualNeural", Pitch: 1.2, Pace: 1.08));

    public static readonly Character Mitten = new("mitten", "Mitten", "Mitten, a red mitten puppet who is polite, stubborn and keeps receipts for things that have none", new("en-US-AmandaMultilingualNeural", Pitch: 1.12, Pace: 1.04));

    /// <summary>Types everything, and says nothing.</summary>
    public const string Reporter = "Dot";

    /// <summary>Sit in the jury box when too few friends do.</summary>
    public static readonly IReadOnlyList<string> Jurors = ["Mrs. Thimble", "Old Spool", "Pin"];

    /// <summary>The pages that play the court's voices: the big screens when a room has any, so that a table full of phones doesn't echo, and every page otherwise. A page whose sound is off plays nothing, and the phones stay quiet even when every big screen's sound is off.</summary>
    public static IReadOnlyList<int> Ears(IReadOnlyList<(int Client, bool IsStage, bool HasSound)> pages) =>
        [.. (pages.Any(p => p.IsStage) ? pages.Where(p => p.IsStage) : pages).Where(p => p.HasSound).Select(p => p.Client)];

    public static Character LawyerOf(Side side) => side == Side.Claim ? Puff : Sly;

    public static Character HouseOf(Side side) => side == Side.Claim ? Sock : Mitten;

    /// <returns>Whether a name belongs to somebody of the court, so that no person can speak as the judge.</returns>
    public static bool IsTaken(string name) =>
        new[] { Judge.Name, Puff.Name, Sly.Name, Sock.Name, Mitten.Name, Reporter, "Judge", "The Judge", "Crumble", "Puff", "Sly" }.Concat(Jurors).Any(n => Words.IsSameName(n, name));
}

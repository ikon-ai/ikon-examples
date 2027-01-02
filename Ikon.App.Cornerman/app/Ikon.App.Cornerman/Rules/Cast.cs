/// <param name="Id">A voice of Azure Speech that speaks every language here.</param>
/// <param name="Pitch">1 is the voice as it is. A frog is higher, and a walrus lower.</param>
/// <param name="Pace">How fast they speak, whatever the pitch.</param>
public sealed record Voice(string Id, double Pitch = 1, double Pace = 1);

/// <param name="Weight">Heavier ones hit harder and fly less far.</param>
/// <param name="Speed">How fast they walk, and how quickly they wind up an attack.</param>
/// <param name="Lungs">How fast their breath comes back.</param>
/// <param name="Wits">How often they see for themselves what to do, 0 to 1.</param>
/// <param name="Stubborn">How often they know better than a coach they don't trust, 0 to 1.</param>
/// <param name="Likes">The attacks they choose when nobody tells them anything.</param>
/// <param name="Manner">Who they are, for the AI that writes what they say.</param>
/// <param name="Voice">How they sound.</param>
public sealed record Creature(string Kind, string Name, string Animal, double Weight, double Speed, double Lungs, double Wits, double Stubborn, IReadOnlyDictionary<Move, double> Likes, string Manner, Voice Voice);

/// <summary>Everybody who wrestles here. The bodies are in frontend-node/src/lib/cornerman/scene/creatures.ts under the same kinds.</summary>
public static class Cast
{
    public static readonly IReadOnlyList<Creature> All =
    [
        new("hippo", "Gumbo", "hippo", Weight: 1.12, Speed: 0.94, Lungs: 1.0, Wits: 0.3, Stubborn: 0.10,
            new Dictionary<Move, double> { [Move.Belly] = 3, [Move.Grab] = 2, [Move.Tickle] = 1, [Move.Pie] = 1, [Move.Roll] = 1 },
            "a gentle, dreamy hippo who loves naps and cake, wants to be brave, and gets shy when somebody shouts too much", new("en-US-BrianMultilingualNeural", Pitch: 0.9, Pace: 0.95)),
        new("frog", "Pogo", "frog", Weight: 0.9, Speed: 1.16, Lungs: 1.05, Wits: 0.38, Stubborn: 0.24,
            new Dictionary<Move, double> { [Move.Belly] = 1, [Move.Grab] = 0.6, [Move.Tickle] = 2, [Move.Pie] = 1.4, [Move.Roll] = 3 },
            "a tiny-hearted, big-mouthed frog who believes he is a world champion, talks fast and brags, and is secretly thankful", new("en-US-AndrewMultilingualNeural", Pitch: 1.22, Pace: 1.12)),
        new("walrus", "Bernard", "walrus", Weight: 1.2, Speed: 0.86, Lungs: 0.88, Wits: 0.34, Stubborn: 0.3,
            new Dictionary<Move, double> { [Move.Belly] = 2.4, [Move.Grab] = 3, [Move.Tickle] = 0.5, [Move.Pie] = 1, [Move.Roll] = 0.6 },
            "an old-fashioned walrus gentleman with a grand moustache who was a champion long ago, is polite and proud, and hates being rushed", new("en-US-ChristopherMultilingualNeural", Pitch: 0.86, Pace: 0.92)),
        new("bird", "Twiggy", "ostrich", Weight: 0.88, Speed: 1.2, Lungs: 1.1, Wits: 0.4, Stubborn: 0.06,
            new Dictionary<Move, double> { [Move.Belly] = 0.8, [Move.Grab] = 0.6, [Move.Tickle] = 3, [Move.Pie] = 2.4, [Move.Roll] = 0.6 },
            "a nervous, very polite ostrich who panics in full sentences, apologises to everybody, and is astonished whenever something works", new("en-US-AvaMultilingualNeural", Pitch: 1.16, Pace: 1.12)),
        new("yak", "Olga", "yak", Weight: 1.16, Speed: 0.9, Lungs: 0.96, Wits: 0.32, Stubborn: 0.16,
            new Dictionary<Move, double> { [Move.Belly] = 2.6, [Move.Grab] = 1.6, [Move.Tickle] = 0.8, [Move.Pie] = 0.8, [Move.Roll] = 2 },
            "a calm, dry yak from the mountains with hair over her eyes who says little, means it, and laughs very low", new("en-US-AmandaMultilingualNeural", Pitch: 0.84, Pace: 0.92)),
    ];

    public static Creature Of(string kind) => All.FirstOrDefault(c => c.Kind == kind) ?? All[0];
}

/// <summary>Words that are always ready, so that common moments cost nothing and come at once. The voices for them are in private/voices, made by scripts/voices.py.</summary>
public static class Lines
{
    /// <param name="Topic">Tells the lines of one person apart.</param>
    /// <param name="When">Whether there is a reason to say it now.</param>
    public sealed record Ask(int Who, string Topic, Need Need, string Words, Func<World, bool>? When = null);

    /// <summary>What people ask for. The first one is how every world begins.</summary>
    public static IReadOnlyList<Ask> Asks { get; } =
    [
        new(Cast.Pim, "rain", Need.Rain, "Hello up there! It's Pim. My field is thirsty. Could you spill something?", w => Prayers.DryField(w) >= 0),
        new(Cast.Pim, "brother", Need.Talk, "My brother ate my pie. The whole pie. What do I do with him?", w => w.Find(Cast.Pim).Likes[Cast.Odd] < 0),
        new(Cast.Pim, "next", Need.Talk, "I have done everything on my list. Tell me one more thing to do, and I'll do exactly that.", w => w.Find(Cast.Pim).Vow == null),
        new(Cast.Odd, "rock", Need.MoveRock, "If there is anybody up there, move a rock. I'm only asking to prove a point.", w => w.Things.Any(t => t.Kind == Kind.Rock)),
        new(Cast.Odd, "pie", Need.Talk, "My brother won't talk to me. It was one pie. I'm asking the wind, not you.", w => w.Find(Cast.Odd).Likes[Cast.Pim] < 0),
        new(Cast.Bruna, "pot", Need.Fish, "Twelve mouths and one sad turnip! Throw me something I can boil!", w => w.Food < 16),
        new(Cast.Bruna, "soup", Need.Talk, "I made soup for a hundred. There are twelve of us. What do I say to them?"),
        new(Cast.Tilo, "cloud", Need.MoveCloud, "Excuse me. That cloud is looking at me. Could you move it along?", w => w.Clouds.Any(c => c.HeldBy.Length == 0)),
        new(Cast.Tilo, "quiet", Need.Talk, "It is very quiet today. Did I do something?"),
        new(Cast.Kip, "star", Need.Star, "Can I have a star? A small one. I would look after it."),
        new(Cast.Kip, "sea", Need.Talk, "Why doesn't the sea fall off at the bottom?"),
        new(Cast.Mab, "speak", Need.Talk, "Speak up, dear! I can hear you breathing!"),
        new(Cast.Mab, "knees", Need.Talk, "My knees say rain. What do yours say?"),
        new(Cast.Fenna, "hair", Need.Talk, "I did something new with my hair. You may say something now."),
        new(Cast.Barlo, "sign", Need.Talk, "If I should get up and work today, say nothing at all."),
        new(Cast.Barlo, "fish", Need.Fish, "I would go fishing, but it's such a long way down to the sea. Could one come here?"),
        new(Cast.Nettle, "rule", Need.Talk, "We have eleven rules. I feel there should be twelve. What is the twelfth?"),
        new(Cast.Juno, "dark", Need.Star, "I have half a song. It needs one more star.", w => w.IsDark(w.Land.Village) || w.Hour > 16),
        new(Cast.Juno, "wren", Need.Talk, "Suppose somebody liked somebody who builds houses. What would that somebody say?"),
        new(Cast.Wren, "tree", Need.Tree, "I used the last good tree. Sorry. Could I have another?"),
        new(Cast.Wren, "build", Need.Talk, "I have wood left over. What should it be?"),
        new(Cast.Sorrel, "deal", Need.Fish, "Throw me a fish and I'll be good until Thursday. That's my first offer."),
        new(Cast.Sorrel, "secret", Need.Talk, "I'll tell you a secret if you tell me one first."),
    ];

    private static readonly Dictionary<string, string> Short = new()
    {
        ["pim.thanks"] = "It worked! I asked and it worked! I'll ask for something bigger!",
        ["odd.thanks"] = "Wind. That was wind. Strong wind.",
        ["bruna.thanks"] = "Look at that! The sky opened and gave me a mountain of it!",
        ["tilo.thanks"] = "Thank you. That was quick. Why was it so quick?",
        ["kip.thanks"] = "You did it! Can you do it again but bigger?",
        ["mab.thanks"] = "Very nice, dear. I asked for a chair, but this is nice too.",
        ["fenna.thanks"] = "For me? You shouldn't have. Well. You should.",
        ["barlo.thanks"] = "That's my work done for the day, then.",
        ["nettle.thanks"] = "Noted. Rule thirteen: ask, and wait politely.",
        ["juno.thanks"] = "Oh. Now I have to write a happy one.",
        ["wren.thanks"] = "Oh. Thank you. Sorry.",
        ["sorrel.thanks"] = "Deal. I didn't say which Thursday.",
        ["pim.lifted"] = "I'm flying! Do I steer?",
        ["odd.lifted"] = "I am not flying. I'm falling very slowly. Upwards.",
        ["bruna.lifted"] = "Careful! There's a lot of me!",
        ["tilo.lifted"] = "I knew it. I knew it would be today.",
        ["kip.lifted"] = "Higher! Higher! I can see everybody's hair!",
        ["mab.lifted"] = "Ooh. Has somebody moved the ground?",
        ["fenna.lifted"] = "Slower, please, so they can all see me.",
        ["barlo.lifted"] = "This is the only way to travel.",
        ["nettle.lifted"] = "There is a rule against this! There will be, in a minute!",
        ["juno.lifted"] = "So this is what the birds keep quiet about.",
        ["wren.lifted"] = "Sorry. Am I heavy?",
        ["sorrel.lifted"] = "Twice around the world and we're even!",
    };

    public static string Key(int who, string topic) => $"{Cast.Of(who).Name.ToLowerInvariant()}.{topic}";

    /// <summary>The words of a ready line, or null when nobody has them.</summary>
    public static string? Words(string key) => Short.GetValueOrDefault(key) ?? Asks.FirstOrDefault(a => Key(a.Who, a.Topic) == key)?.Words;

    public static IEnumerable<string> Keys => [.. Asks.Select(a => Key(a.Who, a.Topic)), .. Short.Keys];
}

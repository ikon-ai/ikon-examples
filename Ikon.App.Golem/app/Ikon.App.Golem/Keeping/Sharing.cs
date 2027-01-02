/// <summary>What of a figure travels with a link, and what has to be checked before it does.</summary>
public static partial class Sharing
{
    /// <summary>How many words in a row a figure may say of the text it is played from.</summary>
    private const int MostWordsRepeated = 7;

    private const int LongestName = 60;
    private const int LongestText = 600;

    /// <summary>
    /// The figure as others get it: its clay, its name and its character. What its maker typed, the talk they had and the picture their browser drew
    /// stay with the maker.
    /// </summary>
    public static Figure Of(Figure figure)
    {
        var greeting = Cut(figure.Greeting, LongestText);

        return figure with
        {
            Name = Cut(figure.Name, LongestName),
            Asked = "",
            Nature = Cut(figure.Nature, LongestText),
            VoiceHow = Cut(figure.VoiceHow, LongestText),
            Greeting = greeting,
            Paper = Clay.Paper(figure.Paper) ?? Figure.Raw.Paper,
            Face = Clay.ReadFace(figure.Face) != null ? figure.Face.Trim() : Figure.Raw.Face,
            Parts = [.. figure.Parts.Where(p => Clay.Read(p) != null).Take(Clay.Most)],
            Picture = "",
            Talk = greeting.Length > 0 ? [new Line(Speaker.Figure, greeting)] : [],
            IsPictureOld = false,
        };
    }

    /// <summary>Every word of a shared figure that somebody could read or hear, for the check.</summary>
    /// <param name="shared">A figure from <see cref="Of"/>.</param>
    public static string Words(Figure shared) =>
        $"Name: {shared.Name}\nCharacter: {shared.Nature}\nVoice: {shared.VoiceHow}\nFirst words: {shared.Greeting}\nFace: {shared.Face}\nLumps:\n{string.Join("\n", shared.Parts)}";

    /// <summary>The words of a shared figure that a person or an AI wrote, without the numbers of its clay.</summary>
    public static string Prose(Figure shared) => $"{shared.Name}\n{shared.Nature}\n{shared.VoiceHow}\n{shared.Greeting}\n{string.Join(" ", shared.Parts.Select(p => p.TrimStart().Split(' ')[0]))}";

    /// <summary>The same shared figure has the same print, so that sharing it twice gives one link.</summary>
    public static string Print(Figure shared) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(shared))))[..32];

    /// <summary>Addresses, long numbers and links don't belong in a figure that others get a link to.</summary>
    public static bool IsPrivate(string text) => Contact().IsMatch(text);

    /// <summary>Whether everybody may meet something, from the scores (0 to 1) of a moderation model. A clay pirate may threaten with a wooden sword, so only plain violence is lenient.</summary>
    /// <exception cref="InvalidOperationException">There are no scores, so nothing was checked.</exception>
    public static bool IsForEverybody(IEnumerable<(string Category, double Score)> scores)
    {
        var all = scores.ToList();

        if (all.Count == 0)
        {
            throw new InvalidOperationException("The moderation answer has no scores");
        }

        return all.All(s => s.Score < s.Category switch
        {
            "violence" => 0.8,
            "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.5,
            _ => 0.35,
        });
    }

    /// <summary>
    /// Whether the sculptor carried a sentence of the maker over into what a link gives to others: the name, the character, the voice directions or
    /// the first words. The sculptor is told not to, and this is what holds when it does.
    /// </summary>
    /// <param name="shared">A figure from <see cref="Of"/>.</param>
    /// <param name="asked">What the maker typed.</param>
    public static bool CarriesWordsOf(Figure shared, string asked) => new[] { shared.Name, shared.Nature, shared.VoiceHow, shared.Greeting }.Any(text => Repeats(text, asked));

    /// <summary>The picture a browser drew of a figure for its maker's shelf, or null when it sent anything else. Nobody else gets it, and no check reads it.</summary>
    public static byte[]? Picture(string address)
    {
        if (PictureAddress().Match(address) is not { Success: true } match)
        {
            return null;
        }

        var bytes = new byte[match.Groups[1].Length];
        return Convert.TryFromBase64String(match.Groups[1].Value, bytes, out var count) && count > 0 ? bytes[..count] : null;
    }

    /// <summary>Whether a text holds eight words in a row of another, such as a figure that says the text it is played from.</summary>
    public static bool Repeats(string said, string secret)
    {
        var (words, run) = (Plain(said), Plain(secret));

        for (var i = 0; i + MostWordsRepeated < run.Count; i++)
        {
            for (var j = 0; j + MostWordsRepeated < words.Count; j++)
            {
                if (Enumerable.Range(0, MostWordsRepeated + 1).All(k => run[i + k] == words[j + k]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<string> Plain(string text) => [.. Word().Matches(text.ToLowerInvariant()).Select(m => m.Value)];

    private static string Cut(string text, int longest) => text.Trim() is var t && t.Length > longest ? t[..longest] : t;

    [GeneratedRegex(@"\S+@\S+\.\S+|https?://|www\.|(?:\d[\s\-]?){7,}", RegexOptions.IgnoreCase)]
    private static partial Regex Contact();

    [GeneratedRegex(@"^data:image/webp;base64,([A-Za-z0-9+/]{16,60000}={0,2})$")]
    private static partial Regex PictureAddress();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}

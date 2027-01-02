using System.Globalization;

/// <summary>What a person may type as a name or a message, cut to what the room shows.</summary>
public static class Typed
{
    public const int LongestName = 24;
    public const int LongestTitle = 60;
    public const int LongestMessage = 4000;
    public const int LongestIdea = 500;

    /// <summary>One line without control or direction characters, cut to its longest. Null when nothing is left.</summary>
    public static string? Line(string? typed, int longest = LongestName)
    {
        var plain = new StringBuilder();

        foreach (var letter in typed ?? "")
        {
            // Direction marks can make a name read as another one. The joiner stays, because emoji are built with it.
            if (CharUnicodeInfo.GetUnicodeCategory(letter) == UnicodeCategory.Format && letter != '\u200D')
            {
                continue;
            }

            plain.Append(char.IsControl(letter) || char.IsWhiteSpace(letter) ? ' ' : letter);
        }

        var line = string.Join(' ', plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return Cut(line, longest) is { Length: > 0 } cut ? cut : null;
    }

    /// <summary>A text cut to its longest without splitting a character in two.</summary>
    public static string Cut(string text, int longest)
    {
        if (text.Length <= longest)
        {
            return text;
        }

        return text[..(char.IsHighSurrogate(text[longest - 1]) ? longest - 1 : longest)].TrimEnd();
    }
}

/// <summary>A short name for a room or a person where the id itself must not be written: the id of a room is the only key to it.</summary>
public static class Tag
{
    public static string Of(string id, int length = 10) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..length].ToLowerInvariant();
}

/// <summary>What is deleted when a person deletes their data, and how long things are kept.</summary>
public static class Forgetting
{
    /// <summary>A room is deleted when nobody has opened it or said anything in it for this long.</summary>
    public static readonly TimeSpan KeptUnused = TimeSpan.FromDays(90);

    /// <summary>
    /// Whether a line is deleted with a person's data. That is so for their own messages, and for what the AI said to them or about
    /// a thing they asked for, because it often repeats their words. What they say after the deletion stays.
    /// </summary>
    public static bool Takes(RoomLine line, string userId, DateTimeOffset deletedAt) =>
        (line.UserId ?? line.About) == userId && line.Since <= deletedAt;

    /// <summary>
    /// Whether something that began at one time is dropped because its person deleted their data at another. A check
    /// takes a while, so a message, a name, an answer or a version can finish its check after the deletion: it began
    /// before it, and goes.
    /// </summary>
    /// <param name="deletedAt">When the person last deleted their data, or null when they never did.</param>
    public static bool Drops(DateTimeOffset began, DateTimeOffset? deletedAt) => deletedAt is { } at && began <= at;

    /// <summary>Whether a made thing is deleted with a person's data. That is so for the things they asked for before the deletion.</summary>
    public static bool Takes(Document made, string userId, DateTimeOffset deletedAt) =>
        made.UserId == userId && made.Created <= deletedAt;
}

/// <summary>Who sees what is not checked yet.</summary>
public static class Watching
{
    /// <summary>What the AI is still writing is not checked, so only the person who asked for it watches it being written.</summary>
    public static bool SeesUnfinished(Document made, string? viewer) => viewer is not null && made.Maker == viewer;

    /// <summary>A message that waits for its check, or did not pass it, is shown to the person who wrote it and to nobody else.</summary>
    public static bool SeesWaiting(Waiting message, string? viewer) => viewer is not null && message.UserId == viewer;
}

/// <summary>Why a version was made, in words of the app's own: the note is kept with the version, and people's words are not.</summary>
public static class Notes
{
    public const string Made = "Made";
    public const string Written = "Written";
    public const string Revised = "Revised";
    public const string Painter = "Improved by the painter";

    public static string Followed(int messages) => messages == 1 ? "Followed 1 message" : $"Followed {messages} messages";

    /// <summary>What people said to steer a thing, read from the room's messages by their ids. A deleted message is not there any more.</summary>
    public static IReadOnlyList<string> Words(IEnumerable<string> lineIds, IReadOnlyList<RoomLine> lines) =>
        [.. lineIds.Select(id => lines.FirstOrDefault(l => l.Id == id && l.Kind == LineKind.Person)?.Text).OfType<string>()];
}

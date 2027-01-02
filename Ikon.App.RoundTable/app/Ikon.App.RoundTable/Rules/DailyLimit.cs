/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A decision put to the table.</summary>
    Debate,

    /// <summary>One press of the button to talk, which a recognizer turns into words.</summary>
    Talk,

    /// <summary>Something a model writes or reads: a turn, the reading of a decision, a memo. Its safety check is part of it.</summary>
    Thought,

    /// <summary>A line that is spoken once and not kept, because a model wrote it.</summary>
    Line,

    /// <summary>A memo that is given a link.</summary>
    Share,
}

/// <summary>How much one person gets in a day of each thing that costs money. A working day at the table stays below these limits.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Debate => 20,
        Costly.Talk => 120,
        Costly.Thought => 600,
        Costly.Line => 500,
        _ => 20,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Talk => "The microphone isn't ready. Try again in a moment, or type.",
        Costly.Share => "A link can't be made right now. Try again in a moment.",
        _ => "The table can't sit right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Debate => "The table has sat twenty times for you today. It sits again tomorrow.",
        Costly.Talk => "The microphone has listened enough for today. You can still type.",
        Costly.Share => "That's enough links for today.",
        _ => "The advisers have said all they had for today. They sit again tomorrow.",
    };
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"roundtable forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be the id of a memo at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: > 0 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
}

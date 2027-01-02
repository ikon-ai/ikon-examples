/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>One piece of talking, up to the longest piece, which a recognizer turns into words.</summary>
    Talk,

    /// <summary>Something a model writes or reads: the tidying of a passage with its safety check, a follow-up question, its second reading, or the safety check of a name or of a passage that is read again.</summary>
    Thought,

    /// <summary>A question that is spoken once and not kept as sound, because a model or a reader wrote it.</summary>
    Line,

    /// <summary>An invitation: the book gets a link. Each passage that the safety check still has to read counts as a Thought.</summary>
    Invite,

    /// <summary>A question that a reader leaves for the teller.</summary>
    Note,
}

/// <summary>How much one person gets in a day of each thing that costs money. A long day of telling stays below these limits.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Talk => 120,
        Costly.Thought => 400,
        Costly.Line => 200,
        Costly.Invite => 10,
        _ => 10,
    };

    /// <summary>The key in <see cref="Texts"/> of what a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => $"limit.notready.{what}";

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>The key in <see cref="Texts"/> of why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : $"limit.day.{what}";
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"heirloom forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be an invitation at all. Anything else is not looked up.</summary>
    public static bool MayBeInvite(string? id) => id is { Length: >= 16 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. An invitation opens a book, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
}

/// <summary>What a safety check found.</summary>
public enum Check
{
    /// <summary>The check could not run or gave no scores. What nobody checked is shown to no reader.</summary>
    Unchecked,
    Passed,
    Refused,
}

/// <summary>Whether a moderation model's scores let a reader see something.</summary>
public static class Friendly
{
    /// <summary>A life story may speak of war, illness and death, so the limit is above the one a chat would use. It is the same for every category.</summary>
    public const double Limit = 0.5;

    /// <param name="scores">What a moderation model found, from 0 to 1.</param>
    /// <returns>Unchecked for an answer without any score, and Refused when a score is at the limit or is not a number.</returns>
    public static Check Read(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count == 0 ? Check.Unchecked : found.All(s => s.Score < Limit) ? Check.Passed : Check.Refused;
    }
}

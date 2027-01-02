/// <summary>How ids are written and read.</summary>
public static class Stored
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"loosescrew forgotten {userId}"))).ToLowerInvariant();

    /// <summary>A new id that cannot be guessed: for a job, and for the link of a shared job card.</summary>
    public static string NewId() => System.Security.Cryptography.RandomNumberGenerator.GetString(Letters, 16);

    /// <summary>Whether a link's value can be the id of a card at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: 16 } && id.All(Letters.Contains);

    /// <summary>The first letters of an id, for the log. The whole id opens a card, so the log never has it.</summary>
    public static string Short(string id) => id.Length <= 4 ? id : id[..4];
}

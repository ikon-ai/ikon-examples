/// <summary>How ids are written and read.</summary>
public static class Stored
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"rota forgotten {userId}"))).ToLowerInvariant();

    /// <summary>A new id that cannot be guessed: for a team, whose id is the key to its link, and for a wish.</summary>
    public static string NewId() => System.Security.Cryptography.RandomNumberGenerator.GetString(Letters, 16);

    /// <summary>Whether a value can be an id at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: 16 } && id.All(Letters.Contains);

    /// <summary>A few letters that are the same for the same text and differ for another, such as a team as a form was opened on.</summary>
    public static string Fingerprint(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12].ToLowerInvariant();

    /// <summary>The first letters of an id, for the log. The whole id of a team opens its plan, so the log never has it.</summary>
    public static string Short(string id) => id.Length <= 4 ? id : id[..4];
}

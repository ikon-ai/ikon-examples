/// <summary>How ids are written and read.</summary>
public static class Stored
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"papertrail forgotten {userId}"))).ToLowerInvariant();

    /// <summary>A new id that cannot be guessed: for a report, a receipt, and the link an approver opens.</summary>
    public static string NewId() => System.Security.Cryptography.RandomNumberGenerator.GetString(Letters, 16);

    /// <summary>Whether a value can be an id at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: 16 } && id.All(Letters.Contains);

    /// <summary>A fingerprint of a report exactly as it was sent. An approver's page gets it with the report and gives it back with the decision, so a decision is only ever for what that page showed.</summary>
    public static string Print(string sent) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sent))).ToLowerInvariant()[..24];

    /// <summary>The first letters of an id, for the log. The whole id of a link opens a report, so the log never has it.</summary>
    public static string Short(string id) => id.Length <= 4 ? id : id[..4];
}

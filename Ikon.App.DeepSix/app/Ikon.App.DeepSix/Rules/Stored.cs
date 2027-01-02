/// <summary>How a mission and a log are written in the database. Whatever changes here must still read the rows that are there.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"deepsix forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be the id of a log or a mission at all. Anything longer is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: > 0 and <= 40 };

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
}

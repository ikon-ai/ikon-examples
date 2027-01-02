/// <summary>How ids are written where they must not be read back.</summary>
public static class Stored
{
    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"blackout forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be the name of a room at all. Anything else gets no room.</summary>
    public static bool MayBeRoom(string? room) => room is { Length: >= 6 and <= 40 } && room.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9');
}

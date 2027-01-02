namespace Ikon.App.Demake;

/// <summary>What the log may say about something that went wrong.</summary>
internal static class Faults
{
    /// <summary>The kind of error and never its message, which can repeat words a person typed or a model wrote.</summary>
    public static string Kind(Exception error) => error is AggregateException { InnerException: { } inner } ? Kind(inner) : error.GetType().Name;

    /// <summary>Stands for a room in the log. The room's own name opens the room.</summary>
    public static string Short(string room) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(room)), 0, 4).ToLowerInvariant();
}

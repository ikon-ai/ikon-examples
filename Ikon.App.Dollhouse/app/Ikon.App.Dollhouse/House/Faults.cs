using System.Security.Cryptography;

/// <summary>What a log line may say about a failure: who it happened to as a short hash, and the kind of error.</summary>
public static class Faults
{
    /// <summary>The kind of error and never its message, which can repeat words a person typed or a model wrote.</summary>
    public static string Kind(Exception error) => error is AggregateException { InnerException: { } inner } ? Kind(inner) : error.GetType().Name;

    /// <summary>A short hash that stands for a person in the log. The id itself is not logged, because it is the name of their folder.</summary>
    public static string Short(string userId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId)), 0, 4).ToLowerInvariant();
}

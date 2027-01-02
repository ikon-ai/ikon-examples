/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A file made into a story: one draft by a model.</summary>
    Story,

    /// <summary>A story written again: one more draft by a model.</summary>
    Rewrite,

    /// <summary>A story given a link, which a safety model reads first.</summary>
    Share,
}

/// <summary>How much one person gets in a day of each thing that costs money.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Story => 12,
        Costly.Rewrite => 24,
        _ => 20,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It must not say that the daily limit is reached.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Share => "A link can't be made right now. Try again in a moment.",
        _ => "The desk can't take a story right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Story => "That's twelve stories today, the most the desk writes for one person. It writes again tomorrow.",
        Costly.Rewrite => "The desk has rewritten enough for today. It writes again tomorrow.",
        _ => "That's enough links for today.",
    };
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"frontpage forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be the id of a story at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: > 0 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
}

/// <summary>
/// One story at a time is written for a person. Whoever begins one gets the turn and gives it back when the story is done or has failed.
/// Only the holder can give it back: an upload that fails after its page has closed does not end the story that another page began since.
/// </summary>
public sealed class Desks
{
    private Turn? _holder;

    public bool IsTaken => Volatile.Read(ref _holder) != null;

    /// <param name="now">When the work begins. A file that begins to arrive before its person deletes their data is not kept, however long it takes to arrive.</param>
    /// <returns>The turn, or null when somebody else has it.</returns>
    public Turn? TryTake(DateTimeOffset now)
    {
        var turn = new Turn(now);
        return Interlocked.CompareExchange(ref _holder, turn, null) == null ? turn : null;
    }

    /// <returns>False when this turn does not hold the desk, and nothing is changed.</returns>
    public bool GiveBack(Turn? turn) => turn != null && ReferenceEquals(Interlocked.CompareExchange(ref _holder, null, turn), turn);
}

/// <summary>One turn at the desk.</summary>
public sealed class Turn(DateTimeOffset since)
{
    /// <summary>When the work began: for a file, when it began to arrive.</summary>
    public DateTimeOffset Since { get; } = since;
}

/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    /// <summary>Whether the person has deleted their data since something began.</summary>
    public bool IsForgottenSince(string userId, DateTimeOffset since) => _forgotten.TryGetValue(userId, out var at) && since <= at;

    /// <param name="since">When the thing that is being written began, such as the arrival of a file.</param>
    /// <param name="write">Returns what it wrote, or null when it found in the database that the person has deleted their data.</param>
    /// <returns>What was written, or null when the person has deleted their data in the meantime.</returns>
    public async Task<T?> KeepAsync<T>(string userId, DateTimeOffset since, Func<Task<T?>> write) where T : class
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            return IsForgottenSince(userId, since) ? null : await write();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <param name="at">When the person asked for it.</param>
    public async Task ForgetAsync(string userId, DateTimeOffset at, Func<Task> delete)
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);
            await delete();
        }
        finally
        {
            gate.Release();
        }
    }
}

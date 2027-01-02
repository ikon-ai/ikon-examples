/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    /// <param name="since">When the thing that is written now began, such as a report.</param>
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

    /// <summary>Whether the person deleted their data at or after the moment. What began before a deletion is not kept, shown or written.</summary>
    public bool IsForgottenSince(string userId, DateTimeOffset since) => _forgotten.TryGetValue(userId, out var at) && since <= at;

    /// <summary>When the person last deleted their data, as far as this instance knows.</summary>
    public DateTimeOffset? ForgottenAt(string userId) => _forgotten.TryGetValue(userId, out var at) ? at : null;

    /// <summary>Notes a deletion that was made elsewhere and found in the database.</summary>
    public void Learn(string userId, DateTimeOffset at) => _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);

    /// <summary>Deletes, and only when that worked notes the deletion: after a deletion that failed, the person's things are all still there and can still be saved.</summary>
    /// <param name="at">When the person asked for it.</param>
    public async Task ForgetAsync(string userId, DateTimeOffset at, Func<Task> delete)
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            await delete();
            Learn(userId, at);
        }
        finally
        {
            gate.Release();
        }
    }
}

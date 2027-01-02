/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    /// <param name="since">When that began which is written now, such as the trial that has just ended.</param>
    /// <returns>What was written, or null when the person has deleted their data in the meantime, which the writing itself may find out too.</returns>
    public async Task<T?> KeepAsync<T>(string userId, DateTimeOffset since, Func<Task<T?>> write) where T : class
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            return _forgotten.TryGetValue(userId, out var at) && since <= at ? null : await write();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Writes what belongs to two people together, such as the certificate of their trial.</summary>
    /// <returns>What was written, or null when either of them has deleted their data in the meantime.</returns>
    public async Task<T?> KeepForBothAsync<T>(string first, string second, DateTimeOffset since, Func<Task<T?>> write) where T : class
    {
        // Always in the same order, so that two trials of the same two people can't wait for each other
        var (early, late) = string.CompareOrdinal(first, second) <= 0 ? (first, second) : (second, first);
        var (outer, inner) = (_gates.GetOrAdd(early, _ => new SemaphoreSlim(1, 1)), _gates.GetOrAdd(late, _ => new SemaphoreSlim(1, 1)));
        await outer.WaitAsync();

        try
        {
            if (inner != outer)
            {
                await inner.WaitAsync();
            }

            try
            {
                return new[] { first, second }.Any(id => _forgotten.TryGetValue(id, out var at) && since <= at) ? null : await write();
            }
            finally
            {
                if (inner != outer)
                {
                    inner.Release();
                }
            }
        }
        finally
        {
            outer.Release();
        }
    }

    /// <returns>Whether a person has deleted their data since something began, such as the reading of what is now about to be shown.</returns>
    public bool IsForgottenSince(string userId, DateTimeOffset since) => _forgotten.TryGetValue(userId, out var at) && since <= at;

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

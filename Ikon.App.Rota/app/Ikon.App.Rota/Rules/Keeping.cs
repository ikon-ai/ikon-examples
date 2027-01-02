/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    /// <summary>Who has deleted their data, as far as this instance has heard, and when.</summary>
    public IReadOnlyList<KeyValuePair<string, DateTimeOffset>> Forgotten => [.. _forgotten];

    /// <param name="since">When that began which is written now, such as a job.</param>
    /// <param name="write">Returns what it wrote, or null when it found in the database that the person has deleted their data.</param>
    /// <returns>What was written, or null when the person has deleted their data in the meantime.</returns>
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

    /// <param name="at">When the person asked for it.</param>
    public async Task ForgetAsync(string userId, DateTimeOffset at, Func<Task> delete)
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        var had = _forgotten.TryGetValue(userId, out var earlier);

        try
        {
            // Noted first, so that nothing of theirs is written while the rows are deleted
            _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);
            await delete();
        }
        catch
        {
            // Nothing was deleted, so nothing is remembered as deleted: what this instance holds of the person stays, and can be saved
            if (had)
            {
                _forgotten[userId] = earlier;
            }
            else
            {
                _forgotten.TryRemove(userId, out _);
            }

            throw;
        }
        finally
        {
            gate.Release();
        }
    }
}

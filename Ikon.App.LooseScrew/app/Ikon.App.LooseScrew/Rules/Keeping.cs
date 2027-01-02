/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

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

    /// <summary>Whether the person has deleted their data, as far as this instance knows, since that began which is about to be shown or begun.</summary>
    public bool IsForgottenSince(string userId, DateTimeOffset since) => _forgotten.TryGetValue(userId, out var at) && since <= at;

    /// <summary>Notes a deletion that another instance has carried out, so that nothing from before it is written here.</summary>
    public void Forget(string userId, DateTimeOffset at) => _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);

    /// <param name="at">When the person asked for it.</param>
    /// <param name="delete">Deletes what is kept. When it throws, nothing counts as deleted: what began before can be written again, and the person is told that it did not work.</param>
    public async Task ForgetAsync(string userId, DateTimeOffset at, Func<Task> delete)
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            var hadBefore = _forgotten.TryGetValue(userId, out var before);
            Forget(userId, at);

            try
            {
                await delete();
            }
            catch
            {
                if (hadBefore)
                {
                    _forgotten[userId] = before;
                }
                else
                {
                    _forgotten.TryRemove(userId, out _);
                }

                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }
}

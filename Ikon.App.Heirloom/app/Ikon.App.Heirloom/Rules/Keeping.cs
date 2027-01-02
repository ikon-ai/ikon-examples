/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();
    private readonly ConcurrentDictionary<string, bool> _gone = new();

    /// <param name="since">When the thing that is being written began, such as when the teller began to say a passage.</param>
    /// <param name="write">Returns what it wrote, or null when it found in the database that the person has deleted their data.</param>
    /// <returns>What was written, or null when the person has deleted their data in the meantime, or their account is gone.</returns>
    public async Task<T?> KeepAsync<T>(string userId, DateTimeOffset since, Func<Task<T?>> write) where T : class
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            return _gone.ContainsKey(userId) || _forgotten.TryGetValue(userId, out var at) && since <= at ? null : await write();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Whether the person's account has been erased, so that nothing is written for them any more.</summary>
    public bool IsGone(string userId) => _gone.ContainsKey(userId);

    /// <param name="at">When the person asked for it.</param>
    /// <param name="isGone">The account itself was erased. Nothing is written under its id from now on, whenever it began.</param>
    public async Task ForgetAsync(string userId, DateTimeOffset at, Func<Task> delete, bool isGone = false)
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);

            if (isGone)
            {
                _gone[userId] = true;
            }

            await delete();
        }
        finally
        {
            gate.Release();
        }
    }
}

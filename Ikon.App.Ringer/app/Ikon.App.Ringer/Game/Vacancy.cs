/// <summary>Whether a room has stayed empty for long enough to be forgotten. Whoever comes in starts the wait over.</summary>
public sealed class Vacancy(TimeProvider clock, TimeSpan longest)
{
    private int _arrivals;

    public void Arrive() => Interlocked.Increment(ref _arrivals);

    /// <returns>After the wait: whether nobody has come in since it began.</returns>
    public async Task<bool> LastsAsync()
    {
        var before = Volatile.Read(ref _arrivals);
        await Task.Delay(longest, clock);
        return before == Volatile.Read(ref _arrivals);
    }
}

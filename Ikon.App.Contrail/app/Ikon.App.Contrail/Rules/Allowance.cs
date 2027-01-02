/// <summary>How often somebody may ask for something that costs money.</summary>
public sealed class Allowance(int most, TimeSpan within)
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> _used = new();

    /// <summary>Uses one, if there is one left.</summary>
    public bool Take(string who, DateTimeOffset now)
    {
        var used = _used.GetOrAdd(who, _ => new());

        while (used.TryPeek(out var first) && first <= now - within)
        {
            used.TryDequeue(out _);
        }

        if (used.Count >= most)
        {
            return false;
        }

        used.Enqueue(now);
        return true;
    }
}

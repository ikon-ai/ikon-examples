/// <summary>How often somebody may do something in a stretch of time.</summary>
public sealed class Allowance(int most, TimeSpan stretch)
{
    private readonly Dictionary<string, Queue<DateTimeOffset>> _taken = [];
    private readonly Lock _gate = new();

    /// <returns>False when they have used up their allowance for now.</returns>
    public bool Take(string who, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_taken.TryGetValue(who, out var times))
            {
                times = _taken[who] = new Queue<DateTimeOffset>();
            }

            while (times.Count > 0 && now - times.Peek() >= stretch)
            {
                times.Dequeue();
            }

            if (times.Count >= most)
            {
                return false;
            }

            times.Enqueue(now);
            return true;
        }
    }
}

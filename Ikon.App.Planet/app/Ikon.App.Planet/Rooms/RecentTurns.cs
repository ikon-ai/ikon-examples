namespace Planet.Rooms;

// The last few exchanges of one room, so "and closer" or "who was he" has something to refer to. They
// are never saved and no other room gets them. A model reads them with each request it reads, and
// they are deleted after a few minutes.
public sealed class RecentTurns
{
    public const int Most = 6;

    public static readonly TimeSpan Kept = TimeSpan.FromMinutes(5);

    private readonly object _lock = new();
    private readonly List<(string Line, DateTimeOffset At)> _turns = [];

    public void Add(string heard, string did, DateTimeOffset now)
    {
        lock (_lock)
        {
            _turns.Add(($"they said \u201c{heard}\u201d, the wall {did}", now));

            if (_turns.Count > Most)
            {
                _turns.RemoveRange(0, _turns.Count - Most);
            }
        }
    }

    // Oldest first.
    public IReadOnlyList<string> Lines(DateTimeOffset now)
    {
        lock (_lock)
        {
            _turns.RemoveAll(t => now - t.At >= Kept);

            return _turns.Select(t => t.Line).ToArray();
        }
    }

    // The room calls this every few seconds, so an old exchange goes when no further request comes too.
    public void DropOld(DateTimeOffset now)
    {
        lock (_lock)
        {
            _turns.RemoveAll(t => now - t.At >= Kept);
        }
    }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _turns.Count;
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _turns.Clear();
        }
    }
}

/// <summary>
/// Lets only the newest of several things through that are made in one order and sent in another, such as the views of a page:
/// each is made under a lock and sent after it, and three readings can end at the same moment.
/// </summary>
public sealed class Newest
{
    private readonly Lock _gate = new();
    private readonly Dictionary<int, long> _sent = [];
    private long _made;

    /// <summary>The number of what is made now. Called under the lock that orders the making.</summary>
    public long Next() => Interlocked.Increment(ref _made);

    /// <summary>Sends, unless something made later was sent to the same reader already.</summary>
    /// <returns>Whether it was sent.</returns>
    public bool Send(int reader, long number, Action send)
    {
        lock (_gate)
        {
            if (_sent.TryGetValue(reader, out var last) && last >= number)
            {
                return false;
            }

            _sent[reader] = number;
            send();
            return true;
        }
    }

    public void Leave(int reader)
    {
        lock (_gate)
        {
            _sent.Remove(reader);
        }
    }
}

/// <summary>
/// One sending of a report at a time, and a stop that arrives while it is sent wins: the owner can always stop a link, also one that is still being made,
/// and a report that is deleted meanwhile gets none.
/// </summary>
public sealed class Sends
{
    private readonly Lock _gate = new();

    /// <summary>The reports that are being sent, and whether a stop was asked for each.</summary>
    private readonly Dictionary<string, bool> _open = new(StringComparer.Ordinal);

    /// <returns>False when the report is being sent already.</returns>
    public bool Begin(string reportId)
    {
        lock (_gate)
        {
            return _open.TryAdd(reportId, false);
        }
    }

    /// <summary>The link was stopped, or the report deleted. A sending that is under way must not leave a link behind.</summary>
    public void Stop(string reportId)
    {
        lock (_gate)
        {
            if (_open.ContainsKey(reportId))
            {
                _open[reportId] = true;
            }
        }
    }

    /// <summary>Whether a stop was asked since the sending began.</summary>
    public bool IsStopped(string reportId)
    {
        lock (_gate)
        {
            return _open.TryGetValue(reportId, out var isStopped) && isStopped;
        }
    }

    /// <returns>Whether the link may stand: false when a stop was asked while it was made.</returns>
    public bool End(string reportId)
    {
        lock (_gate)
        {
            return _open.Remove(reportId, out var isStopped) && !isStopped;
        }
    }
}

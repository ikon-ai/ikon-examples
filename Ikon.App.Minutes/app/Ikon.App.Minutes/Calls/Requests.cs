/// <summary>Something that a writer is asked to do with a text or a table.</summary>
/// <param name="Brief">What to do, or empty to write it from what was said.</param>
/// <param name="Lines">The numbers of the lines it comes from.</param>
public sealed record Request(string Brief, IReadOnlyList<int> Lines);

/// <summary>
/// What has been asked of the writers, by piece. Each piece has one writer at a time, who takes everything that was asked
/// meanwhile. What no model could do is kept, and is asked again with the next request for the piece.
/// It is not safe for two threads at once: the app uses it under its lock.
/// </summary>
public sealed class Requests
{
    private readonly Dictionary<string, List<Request>> _waiting = [];
    private readonly Dictionary<string, List<Request>> _doing = [];
    private readonly Dictionary<string, List<Request>> _failed = [];

    /// <summary>The pieces that have a writer, each with what the writer is doing and what waits for them.</summary>
    public IEnumerable<(string PieceId, string Briefs)> Busy =>
        _waiting.Select(w => (w.Key, BriefOf([.. _doing.GetValueOrDefault(w.Key) ?? [], .. w.Value])));

    public bool HasFailed(string pieceId) => _failed.ContainsKey(pieceId);

    /// <summary>Asks for something, together with what failed for this piece before.</summary>
    /// <param name="requests">None asks again only for what failed.</param>
    /// <returns>Whether the piece needs a writer now. False when one is at work, who takes this next, or when there is nothing to do.</returns>
    public bool Ask(string pieceId, params IEnumerable<Request> requests)
    {
        List<Request> all = [.. _failed.Remove(pieceId, out var failed) ? failed : [], .. requests];

        if (_waiting.TryGetValue(pieceId, out var waiting))
        {
            waiting.AddRange(all);
            return false;
        }

        if (all.Count == 0)
        {
            return false;
        }

        _waiting[pieceId] = all;
        return true;
    }

    /// <summary>What the writer of a piece does next: everything that was asked since they took the last.</summary>
    public IReadOnlyList<Request> Take(string pieceId)
    {
        List<Request> taken = [.. _waiting[pieceId]];
        _waiting[pieceId].Clear();
        _doing[pieceId] = taken;
        return taken;
    }

    /// <summary>The writer of a piece has nothing more to do.</summary>
    public void Done(string pieceId)
    {
        _waiting.Remove(pieceId);
        _doing.Remove(pieceId);
    }

    /// <summary>No model could do what the writer took. It is kept with what was asked meanwhile, in the order it was asked.</summary>
    public void Fail(string pieceId)
    {
        _failed[pieceId] = [.. _doing.GetValueOrDefault(pieceId) ?? [], .. _waiting.GetValueOrDefault(pieceId) ?? []];
        Done(pieceId);
    }

    public static string BriefOf(IEnumerable<Request> requests) => string.Join(" ", requests.Select(r => r.Brief).Where(b => b.Length > 0));
}

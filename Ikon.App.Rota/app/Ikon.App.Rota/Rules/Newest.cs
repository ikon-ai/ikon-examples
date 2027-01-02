/// <summary>
/// Lets a reader have only the newest of what is made for them. A page's view is made under the app's lock and sent after it, and a solve, a save and a press each make one at the same moment:
/// without this, the one that was made first could be sent last, and the page would show what is no longer true.
/// </summary>
public sealed class Newest
{
    private readonly Lock _gate = new();
    private readonly Dictionary<int, long> _sent = [];
    private long _made;

    /// <summary>The number of what is made now. Called under the lock that orders the making.</summary>
    public long Next() => ++_made;

    /// <returns>False, without sending, when something made later was sent to this reader already.</returns>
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

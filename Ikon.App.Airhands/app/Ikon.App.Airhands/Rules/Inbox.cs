/// <summary>
/// Counts what one page sends about its hands. Every message has a number, and the page is told the last number that has been dealt
/// with: used on the glass, or refused. A page that hears a lower number than it has sent knows that the server is behind, and keeps
/// what its own hands did until the number has caught up.
/// </summary>
public sealed class Inbox
{
    public const int MessagesASecond = 45;

    /// <summary>What may wait when the server is behind: three seconds of shaping.</summary>
    public const int MostWaiting = 100;

    private readonly Lock _gate = new();
    private double _allowance = MessagesASecond;
    private DateTimeOffset _counted;
    private int _waiting;
    private int _seen;
    private int _used;

    public Inbox(DateTimeOffset now) => _counted = now;

    /// <summary>The last number that needs no more waiting for. While a message waits, it is the last one used on the glass.</summary>
    public int Heard
    {
        get
        {
            lock (_gate)
            {
                return _waiting == 0 ? _seen : _used;
            }
        }
    }

    /// <summary>Takes a message in, or refuses it when they come too often or too many wait.</summary>
    /// <param name="mayShape">False for somebody who only watches. Their messages are seen and never used.</param>
    /// <returns>Whether it now waits to be used.</returns>
    public bool Take(int number, bool mayShape, DateTimeOffset now)
    {
        lock (_gate)
        {
            _seen = Math.Max(_seen, number);
            _allowance = Math.Min(MessagesASecond, _allowance + (now - _counted).TotalSeconds * MessagesASecond);
            _counted = now;

            if (!mayShape || _allowance < 1 || _waiting >= MostWaiting)
            {
                return false;
            }

            _allowance--;
            _waiting++;
            return true;
        }
    }

    /// <summary>A message that waited has been used on the glass, or its lump is gone.</summary>
    public void Used(int number)
    {
        lock (_gate)
        {
            _waiting = Math.Max(0, _waiting - 1);
            _used = Math.Max(_used, number);
        }
    }
}

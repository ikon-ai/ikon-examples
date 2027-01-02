/// <summary>
/// Whether the instance may write its person's tree to the database. After "Delete my data" nothing is written
/// until the person does something with the new tree, and after their account is deleted nothing is written again.
/// </summary>
public sealed class Keeping
{
    /// <summary>The owner of an instance that nobody with a user id has joined.</summary>
    public const string Nobody = "guest";

    /// <summary>What people left is deleted when nobody has used it for this long.</summary>
    public static readonly TimeSpan Unused = TimeSpan.FromDays(90);

    private readonly object _gate = new();
    private bool _saves = true;
    private bool _isGone;
    private int _forgotten;

    public bool Saves
    {
        get
        {
            lock (_gate)
            {
                return _saves;
            }
        }
    }

    /// <summary>How many times everything was deleted. Work that began under an earlier count writes nothing.</summary>
    public int Forgotten
    {
        get
        {
            lock (_gate)
            {
                return _forgotten;
            }
        }
    }

    /// <param name="forGood">The account is gone, so nothing the page still does is kept.</param>
    public void Forget(bool forGood)
    {
        lock (_gate)
        {
            _saves = false;
            _isGone |= forGood;
            _forgotten++;
        }
    }

    /// <summary>The person did something that they want kept.</summary>
    public void Act()
    {
        lock (_gate)
        {
            _saves = !_isGone;
        }
    }

    /// <summary>Whether something that began when the count was <paramref name="forgotten"/> may still be written.</summary>
    public bool MayWrite(int forgotten)
    {
        lock (_gate)
        {
            return _saves && forgotten == _forgotten;
        }
    }

    /// <summary>Rows last used before this moment are deleted.</summary>
    public static DateTime Before(DateTime now) => now - Unused;
}

/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A show with a commentator who is written and spoken by AI. Whoever starts it pays for the hall.</summary>
    Show,

    /// <summary>A name that has to be checked before it goes on the big screen.</summary>
    Name,
}

/// <summary>How much each person can use in a day. An evening's event stays below these limits.</summary>
public static class Allowance
{
    /// <summary>The most lines the commentator's voice says in one show, and the most of them that a language model writes.</summary>
    public const int SpokenLines = 45;
    public const int WrittenLines = 6;

    /// <summary>The most names a room has checked in a day, whoever typed them.</summary>
    public const int NamesInRoom = 1500;

    public const string RoomSpent = "This hall has checked all the names it can today. Your animal keeps the name it has.";

    public static int Most(Costly what) => what == Costly.Show ? 10 : 5;

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null. The message names what has run out.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Show => "Today's shows with a voice are used up. The commentator goes on in writing.",
        _ => "Today's name changes are used up. Your animal keeps the name it has.",
    };
}

/// <summary>How many names a room has had checked today, whoever typed them. It lives in the memory of the room.</summary>
public sealed class RoomNames
{
    private readonly Lock _gate = new();
    private DateOnly _day;
    private int _checked;

    public bool IsSpent(DateOnly today)
    {
        lock (_gate)
        {
            return _day == today && _checked >= Allowance.NamesInRoom;
        }
    }

    /// <summary>Counts one more name, in one step with looking whether the room has one left.</summary>
    /// <returns>False when the room has none left today.</returns>
    public bool Count(DateOnly today)
    {
        lock (_gate)
        {
            (_day, _checked) = (today, _day == today ? _checked : 0);

            if (_checked >= Allowance.NamesInRoom)
            {
                return false;
            }

            _checked++;
            return true;
        }
    }
}

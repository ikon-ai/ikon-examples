/// <summary>
/// Who may into a room. A room is a hall once somebody has opened a big screen in it, and that person is its host. A phone that comes before
/// that, such as one with a mistyped code, gets no animal: it waits, and is let in when a big screen opens the room.
/// </summary>
public sealed class Door
{
    private readonly Dictionary<int, string> _waiting = [];

    /// <summary>The user id of the person who opened the first big screen, or null while the room is no hall.</summary>
    public string? Host { get; private set; }

    /// <summary>A big screen has opened.</summary>
    /// <returns>The phones that waited, with their people. They get animals now.</returns>
    public IReadOnlyList<(int Page, string UserId)> Screen(string userId)
    {
        Host ??= userId;
        List<(int, string)> waited = [.. _waiting.Select(w => (w.Key, w.Value))];
        _waiting.Clear();
        return waited;
    }

    /// <summary>A phone has opened.</summary>
    /// <returns>Whether it gets an animal now. Otherwise it waits.</returns>
    public bool Phone(int page, string userId)
    {
        if (Host != null)
        {
            return true;
        }

        _waiting[page] = userId;
        return false;
    }

    public void Leave(int page) => _waiting.Remove(page);
}

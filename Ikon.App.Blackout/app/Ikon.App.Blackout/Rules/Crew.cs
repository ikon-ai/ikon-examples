/// <summary>The users who have been at a table while its game was on. When the game is won, an escape is saved for each of them who is still there.</summary>
public sealed class Crew
{
    private readonly HashSet<string> _users = new(StringComparer.Ordinal);
    private bool _isEnded;

    public IReadOnlyCollection<string> Users => _users;

    /// <summary>A game begins with the users who are at the table, and with nobody from the game before.</summary>
    public void Begin(IEnumerable<string> atTable)
    {
        _users.Clear();
        _users.UnionWith(atTable);
        _isEnded = false;
    }

    /// <summary>A page of this user opens at the table. Somebody who comes while a game is on is in it, even if they only read their clues or talk.</summary>
    /// <returns>True when a game is on and they were not in it yet.</returns>
    public bool Arrive(string userId, bool isPlaying) => isPlaying && _users.Add(userId);

    /// <summary>The game is over. Two things can end a game at the same moment, such as a scan and the clock, and only the first of them counts.</summary>
    /// <param name="atTable">The users who have a page at the table now. Somebody who left during the game did not get out with the others.</param>
    /// <returns>Who was in the game to its end, in a fixed order, or null when this game has already ended.</returns>
    public IReadOnlyList<string>? End(IEnumerable<string> atTable)
    {
        if (_isEnded)
        {
            return null;
        }

        _isEnded = true;
        return [.. atTable.Distinct(StringComparer.Ordinal).Where(_users.Contains).Order(StringComparer.Ordinal)];
    }

    public void Clear()
    {
        _users.Clear();
        _isEnded = false;
    }
}

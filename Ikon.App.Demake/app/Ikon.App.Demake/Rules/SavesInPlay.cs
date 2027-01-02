namespace Ikon.App.Demake;

/// <summary>
/// Whose save memory the running game has read or written. A game holds what it read in its own memory and writes
/// it back later, so when one of these people deletes their data the game has to start again, and until it has,
/// nothing it writes for them is kept.
/// </summary>
internal sealed class SavesInPlay
{
    // True from the moment the person deleted their data while this game ran
    private readonly ConcurrentDictionary<string, bool> _people = new();

    /// <summary>The game read this person's save.</summary>
    public void Read(string userId) => _people.TryAdd(userId, false);

    /// <summary>The game writes this person's save.</summary>
    /// <returns>Whether the save is kept.</returns>
    public bool Write(string userId) => !_people.GetOrAdd(userId, false);

    /// <summary>The person deleted their data.</summary>
    /// <param name="isPlaying">They hold a pad, so the game may write for them what it has not written yet.</param>
    /// <returns>Whether the game has to start again, because it may hold what was deleted.</returns>
    public bool Forget(string userId, bool isPlaying)
    {
        if (!isPlaying && !_people.ContainsKey(userId))
        {
            return false;
        }

        _people[userId] = true;
        return true;
    }

    /// <summary>A game started, with nothing of anybody in its memory.</summary>
    public void Started() => _people.Clear();
}

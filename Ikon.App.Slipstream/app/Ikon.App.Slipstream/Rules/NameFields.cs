/// <summary>
/// What each page's name field held when the app last filled it. Only a field that its person has changed since then is a new name: a page that still
/// shows an older name does not ask to have it back.
/// </summary>
public sealed class NameFields
{
    private readonly ConcurrentDictionary<int, string> _filled = new();

    /// <summary>The app has put a name into a page's field.</summary>
    public void Fill(int client, string name) => _filled[client] = name;

    /// <summary>Whether the field still holds what the app put there.</summary>
    public bool IsUntouched(int client, string field) => _filled.GetValueOrDefault(client, "") == field;

    /// <returns>The name that a person has typed, or null when they have typed nothing new. A name is given once.</returns>
    public string? Typed(int client, string field)
    {
        if (IsUntouched(client, field))
        {
            return null;
        }

        _filled[client] = field;
        return field.Trim() is { Length: > 0 } name ? HeatRules.CleanName(name, 0) : "";
    }

    public void Close(int client) => _filled.TryRemove(client, out _);
}

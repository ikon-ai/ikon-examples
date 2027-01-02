/// <summary>A link as it is kept.</summary>
/// <param name="UserId">Its maker.</param>
/// <param name="FigureId">The figure on the maker's shelf that it is a copy of.</param>
/// <param name="Figure">The checked copy that the link opens.</param>
public sealed record Linked(string UserId, string FigureId, Figure Figure);

/// <summary>Where figures, their links and the day's counts are kept. It decides nothing: the rules are in <see cref="Keeper"/>.</summary>
public interface IStore
{
    Task<IReadOnlyList<Figure>> ShelfAsync(string userId);

    /// <returns>The figure as it is on the shelf now, or null when it isn't there.</returns>
    Task<Figure?> FigureAsync(string userId, string figureId);

    Task<bool> IsKeptAsync(string userId, string figureId);

    /// <returns>False when the shelf holds <paramref name="most"/> figures already.</returns>
    Task<bool> AddAsync(string userId, Figure figure, int most, DateTimeOffset at);

    /// <summary>Changes a figure that is on the shelf, and never puts one there.</summary>
    /// <returns>False when it isn't there any more.</returns>
    Task<bool> ChangeAsync(string userId, Figure figure, DateTimeOffset at);

    /// <summary>Takes a figure off the shelf, with its links.</summary>
    Task RemoveAsync(string userId, string figureId);

    /// <summary>Deletes a person's figures and links. The day's counts stay.</summary>
    Task ClearAsync(string userId);

    /// <summary>Remembers when a person deleted their data, where every instance of the app reads it.</summary>
    Task MarkClearedAsync(string userId, DateTimeOffset at);

    /// <returns>When the person last deleted their data, or null.</returns>
    Task<DateTimeOffset?> ClearedAtAsync(string userId);

    /// <summary>Marks a person's figures as used now.</summary>
    Task UseAsync(string userId, DateTimeOffset at);

    /// <returns>The key of the link to exactly this shared figure, when there is one.</returns>
    Task<string?> LinkOfAsync(string userId, string figureId, string print);

    Task LinkAsync(string key, string userId, string figureId, string print, Figure shared, DateTimeOffset at);

    Task<Linked?> LinkedAsync(string key);

    /// <summary>Marks a link as opened now.</summary>
    Task VisitedAsync(string key, DateTimeOffset at);

    Task<bool> HasLinksAsync(string userId, string figureId);

    Task UnlinkAsync(string userId, string figureId);

    /// <summary>Counts one more, in one step with reading the count.</summary>
    /// <returns>The count of that day with this one.</returns>
    Task<int> CountAsync(string userId, DateOnly day, Use use);

    Task<int> CountedAsync(string userId, DateOnly day, Use use);

    /// <summary>
    /// Deletes figures and links that nobody used since <paramref name="since"/>, links whose figure is gone, counts of days before
    /// <paramref name="today"/> and marks of deletions before <paramref name="marksSince"/>.
    /// </summary>
    /// <returns>How many figures and how many links.</returns>
    Task<(int Figures, int Links)> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince);
}

/// <summary>Reads a figure before others may meet it.</summary>
public interface IChecker
{
    /// <param name="words">Every word of the figure.</param>
    /// <param name="picture">What it looks like, as <see cref="Portrait"/> drew it from the clay.</param>
    /// <returns>Whether everybody may meet it.</returns>
    /// <exception cref="Exception">Nobody could look at it.</exception>
    Task<bool> IsFineAsync(string words, byte[] picture);
}

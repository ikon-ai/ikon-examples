/// <summary>How long a house and its photos are kept, and whether work that began earlier may still be saved.</summary>
public static class Keeping
{
    /// <summary>A house that nobody opened for this long is deleted with its photos.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>A photo or a decorated house that was begun before its person deleted their data, or their account, is thrown away when it arrives.</summary>
    /// <param name="now">How many times the person has deleted their data, or null when the app doesn't know them any more.</param>
    /// <param name="begun">The same count when the work began.</param>
    public static bool MaySave(int? now, int begun) => now == begun;

    /// <summary>Whether a saved value that the platform keeps as a file is old enough to delete. One whose time nobody knows stays, so nothing is deleted on a guess.</summary>
    public static bool IsLeft(DateTime? written, DateTimeOffset now) => written is { } at && at.ToUniversalTime() < (now - Lifetime).UtcDateTime;

    /// <summary>The folders of people the app has no row for, whose newest file is older than <see cref="Lifetime"/>. Somebody with a row is judged by their last visit instead.</summary>
    /// <param name="files">Every file under users/, as users/{id}/…, with when it was written.</param>
    public static IReadOnlyList<string> OldFolders(IEnumerable<(string Path, DateTimeOffset At)> files, IReadOnlySet<string> known, DateTimeOffset now) =>
    [
        .. files.Select(f => (Parts: f.Path.Split('/'), f.At)).Where(f => f.Parts is ["users", { Length: > 0 }, _, ..])
            .GroupBy(f => f.Parts[1]).Where(g => !known.Contains(g.Key) && g.Max(f => f.At) < now - Lifetime).Select(g => $"users/{g.Key}").Order(),
    ];
}

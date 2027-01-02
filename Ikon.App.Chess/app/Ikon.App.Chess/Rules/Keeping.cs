/// <summary>What is deleted for being left unused, and how a deletion holds in every instance.</summary>
public static class Keeping
{
    /// <summary>How long anything stays when its person doesn't come.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>How long the time of a deletion is kept. Nothing is being saved for longer than a few seconds.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    /// <summary>The profile of somebody who came today. Writing the day into it once a day is what tells the clean-up that the person still comes, also when they change nothing.</summary>
    /// <returns>The same profile when it has the day already.</returns>
    public static Profile Seen(Profile profile, DateOnly today)
    {
        var day = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return profile.SeenOn == day ? profile : profile with { SeenOn = day };
    }

    /// <summary>The files of the people who have not come since <paramref name="since"/>. Each person's values are in a folder of their own, and the newest file in it says when they last came.</summary>
    /// <param name="files">Every file with when it was last written. A file without a time counts as new, so nothing is deleted on a guess.</param>
    /// <returns>The paths to delete: all the files of a folder, or none of them.</returns>
    public static IReadOnlyList<string> Unused(IEnumerable<(string Path, DateTime? Modified)> files, DateTimeOffset since) =>
    [
        .. files.GroupBy(f => f.Path[..(f.Path.LastIndexOf('/') + 1)])
            .Where(folder => folder.All(f => f.Modified is { } modified && modified.ToUniversalTime() < since.UtcDateTime))
            .SelectMany(folder => folder.Select(f => f.Path)),
    ];

    /// <summary>The name under which the time of a person's deletion is kept. It outlives the account for a day, so it is not the user id.</summary>
    public static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"chess-forgotten:{userId}")));
}

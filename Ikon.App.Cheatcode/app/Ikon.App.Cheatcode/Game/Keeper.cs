/// <summary>Where worlds, their links and the day's counts are kept.</summary>
public interface IStore
{
    /// <summary>A person's own world, which counts as a visit of theirs.</summary>
    /// <returns>Null when they have none.</returns>
    Task<IReadOnlyList<Cheat>?> WorldAsync(string userId, DateTimeOffset at);

    /// <param name="begun">When the person asked for the change.</param>
    /// <returns>False, with nothing saved, when the person deleted their data at or after <paramref name="begun"/>, in whichever instance.</returns>
    Task<bool> SaveWorldAsync(string userId, IReadOnlyList<Cheat> cheats, DateTimeOffset begun, DateTimeOffset at);

    /// <summary>Deletes a person's world and links, and keeps the time, so that nothing begun before it is saved after it. The day's counts stay.</summary>
    Task ClearAsync(string userId, DateTimeOffset at);

    /// <returns>The key of the person's link to exactly this world, when there is one.</returns>
    Task<string?> LinkOfAsync(string userId, string print);

    /// <param name="begun">When the person asked for the link.</param>
    /// <returns>The key the link has: <paramref name="key"/>, or an older one when this person's same world has a link already. Null, with no link made, when the person stopped sharing or deleted their data at or after <paramref name="begun"/>.</returns>
    Task<string?> LinkAsync(string key, string userId, string print, IReadOnlyList<Cheat> shared, DateTimeOffset begun, DateTimeOffset at);

    /// <summary>The world behind a link, which counts as a visit.</summary>
    Task<IReadOnlyList<Cheat>?> VisitAsync(string key, DateTimeOffset at);

    Task<bool> HasLinksAsync(string userId);

    /// <summary>Deletes a person's links, and keeps the time, so that a link asked for before it is not made after it.</summary>
    /// <returns>How many links were deleted.</returns>
    Task<int> UnlinkAsync(string userId, DateTimeOffset at);

    /// <summary>Counts one more, in one step with reading the count.</summary>
    /// <returns>The count of that day with this one.</returns>
    Task<int> CountAsync(string userId, DateOnly day, Use use);

    Task<int> CountedAsync(string userId, DateOnly day, Use use);

    /// <summary>Deletes worlds and links that nobody used since <paramref name="since"/>, counts of days before <paramref name="today"/>, and the times of deletions before <paramref name="marksSince"/>.</summary>
    Task<(int Worlds, int Links)> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince);
}

/// <summary>Checks a world before others may play it.</summary>
public interface IChecker
{
    /// <param name="cheats">The cheats that are on, with what their maker asked for.</param>
    /// <returns>Whether the world is fit for everybody.</returns>
    /// <exception cref="Exception">The check could not run.</exception>
    Task<bool> IsFineAsync(IReadOnlyList<Cheat> cheats);
}

/// <summary>A link, or why there is none.</summary>
public sealed record Shared(string? Key, string? WhyNot);

/// <summary>Keeps each person's world, decides what may be shared, and deletes what a person left.</summary>
public sealed partial class Keeper(IStore store, IChecker checker, TimeProvider clock)
{
    /// <summary>How long a world stays when its maker doesn't come, and a link when nobody opens it.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    public const string NothingOn = "Switch a cheat on first.";
    public const string NotForSharing = "This world can't be shared, because something in it isn't fit for everybody. You can still play it.";
    public const string NotChecked = "The world couldn't be checked just now, so there is no link. Try again in a while.";
    public const string TakenBack = "You stopped sharing or deleted your data while the world was being checked, so there is no link.";

    /// <summary>How long the time of a deletion is kept. Nothing is written for longer than a few minutes.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    /// <summary>Whether a world from before worlds had a table is old enough to delete. One whose time nobody knows stays, so nothing is deleted on a guess.</summary>
    /// <param name="written">When it was last written. Its person's coming empties it, which writes it.</param>
    public static bool IsLeft(DateTime? written, DateTimeOffset since) => written is { } at && at.ToUniversalTime() < since.UtcDateTime;

    // Two windows of one person change their world one after the other. Across instances the store decides
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _people = new();

    public DateTimeOffset Now => clock.GetUtcNow();

    private DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    /// <summary>The world of a person who has opened the app. Reading it keeps it for another <see cref="Lifetime"/>.</summary>
    public async Task<IReadOnlyList<Cheat>> WorldAsync(string userId) => await store.WorldAsync(userId, Now) ?? [];

    /// <summary>Counts something that costs, before it is done.</summary>
    /// <returns>Null, or why it is enough for today.</returns>
    public async Task<string?> UseAsync(string userId, Use use) => await store.CountAsync(userId, Today, use) > Allowance.Most(use) ? Allowance.Enough(use) : null;

    public async Task<bool> IsEnoughAsync(string userId, Use use) => await store.CountedAsync(userId, Today, use) >= Allowance.Most(use);

    /// <summary>Changes a person's world as it is kept now, so that two windows never undo each other.</summary>
    /// <param name="begun">When the person asked for it. What was asked for before they deleted their data is not kept.</param>
    /// <returns>The world after the change, or null when it was not made.</returns>
    public async Task<IReadOnlyList<Cheat>?> ChangeAsync(string userId, DateTimeOffset begun, Func<IReadOnlyList<Cheat>, IReadOnlyList<Cheat>> change)
    {
        var gate = GateOf(userId);
        await gate.WaitAsync();

        try
        {
            var cheats = change(await store.WorldAsync(userId, Now) ?? []);
            return await store.SaveWorldAsync(userId, cheats, begun, Now) ? cheats : null;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Deletes the world and the links of one person. The store keeps the time, so what any instance began before it is not saved after it. What they had the AIs do today stays counted, or deleting would lift the limit.</summary>
    public Task ForgetAsync(string userId) => store.ClearAsync(userId, Now);

    /// <summary>Makes a link to the cheats that are on. A world gets a link only after the check has passed it.</summary>
    /// <param name="cheats">The world in the person's window.</param>
    public async Task<Shared> ShareAsync(string userId, IReadOnlyList<Cheat> cheats)
    {
        var shared = Sharing.Of(cheats);

        if (shared.Count == 0)
        {
            return new Shared(null, NothingOn);
        }

        var begun = Now;
        var print = Sharing.Print(shared);

        if (await store.LinkOfAsync(userId, print) is { } known)
        {
            return new Shared(known, null);
        }

        if (await UseAsync(userId, Use.Share) is { } enough)
        {
            return new Shared(null, enough);
        }

        bool fine;

        try
        {
            fine = await checker.IsFineAsync([.. cheats.Where(c => c.On)]);
        }
        catch (Exception)
        {
            // The checker logs the reason. A world that could not be checked is not shared
            return new Shared(null, NotChecked);
        }

        if (!fine)
        {
            return new Shared(null, NotForSharing);
        }

        var key = await store.LinkAsync(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), userId, print, shared, begun, Now);
        return key == null ? new Shared(null, TakenBack) : new Shared(key, null);
    }

    /// <returns>The world behind a link, or null when the link opens nothing (any more).</returns>
    public async Task<IReadOnlyList<Cheat>?> VisitAsync(string key) => Key().IsMatch(key) ? await store.VisitAsync(key, Now) : null;

    public Task<bool> HasLinksAsync(string userId) => store.HasLinksAsync(userId);

    /// <summary>Deletes every link the person made, and a link that is being checked is not made. Their own world stays.</summary>
    public Task<int> StopSharingAsync(string userId) => store.UnlinkAsync(userId, Now);

    public Task<(int Worlds, int Links)> ForgetUnusedAsync() => store.TakeUnusedAsync(Now - Lifetime, Today, Now - MarkLifetime);

    private SemaphoreSlim GateOf(string userId) => _people.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex Key();
}

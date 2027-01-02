/// <summary>A link, or why there is none.</summary>
public sealed record Shared(string? Key, string? WhyNot);

/// <summary>Keeps each person's figures, decides what may be shared, and forgets.</summary>
/// <param name="pictureSide">The width and height in points of each view of the picture that is drawn for the check.</param>
public sealed class Keeper(IStore store, IChecker checker, TimeProvider clock, int pictureSide = 192)
{
    /// <summary>The most figures on one shelf.</summary>
    public const int Most = 16;

    /// <summary>How long a figure stays when its maker doesn't come, and a link when nobody opens it.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>How long it is remembered that a person deleted their data. A figure is modelled in minutes, so a day covers whatever was under way.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    public const string Gone = "That figure isn't here any more.";
    public const string NotForSharing = "This figure can't be shared. It stays on your shelf.";
    public const string NotChecked = "The figure couldn't be checked just now, so there is no link. Try again in a while.";

    // A change reads the figure and then saves it, so the changes of one instance go one at a time
    private readonly SemaphoreSlim _changing = new(1, 1);

    public DateTimeOffset Now => clock.GetUtcNow();

    private DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    /// <summary>The shelf of somebody who has come, which keeps their figures for another <see cref="Lifetime"/>.</summary>
    public async Task<IReadOnlyList<Figure>> ArriveAsync(string userId)
    {
        var (used, shelf) = (store.UseAsync(userId, Now), store.ShelfAsync(userId));
        await used;
        return await shelf;
    }

    /// <summary>Counts something that costs, before it is done.</summary>
    /// <returns>Null, or the message that says the day's limit is used up.</returns>
    public async Task<string?> UseAsync(string userId, Use use) => await store.CountAsync(userId, Today, use) > Allowance.Most(use) ? Allowance.Enough(use) : null;

    public async Task<bool> IsEnoughAsync(string userId, Use use) => await store.CountedAsync(userId, Today, use) >= Allowance.Most(use);

    /// <param name="begun">
    /// When the person asked for the figure. One that was asked for before they deleted their data is not kept, wherever the deletion ran: an account
    /// is deleted in another instance than the one that is modelling.
    /// </param>
    /// <returns>Whether it is on the shelf now.</returns>
    public async Task<bool> AddAsync(string userId, Figure figure, DateTimeOffset begun)
    {
        if (!await store.AddAsync(userId, figure, Most, Now))
        {
            return false;
        }

        // Read only now that the figure is there. A deletion marks first and deletes after, so one that ran meanwhile has left its mark or taken the figure
        if (await store.ClearedAtAsync(userId) is { } cleared && cleared >= begun)
        {
            await store.RemoveAsync(userId, figure.Id);
            return false;
        }

        return true;
    }

    /// <summary>Changes a figure as it is on the shelf now, so that two changes that overlap both hold.</summary>
    /// <param name="change">Gets the newest figure and returns it changed.</param>
    /// <returns>The figure as it was saved, or null when it isn't on the shelf any more.</returns>
    public async Task<Figure?> ChangeAsync(string userId, string figureId, Func<Figure, Figure> change)
    {
        await _changing.WaitAsync();

        try
        {
            if (await store.FigureAsync(userId, figureId) is not { } newest)
            {
                return null;
            }

            var changed = change(newest);
            return await store.ChangeAsync(userId, changed, Now) ? changed : null;
        }
        finally
        {
            _changing.Release();
        }
    }

    public Task RemoveAsync(string userId, string figureId) => store.RemoveAsync(userId, figureId);

    /// <summary>Deletes the figures and the links of one person. What they had the AIs do today stays counted, or deleting would lift the limit.</summary>
    public async Task ForgetAsync(string userId)
    {
        await store.MarkClearedAsync(userId, Now);
        await store.ClearAsync(userId);
    }

    /// <summary>Makes a link to the figure as it is now. The figure is checked first, and gets no link when the check refuses it or can't run.</summary>
    public async Task<Shared> ShareAsync(string userId, Figure figure)
    {
        var shared = Sharing.Of(figure);
        var print = Sharing.Print(shared);

        if (await store.LinkOfAsync(userId, figure.Id, print) is { } key)
        {
            return new Shared(key, null);
        }

        if (Sharing.IsPrivate(Sharing.Prose(shared)) || Sharing.CarriesWordsOf(shared, figure.Asked))
        {
            return new Shared(null, NotForSharing);
        }

        if (await UseAsync(userId, Use.Share) is { } enough)
        {
            return new Shared(null, enough);
        }

        bool isFine;

        try
        {
            // The picture is drawn here from the lines the link will give out. One from the maker's browser could show anything
            var picture = await Task.Run(() => Portrait.Png(Portrait.Draw(shared, pictureSide)));
            isFine = await checker.IsFineAsync(Sharing.Words(shared), picture);
        }
        catch (Exception)
        {
            // Why it failed is logged where it failed. Here it only means that nobody read the figure
            return new Shared(null, NotChecked);
        }

        if (!isFine)
        {
            return new Shared(null, NotForSharing);
        }

        // The reading took a while, and the figure may have been removed meanwhile
        if (!await store.IsKeptAsync(userId, figure.Id))
        {
            return new Shared(null, Gone);
        }

        key = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        await store.LinkAsync(key, userId, figure.Id, print, shared, Now);
        return new Shared(key, null);
    }

    /// <returns>The key of the link to the figure exactly as it is now, when there is one.</returns>
    public Task<string?> LinkOfAsync(string userId, Figure figure) => store.LinkOfAsync(userId, figure.Id, Sharing.Print(Sharing.Of(figure)));

    public Task<bool> HasLinksAsync(string userId, string figureId) => store.HasLinksAsync(userId, figureId);

    public Task UnlinkAsync(string userId, string figureId) => store.UnlinkAsync(userId, figureId);

    /// <summary>
    /// The figure behind a link. Opening it counts as a visit, and a link nobody visits for <see cref="Lifetime"/> is deleted. Visits don't keep the
    /// figure itself, so the link still ends when its maker stays away that long.
    /// </summary>
    public async Task<Figure?> VisitAsync(string key)
    {
        if (await LinkedAsync(key) is not { } linked)
        {
            return null;
        }

        await store.VisitedAsync(key, Now);
        return linked.Figure;
    }

    public async Task<bool> IsLinkedAsync(string key) => await LinkedAsync(key) != null;

    /// <returns>How many figures and links were deleted.</returns>
    public Task<(int Figures, int Links)> ForgetUnusedAsync() => store.TakeUnusedAsync(Now - Lifetime, Today, Now - MarkLifetime);

    /// <summary>A link opens only while the figure it was made from is on its maker's shelf, however the figure went.</summary>
    private async Task<Linked?> LinkedAsync(string key) =>
        IsKey(key) && await store.LinkedAsync(key) is { } linked && await store.IsKeptAsync(linked.UserId, linked.FigureId) ? linked : null;

    private static bool IsKey(string key) => key.Length == 32 && key.All(char.IsAsciiHexDigitLower);
}

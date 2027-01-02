/// <summary>What is kept of a person between visits, the day's count, and how both are deleted.</summary>
public partial class ParleyApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId);

    // A person can sit at several tables, each an instance of its own
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeper _keeper = new(new Store(app), TimeProvider.System);

    // How many times each person has deleted their data at this table or was heard to, so that work that began before a deletion sees it at once
    private readonly ConcurrentDictionary<string, int> _forgets = new();

    // When each person at this table first sat down here. Their lines stay when they leave, so this stays too, until they delete their data
    private readonly ConcurrentDictionary<string, DateTimeOffset> _since = new();

    /// <summary>How the person sat down last time, or null.</summary>
    private async Task<Me?> KnownAsync(string userId)
    {
        try
        {
            if (await _keeper.KeptAsync(userId) is { } kept)
            {
                return kept;
            }
        }
        catch (Exception e)
        {
            // The person types their name again
            Log.Instance.Warning($"What user {userId} chose last time could not be read: {e.GetType().Name}");
            return null;
        }

        // From before names were checked, so this one is not
        return _me.ValueFor(userId) is { } before ? before with { IsChecked = false } : null;
    }

    /// <summary>Counts something that costs against the person's day before it is done, in one step for all the tables they sit at.</summary>
    /// <returns>Null when it is counted. Otherwise the key of the words that say why not: that allowance of the day is used up, or the count could not be reached. Nothing is counted then.</returns>
    private async Task<string?> WhyNotTakeAsync(string userId, Costly what, int amount = 1)
    {
        try
        {
            return await _keeper.TakeAsync(userId, what, amount) ? null : Allowance.SaidWhenUsed(what);
        }
        catch (Exception e)
        {
            // What can't be counted is not done, and the person is told that it didn't work
            Log.Instance.Warning($"The day's count could not be reached from table {Tag}, so something was not done: {e.GetType().Name}");
            return "failed";
        }
    }

    /// <summary>The platform deletes the account's day counts itself. This deletes the rest, and leaves the mark that every open table reads.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => ForgetEverywhereAsync(args.UserId);

    /// <summary>For guests too, who have no account to delete. The count of the day stays, or deleting would be a way past the limit.</summary>
    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        _isForgetting.Value = false;
        _isMicOn.Value = false;
        _nameDraft.Value = "";
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    private async Task ForgetEverywhereAsync(string userId)
    {
        // This table first, because the rest takes a moment
        Forget(userId);

        try
        {
            // The mark first and the file after it, so that a table which keeps the name at this moment sees one or loses the other
            await _keeper.ForgetAsync(userId);
            _me.ClearFor(userId);
        }
        finally
        {
            // The other tables are told also when the file could not be deleted
            await SomebodyForgotten.PublishAsync(new Forgotten(userId));
        }
    }

    /// <summary>A message about a deletion may have been lost, so this reads the marks of the people who sit or sat here.</summary>
    private async Task ForgetMissedAsync()
    {
        foreach (var (userId, since) in _since.ToList())
        {
            if (await _keeper.WasForgottenSinceAsync(userId, since))
            {
                Forget(userId);
            }
        }
    }

    /// <summary>The person leaves this table, and so does everything they said here. What the others said stays.</summary>
    private void Forget(string userId)
    {
        _forgets.AddOrUpdate(userId, 1, (_, n) => n + 1);
        _since.TryRemove(userId, out _);

        foreach (var microphone in _microphones.Values.Where(m => m.UserId == userId).ToList())
        {
            Close(microphone, null);
        }

        Leave(userId, withLines: true);
    }

    /// <summary>Deletes the day counts of days that are over, the marks of deletions older than a day, and the names kept in the old way by people who have not come for 90 days. The files of today's way end by themselves.</summary>
    [Scheduled(Daily = "03:45", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var old = await _keeper.ForgetUnusedAsync();

        if (old > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {old} names that were kept in the old way and not used for {Keeper.Lifetime.Days} days");
        }
    }
}

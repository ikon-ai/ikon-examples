/// <summary>How somebody is forgotten: the instance that is asked deletes the rows, and every other instance drops what it holds of them in memory.</summary>
public partial class LooseScrewApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task DeleteMineAsync()
    {
        _isSettings.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. An instance that still has their job open would save it again.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now);

        try
        {
            if (!await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds())))
            {
                // The rows are deleted, and the mark in the database keeps every instance from saving a job that began before
                Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: the signal was not sent");
            }
        }
        catch (Exception e)
        {
            // As above: the mark in the database holds without the signal
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    /// <summary>
    /// Another instance has deleted somebody's rows and written the mark. This one deletes nothing: with many people online, every instance writing for every deletion
    /// would queue them all on one lock, and a repeated delete could take a job that the person began since. It only drops what it holds in memory.
    /// </summary>
    private void HearForgotten(Forgotten somebody)
    {
        var at = DateTimeOffset.FromUnixTimeMilliseconds(somebody.At);
        _keeping.Forget(somebody.UserId, at);
        DropFromMemory(somebody.UserId, at);
    }

    /// <param name="at">When the person asked for it. What began before is not kept, in memory or anywhere.</param>
    private async Task ForgetAsync(string userId, DateTimeOffset at)
    {
        try
        {
            // From here on no save of a job that began before gets through. If the delete fails, nothing counts as deleted, and the job stays on the page beside the message that it did not work
            await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at));
            DropFromMemory(userId, at);
        }
        finally
        {
            if (userId == UserId)
            {
                Show();
            }
        }
    }

    /// <summary>The rows are deleted: what this instance holds of the person in memory goes too, and pages here stop showing their cards.</summary>
    private void DropFromMemory(string userId, DateTimeOffset at)
    {
        if (userId == UserId)
        {
            var isCleared = false;

            lock (_gate)
            {
                if (_job is { } job && job.Since <= at)
                {
                    Clear();
                    isCleared = true;
                }
            }

            if (isCleared)
            {
                Hush();
            }

            Show();
            // Read again, and not emptied: a card of a job begun since the deletion keeps its link
            LoadLinksAsync().ObserveInBackground();
        }

        // A page that shows one of their cards by its link reads it again, and stops showing it when it is gone
        foreach (var client in app.Clients)
        {
            if (_cardPage.ValueFor(client.SessionId) is { OwnerId: var owner, Id: var id } && owner == userId)
            {
                OpenCardPageAsync(client.SessionId, id).ObserveInBackground();
            }
        }
    }
}

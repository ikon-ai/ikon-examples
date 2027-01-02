/// <summary>How somebody is forgotten, here and in every other instance that has something of theirs.</summary>
public partial class PaperTrailApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task DeleteMineAsync()
    {
        _isMenu.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. An instance that still has their reports open would save them again.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now, isAsked: true);

        try
        {
            await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
        }
        catch (Exception e)
        {
            // The rows are deleted, and the mark in the database keeps every instance from saving anything that began before
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody).ObserveInBackground();

    private async Task HearForgottenAsync(Forgotten somebody)
    {
        try
        {
            await ForgetAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At), isAsked: false);
        }
        catch (Exception e)
        {
            // The instance that was asked has deleted the rows, and the mark in the database keeps this one from saving anything from before that
            Log.Instance.Warning($"This instance could not let go of what it held of user {somebody.UserId}, who deleted their data: {e.GetType().Name}");
        }
    }

    /// <param name="at">When the person asked for it. A report that began before is not kept, in memory or anywhere.</param>
    /// <param name="isAsked">This instance was asked, so it deletes the rows. One that only hears of it lets go of what it holds.</param>
    private async Task ForgetAsync(string userId, DateTimeOffset at, bool isAsked)
    {
        IReadOnlyList<string> undecided = [];

        try
        {
            // The rows first. When that fails, everything is still on the desk and works, and the person is told that it didn't work
            await _keeping.ForgetAsync(userId, at, async () => undecided = isAsked ? await DeletePersonAsync(userId, at) : []);

            if (userId == UserId)
            {
                ClearMine(at);
            }
        }
        finally
        {
            if (userId == UserId)
            {
                Show();
            }
        }

        // A page that shows one of their reports by its link stops showing it
        foreach (var client in app.Clients)
        {
            if (_review.ValueFor(client.SessionId) is { OwnerId: var owner } && owner == userId)
            {
                _review.SetFor(client.SessionId, Review.Gone);
            }
        }

        // The owners of reports they had decided on see them waiting again
        foreach (var linkId in undecided)
        {
            await TellLinkAsync(linkId);
        }
    }

    /// <summary>Lets go of every report that began before the moment, with its receipts and pictures, and of what waits to be written for them.</summary>
    private void ClearMine(DateTimeOffset at)
    {
        lock (_gate)
        {
            foreach (var folder in _folders.Where(f => f.Since <= at).ToList())
            {
                _folders.Remove(folder);
                _sends.Stop(folder.Id);

                foreach (var paper in folder.Papers)
                {
                    // A reading that is still out comes back to nothing
                    paper.Attempt++;
                    paper.File = null;
                    _pending.Remove($"receipt {paper.Id}");
                }

                _pending.Remove($"report {folder.Id}");
            }

            _lastReport = _folders.LastOrDefault()?.Id;

            foreach (var (client, place) in _at.ToList())
            {
                if (Find(place.ReportId) == null)
                {
                    _at[client] = new Place(_lastReport ?? SampleId, null, "receipts");
                }
            }
        }

        foreach (var client in Desks)
        {
            _link.SetFor(client, null);
        }
    }
}

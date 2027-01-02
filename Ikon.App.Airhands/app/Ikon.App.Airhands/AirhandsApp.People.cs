/// <summary>How somebody is forgotten.</summary>
public partial class AirhandsApp
{
    /// <summary>Tells the app's other instances that somebody deleted their data.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task ForgetMeAsync()
    {
        _isForgetting.Value = false;
        _problem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows that name the person. This also reaches the pages they have open.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now);
        await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
    }

    /// <summary>Another instance may have kept a piece of theirs just before it heard, so each one deletes again after its last write.</summary>
    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At)).ObserveInBackground();

    private async Task HearForgottenAsync(string userId, DateTimeOffset at)
    {
        try
        {
            await ForgetAsync(userId, at);
        }
        catch (Exception e)
        {
            // The instance where the person asked for it has already deleted their pieces, and this one no longer saves anything from before that
            Log.Instance.Warning($"Room {app.SessionIdentity.Room} could not delete again what user {userId} deleted: {e.Message}");
        }
    }

    private async Task ForgetAsync(string userId, DateTimeOffset now)
    {
        // From here on nothing from before is written
        await _keeping.ForgetAsync(userId, now, () => DeletePersonAsync(userId));

        // Their open pages show a shelf that no longer exists
        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            if (_pages.TryGetValue(client.SessionId, out var page) && page.Scene is "shelf" or "piece")
            {
                (page.Scene, page.Shelf, page.Picked) = ("bench", [], null);
            }

            if (_studios.TryGetValue(client.SessionId, out var studio))
            {
                Show(studio);
            }
        }
    }
}

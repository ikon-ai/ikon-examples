/// <summary>How somebody is forgotten, here and in every other room they are in.</summary>
public partial class BlackoutApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task DeleteMineAsync()
    {
        _isSettings.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A game they are in would write an escape for them again.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now);

        try
        {
            await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
        }
        catch (Exception e)
        {
            // The rows are deleted, and the mark in the database keeps every instance from writing what began before
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    /// <summary>This instance may have saved an escape just before it heard, so it deletes again.</summary>
    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody).ObserveInBackground();

    private async Task HearForgottenAsync(Forgotten somebody)
    {
        try
        {
            await ForgetAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At));
        }
        catch (Exception e)
        {
            // The instance that was asked has deleted the rows, and the mark in the database keeps this one from writing anything from before that
            Log.Instance.Warning($"What user {somebody.UserId} deleted could not be deleted again from {Place}: {e.GetType().Name}");
        }
    }

    private async Task ForgetAsync(string userId, DateTimeOffset at)
    {
        await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at));

        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            _record.SetFor(client.SessionId, null);
            // Photos that wait for a look are theirs too
            _photos.TryRemove(client.SessionId, out _);
        }
    }
}

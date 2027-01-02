/// <summary>How somebody is forgotten, here and in every other room they are in.</summary>
public partial class DeepSixApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task DeleteMineAsync()
    {
        _isSettings.Value = false;
        _wish.Value = "";
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A dive they are in would write a log for them again.</summary>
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
            // The rows are deleted, and the mark in the database keeps every instance from writing what began before. An instance that does not hear of it
            // only shows the person at their station, and the link of a log that is gone, until its dive is over
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    /// <summary>This instance may have saved a log just before it heard, so it deletes again.</summary>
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

        foreach (var boat in _boats.Values.Distinct())
        {
            // The link of the log on the screen may lead nowhere now
            var hadLog = boat.Crew.Contains(userId) && boat.LogId != null;
            boat.Forget(userId);

            if (hadLog && boat.Crew.Count == 0)
            {
                boat.LogId = null;
            }

            Show(boat);
        }

        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            _missions.SetFor(client.SessionId, []);
            _made.SetFor(client.SessionId, null);
        }
    }
}

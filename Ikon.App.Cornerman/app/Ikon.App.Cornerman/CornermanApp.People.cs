/// <summary>How somebody is forgotten, here and in every other room they are in.</summary>
public partial class CornermanApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task DeleteMineAsync()
    {
        _coachDraft.Value = "";
        _isSettings.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A bout they are in would write them again.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now);
        await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
    }

    /// <summary>This instance may have saved a bout just before it heard, so it deletes again.</summary>
    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody).ObserveInBackground();

    private async Task HearForgottenAsync(Forgotten somebody)
    {
        try
        {
            await ForgetAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At));
        }
        catch (Exception e)
        {
            // The instance that was asked has deleted the rows, and this one writes nothing more from before that
            Log.Instance.Warning($"What user {somebody.UserId} deleted could not be deleted again from {Place}: {e.Message}");
        }
    }

    private async Task ForgetAsync(string userId, DateTimeOffset at)
    {
        await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId));

        if (!app.Clients.Any(c => c.UserId == userId))
        {
            return;
        }

        _coach.SetFor(userId, Coach.New with { Kind = FirstKind(userId) });

        // The bout they are in was fought by a fighter who no longer exists
        foreach (var hall in _halls.Values.Distinct().Where(h => h.Bout != null && h.Corners.Any(c => c.UserId == userId)))
        {
            StartBout(hall);
        }
    }
}

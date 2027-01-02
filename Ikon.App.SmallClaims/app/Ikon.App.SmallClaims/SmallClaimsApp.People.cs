/// <summary>How somebody is forgotten, here and in every other room they are in.</summary>
public partial class SmallClaimsApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task DeleteMineAsync()
    {
        var client = ReactiveScope.ClientId;
        _isDeleting.Value = false;
        _nameDraft.Value = "";
        await ForgetEverywhereAsync(ReactiveScope.UserId);
        _problem.SetFor(client, null);
        _refusal.SetFor(client, "Your data is deleted. Certificates you share with a friend are sealed.");
    }

    /// <summary>The platform has deleted the rows with the person's id. A trial they are in would write a certificate again, and the certificates they share with somebody else are sealed here.</summary>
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
            // The rows are deleted, and the mark in the database stops every save from before in the other rooms. Only a seat in another room stays until that room ends
            Log.Instance.Warning($"The other rooms could not be told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    /// <summary>This instance may have kept a certificate just before it heard, so it deletes again.</summary>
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
            Log.Instance.Warning($"What user {somebody.UserId} deleted could not be deleted again from {Place}: {e.GetType().Name}");
        }
    }

    private async Task ForgetAsync(string userId, DateTimeOffset at)
    {
        await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at));
        _name.SetFor(userId, "");

        lock (_gate)
        {
            if (!_trial.Value.IsSeated(userId))
            {
                return;
            }

            // When they were one of the two sides, the trial ends and their case goes with them. Nothing of it is kept
            if (_trial.Value.SideOf(userId) != null)
            {
                EndRun();
                Interrupt();
                _scene.Value = new Scene(Beat: _scene.Value.Beat);
                _exhibit.Value = null;
                _certificateId.Value = null;
                _lawyersNote.Value = null;
            }

            _trial.Value = Rules.Unseat(_trial.Value, userId);
        }
    }
}

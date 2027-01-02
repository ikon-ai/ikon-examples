/// <summary>How somebody is forgotten, here and in every other instance of the station.</summary>
public partial class NightLineApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    // When each person last deleted their data, as far as this instance knows. Words that were being checked then are not shown afterwards
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    private bool HasForgottenSince(string userId, DateTimeOffset since) => _forgotten.TryGetValue(userId, out var at) && at >= since;

    /// <summary>"Delete my data": the person leaves the phones, and what they said goes off the paper of every instance. The day's count stays, or deleting would lift the limits.</summary>
    private async Task DeleteMineAsync()
    {
        _isSettings.Value = false;
        _isTyping.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
        _problem.Value = null;
    }

    /// <summary>The platform has deleted the person's counts (nightline_used). Their words may still be on the paper.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        Forget(userId, now);

        try
        {
            await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
        }
        catch (Exception e)
        {
            // An instance that does not hear of it shows the person's last words for at most ten minutes more, and keeps nothing
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    private void HearForgotten(Forgotten somebody) => Forget(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At));

    private void Forget(string userId, DateTimeOffset at)
    {
        _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);

        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            DropPresses(client.SessionId);
        }

        Done done;

        lock (_gate)
        {
            if (_station.OnAir?.UserId == userId)
            {
                _talk.Clear();
            }

            done = Change(station => station.LeaveUser(userId));
            _paper.RemoveAll(t => t.UserId == userId);
        }

        Handle(done);
    }
}

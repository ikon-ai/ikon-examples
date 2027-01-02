/// <summary>What people are called, and how somebody is forgotten.</summary>
public partial class PowderApp
{
    /// <summary>Tells the app's other instances that somebody deleted their data.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeping _keeping = new();
    private readonly ConcurrentDictionary<string, bool> _checking = new();

    /// <summary>Takes over what somebody has typed as a name, once it has been checked.</summary>
    private async Task RenameAsync()
    {
        var (client, userId, askedAt) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);
        var name = _nameDraft.Value.Trim();
        name = name.Length == 0 ? "" : RaceRules.CleanName(name, 0);
        _nameProblem.Value = null;

        if (name.Length > 0 && name != _name.Value)
        {
            _nameProblem.Value = await WhyNotAsync(userId, Costly.Name) ?? await WhyNotCalledAsync(userId, name);
        }

        if (_nameProblem.ValueFor(client) != null)
        {
            return;
        }

        await _keeping.SaveAsync(userId, askedAt, () => SaveNameAsync(userId, name));

        if (!_keeping.IsForgotten(userId, askedAt))
        {
            UseName(userId, name);
        }

        _isNaming.SetFor(client, false);
    }

    private async Task<string?> WhyNotCalledAsync(string userId, string name)
    {
        try
        {
            return await IsFineNameAsync(name) ? null : "That name can't be used here. Try another one.";
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The new name of user {userId} could not be checked: {e.Message}");
            return "Your name could not be checked. Try again.";
        }
    }

    /// <summary>Uses a name that has been checked wherever the person is in this instance.</summary>
    private void UseName(string userId, string name)
    {
        _name.SetFor(userId, name);

        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            _nameDraft.SetFor(client.SessionId, name);
        }

        foreach (var hill in _hills.Values.Distinct())
        {
            hill.Rename(userId, name);
            Show(hill);
        }
    }

    private async Task LoadNameAsync(string userId)
    {
        try
        {
            if (await FindNameAsync(userId) is { } kept)
            {
                _name.SetFor(userId, kept.IsChecked ? kept.Name : "");
                CheckKeptName(userId, kept.Name, kept.IsChecked);
            }
        }
        catch (Exception e)
        {
            // They ride with a number for a name
            Log.Instance.Warning($"The name of user {userId} could not be read: {e.Message}");
        }
    }

    /// <summary>Checks a name that was kept without a check. Until then the person has a number.</summary>
    private void CheckKeptName(string userId, string name, bool isChecked)
    {
        if (!isChecked && name.Length > 0 && _checking.TryAdd(userId, true))
        {
            CheckKeptNameAsync(userId, name).ObserveInBackground();
        }
    }

    private async Task CheckKeptNameAsync(string userId, string name)
    {
        var askedAt = DateTimeOffset.UtcNow;

        try
        {
            var fine = await IsFineNameAsync(name) ? name : "";
            await _keeping.SaveAsync(userId, askedAt, async () =>
            {
                if (await SettleNameAsync(userId, name, fine))
                {
                    UseName(userId, fine);
                }
            });
        }
        catch (Exception e)
        {
            // The number stays, and the next visit tries again
            Log.Instance.Warning($"The kept name of user {userId} could not be checked: {e.Message}");
        }
        finally
        {
            _checking.TryRemove(userId, out _);
        }
    }

    private async Task ForgetMeAsync()
    {
        _isForgetting.Value = false;
        _problem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows that name the person. This also reaches the slopes they are on.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now);
        await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
    }

    /// <summary>Another instance may have written something of theirs just before it heard, so each one deletes again after its last write.</summary>
    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At)).ObserveInBackground();

    private async Task HearForgottenAsync(string userId, DateTimeOffset at)
    {
        try
        {
            await ForgetAsync(userId, at);
        }
        catch (Exception e)
        {
            // The instance that they asked has deleted what is kept, and here nothing from before is written any more
            Log.Instance.Warning($"Room {app.SessionIdentity.Room} could not delete again what user {userId} deleted: {e.Message}");
        }
    }

    private async Task ForgetAsync(string userId, DateTimeOffset now)
    {
        // From here on nothing from before is written
        var deleting = _keeping.ForgetAsync(userId, now, () => DeletePersonAsync(userId));
        UseName(userId, "");
        var haunted = _hills.Values.Distinct().Where(h => h.Forget(userId)).ToList();
        await deleting;

        foreach (var hill in haunted)
        {
            await LoadBestsAsync(hill);

            foreach (var client in hill.Clients)
            {
                await SendGhostsAsync(hill, client);
            }
        }
    }
}

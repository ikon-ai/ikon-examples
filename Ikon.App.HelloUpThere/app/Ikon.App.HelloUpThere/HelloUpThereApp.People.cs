/// <summary>What visitors are called, and how somebody is forgotten.</summary>
public partial class HelloUpThereApp
{
    /// <summary>Tells the app's other instances to look in the database who is to be forgotten.</summary>
    private static readonly GlobalSignal SomebodyForgotten = new();

    private async Task RenameAsync()
    {
        var (client, userId, askedAt, live) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow, Here);
        var name = LiveWorld.CleanName(_nameDraft.Value);
        _nameProblem.Value = null;

        if (name.Length > 0 && Names.IsOrdinaryWord(name))
        {
            _nameProblem.Value = "People down there use that word all day. Pick another name.";
        }
        else if (name.Length > 0 && name != _name.Value)
        {
            _nameProblem.Value = await WhyNotAsync(userId, Costly.Name) ?? await WhyNotCalledAsync(userId, name);
        }

        if (_nameProblem.ValueFor(client) != null)
        {
            return;
        }

        if (await SaveNameAsync(userId, name, askedAt))
        {
            _name.SetFor(userId, name);
            live.Rename(client, name);
        }

        _sheet.SetFor(client, Sheet.None);
        Show(live);
    }

    private async Task<string?> WhyNotCalledAsync(string userId, string name)
    {
        try
        {
            return await IsFineNameAsync(userId, name) ? null : "That name can't be used here. Try another one.";
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The new name of user {userId} could not be checked: {e.Message}");
            return "Your name could not be checked. Try again.";
        }
    }

    private async Task LoadNameAsync(string userId)
    {
        try
        {
            _name.SetFor(userId, await FindNameAsync(userId) ?? "");
        }
        catch (Exception e)
        {
            // They go by the colour of their light
            Log.Instance.Warning($"The name of user {userId} could not be read: {e.Message}");
        }
    }

    private async Task ForgetMeAsync()
    {
        _sheet.Value = Sheet.None;
        await ForgetAsync(ReactiveScope.UserId);
    }

    /// <summary>IKON has deleted the person's own rows. This also takes them out of the worlds of others.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetAsync(args.UserId);

    private async Task ForgetAsync(string userId)
    {
        await DeletePersonAsync(userId);
        _name.SetFor(userId, "");
        await SomebodyForgotten.PublishAsync();
        await KeepAllAsync();
    }

    /// <summary>Keeping a world is also what finds out that somebody in it is to be forgotten, or that it was deleted.</summary>
    private Task KeepAllAsync() => Task.WhenAll(_worlds.Values.Select(KeepAsync));

    /// <summary>Sends pages to a world of their own.</summary>
    /// <param name="isLost">The world is gone, and not only the person in it.</param>
    private void SendAway(IEnumerable<int> clients, bool isLost)
    {
        foreach (var client in clients)
        {
            ClientFunctions.NavigateToAsync(isLost ? app.JoinUrl(new { lost = 1 }) : app.JoinUrl(new { fresh = 1 }), client).ObserveInBackground();
        }
    }

    private bool IsOwner(LiveWorld live) => live.OwnerKey == KeyOf(ReactiveScope.UserId);

    /// <summary>Makes a shared world its owner's alone again, at an address that nobody knows.</summary>
    private async Task StopSharingAsync()
    {
        var live = Here;

        if (!IsShared || !IsOwner(live))
        {
            throw new UserException("Only the one whose world it is can do that.");
        }

        await KeepAsync(live);
        live.IsKept = false;

        try
        {
            await UnshareWorldAsync(live.Id, NewId());
        }
        catch
        {
            // It is still the shared world, so it goes on being kept
            live.IsKept = true;
            throw;
        }

        var mine = live.Clients.Where(c => live.GodOf(c) == live.OwnerKey).ToList();
        SendAway(live.Clients.Except(mine), isLost: true);

        foreach (var client in mine)
        {
            ClientFunctions.NavigateToAsync(app.JoinUrl(new { }), client).ObserveInBackground();
        }
    }

    /// <summary>Takes a friend out of a shared world, with all that people remember of them.</summary>
    private async Task LeaveForGoodAsync()
    {
        var live = Here;
        var gone = live.Forget([new Forgotten(KeyOf(ReactiveScope.UserId), DateTimeOffset.UtcNow)]);
        await KeepAsync(live);
        SendAway(gone, isLost: false);
    }
}

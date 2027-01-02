/// <summary>What people are called, and how somebody is forgotten.</summary>
public partial class SlipstreamApp
{
    /// <summary>Tells the app's other instances that somebody deleted their data.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeping _keeping = new();

    // The name each person asked for last, while it is being checked
    private readonly ConcurrentDictionary<string, string> _wanted = new();

    private void Rename() => Rename(ReactiveScope.ClientId, ReactiveScope.UserId);

    /// <summary>Takes over what somebody has typed as a name, once it has been checked.</summary>
    private void Rename(int client, string userId)
    {
        if (_nameFields.Typed(client, _nameDraft.ValueFor(client)) is not { } name || name == _habits.ValueFor(userId).Name || (_wanted.TryGetValue(userId, out var asked) && asked == name))
        {
            return;
        }

        _wanted[userId] = name;
        _nameProblem.SetFor(client, null);
        RenameAsync(client, userId, name, DateTimeOffset.UtcNow).ObserveInBackground();
    }

    private async Task RenameAsync(int client, string userId, string name, DateTimeOffset askedAt)
    {
        try
        {
            if (name.Length > 0 && (await WhyNotAsync(userId, Costly.Name) ?? (await IsFineNameAsync(name) ? null : "That name can't be used here. Try another one.")) is { } reason)
            {
                FillName(client, _habits.ValueFor(userId).Name);
                _nameProblem.SetFor(client, reason);
                return;
            }

            // They may have typed another one meanwhile
            if (_wanted.GetValueOrDefault(userId) != name)
            {
                return;
            }

            await _keeping.SaveAsync(userId, askedAt, async () =>
            {
                UseName(userId, name);
                await SaveHabitsAsync(userId, name: name);
            });
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The new name of user {userId} could not be checked or kept: {e.Message}");
            _nameProblem.SetFor(client, "Your name could not be checked. Try again.");
        }
        finally
        {
            _wanted.TryRemove(new(userId, name));
        }
    }

    /// <summary>Puts a name into a page's field. <see cref="NameFields"/> then knows that the person didn't type it.</summary>
    private void FillName(int client, string name)
    {
        _nameFields.Fill(client, name);
        _nameDraft.SetFor(client, name);
    }

    /// <summary>Uses a name that has been checked wherever the person is in this instance.</summary>
    private void UseName(string userId, string name)
    {
        _habits.UpdateFor(userId, habits => habits with { Name = name });

        // The person's other pages show the new name too, except where they are typing another one
        foreach (var client in app.Clients.Where(c => c.UserId == userId && _nameFields.IsUntouched(c.SessionId, _nameDraft.ValueFor(c.SessionId))))
        {
            FillName(client.SessionId, name);
        }

        foreach (var paddock in _paddocks.Values.Distinct())
        {
            paddock.Rename(userId, name);
            Show(paddock);

            // The ghost of the best lap carries its driver's name
            if (paddock.Best?.UserId == userId)
            {
                SendGhostAsync(paddock).ObserveInBackground();
            }
        }
    }

    /// <summary>Checks a name that was kept before names were checked. Until then the person has a number.</summary>
    private async Task CheckKeptNameAsync(string userId, string name)
    {
        if (!_wanted.TryAdd(userId, name))
        {
            return;
        }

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
            _wanted.TryRemove(new(userId, name));
        }
    }

    private async Task ForgetMeAsync()
    {
        _isForgetting.Value = false;
        _problem.Value = null;
        _nameProblem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows that name the person. This also reaches the races that are going on.</summary>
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
        _wanted.TryRemove(userId, out _);

        // From here on nothing from before is written
        var deleting = _keeping.ForgetAsync(userId, now, () => DeletePersonAsync(userId));
        _habits.UpdateFor(userId, habits => habits with { Name = "" });

        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            FillName(client.SessionId, "");
        }

        var haunted = _paddocks.Values.Distinct().Where(p => p.Best?.UserId == userId).ToList();

        foreach (var paddock in _paddocks.Values.Distinct())
        {
            paddock.Forget(userId);
            Show(paddock);
        }

        await deleting;

        foreach (var paddock in haunted)
        {
            await LoadBestAsync(paddock);
            await SendGhostAsync(paddock, isGone: true);
        }
    }
}

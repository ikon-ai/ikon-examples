/// <summary>What people are called, and how somebody is forgotten.</summary>
public partial class GrudgeApp
{
    /// <summary>Tells the app's other instances that somebody deleted their data.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeping _keeping = new();

    /// <summary>Takes over what somebody has typed as a name, once it has been checked. An empty field brings the nickname back.</summary>
    private async Task RenameAsync()
    {
        var (client, userId, askedAt) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);
        _problem.Value = null;
        var isEmpty = _nameDraft.Value.Trim().Length == 0;
        var name = isEmpty ? NicknameOf(userId) : Words.CleanName(_nameDraft.Value) ?? throw new UserException("Write a name with letters in it.");

        if (_names.GetValueOrDefault(client) == name)
        {
            _dialog.Value = Dialog.None;
            return;
        }

        if (!isEmpty)
        {
            if (await WhyNotAsync(userId, Costly.Name) is { } reason)
            {
                throw new UserException(reason);
            }

            var fit = IsForAllAgesAsync(name);
            var fine = IsFineNameAsync(name);
            await Task.WhenAll(fit, fine);

            if (!await fit || !await fine)
            {
                throw new UserException("He refuses to say that. Try another name.");
            }
        }

        if (await _keeping.SaveAsync(userId, askedAt, () => SavePersonAsync(userId, name: isEmpty ? "" : name)))
        {
            UseName(userId, name);
            _arena.Rename(userId, name);
            Show();
        }

        _dialog.SetFor(client, Dialog.None);
    }

    private string NicknameOf(string userId) => Words.Nickname(userId, _arena.People.Where(p => p.UserId != userId).Select(p => p.Name));

    private void UseName(string userId, string name)
    {
        foreach (var client in app.Clients.Where(c => c.UserId == userId && _names.ContainsKey(c.SessionId)))
        {
            _names[client.SessionId] = name;
        }
    }

    private async Task MuteAsync(bool isMuted)
    {
        var userId = ReactiveScope.UserId;
        _isMuted.Value = isMuted;

        if (isMuted)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId), Voice.Slot);
        }

        await _keeping.SaveAsync(userId, DateTimeOffset.UtcNow, () => SavePersonAsync(userId, isMuted: isMuted));
    }

    /// <summary>Takes the person off the win that they are looking at.</summary>
    private async Task TakeNameOffAsync()
    {
        if (_card.Value is { } card)
        {
            var userId = ReactiveScope.UserId;
            await RemoveWinnerAsync(card.Id, userId);
            _card.Value = card with { Winners = [.. card.Winners.Where(w => w.UserId != userId)] };
        }
    }

    private async Task ForgetMeAsync()
    {
        _dialog.Value = Dialog.None;
        _problem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows that name the person. This also reaches the fights they are in.</summary>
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
        // From here on nothing from before is written, and the win of a fight that goes on counts as before
        var deleting = _keeping.ForgetAsync(userId, now, () => DeletePersonAsync(userId));
        var nickname = NicknameOf(userId);
        UseName(userId, nickname);
        var before = _arena.Forget(userId, nickname);
        _isMuted.SetFor(userId, false);

        if (before != null)
        {
            _result.Update(r => r == null ? null : r with
            {
                People = [.. r.People.Select(p => p.UserId == userId ? p with { Name = nickname, Tally = new Tally() } : p)],
                Habits = Habits.Without(r.Habits, before),
            });

            if (_line.Value.Contains(before, StringComparison.OrdinalIgnoreCase))
            {
                _line.Value = "";
            }
        }

        foreach (var client in app.Clients)
        {
            if (client.UserId == userId)
            {
                _nameDraft.SetFor(client.SessionId, "");
            }

            if (_card.ValueFor(client.SessionId) is { } card)
            {
                _card.SetFor(client.SessionId, card with { Winners = Without(card.Winners) });
            }

            if (_story.ValueFor(client.SessionId) is { } story)
            {
                _story.SetFor(client.SessionId, [.. story.Select(c => c with { Winners = Without(c.Winners) })]);
            }
        }

        Show();
        await deleting;

        IReadOnlyList<Winner> Without(IReadOnlyList<Winner> winners) => [.. winners.Where(w => w.UserId != userId)];
    }
}

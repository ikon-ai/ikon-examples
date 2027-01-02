/// <summary>The day's count, the transcripts two people chose to keep, and how everything of a person is deleted.</summary>
public partial class BetweenUsApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId);

    // A person can be in several conversations, each an instance of its own
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeper _keeper = new(new Store(app), TimeProvider.System);

    // When each phone came into this conversation, to read whether its owner deleted their data since. A phone that left stays here
    // while its words are in the conversation
    private readonly ConcurrentDictionary<string, DateTimeOffset> _since = new();

    // The id under which each conversation of this room is kept, so that a save tried again writes the same transcript
    private readonly ConcurrentDictionary<int, string> _keptIds = new();

    // When the first words of each conversation of this room were said
    private readonly ConcurrentDictionary<int, DateTimeOffset> _begun = new();

    /// <summary>Counts something that costs against the person's day before it is done, in one step for all their conversations.</summary>
    /// <returns>Null when it is counted. Otherwise the key of the words that say why not: that allowance of the day is used up, or the count could not be reached. Nothing is counted then.</returns>
    private async Task<string?> WhyNotTakeAsync(string userId, Costly what, int amount = 1)
    {
        try
        {
            return await _keeper.TakeAsync(userId, what, amount) ? null : Allowance.SaidWhenUsed(what);
        }
        catch (Exception e)
        {
            // What can't be counted is not done, and the person is told that it didn't work
            Log.Instance.Warning($"The day's count could not be reached from conversation {Tag}, so something was not done: {e.GetType().Name}");
            return "failed";
        }
    }

    /// <summary>Saves the transcript that both halves chose to keep. The ending shows whether it worked, and offers to try again when it did not.</summary>
    private async Task SaveAsync(int talk)
    {
        var (room, isMine) = Change(r =>
        {
            var (next, mine) = Rules.Save(r, talk);
            return (next, (next, mine));
        });

        if (!isMine)
        {
            return;
        }

        var isKept = false;

        try
        {
            var holders = room.Holders.Values.Distinct().ToList();
            var kept = new Kept(_keptIds.GetOrAdd(talk, _ => RandomNumberGenerator.GetString(Letters, 16)), _keeper.Now, room.Languages[Side.Near], room.Languages[Side.Far], Keeper.Keepable(room));

            // What was said before somebody deleted their data is not kept, so the time is the earliest that any of it was said
            isKept = await _keeper.KeepAsync(kept, holders, _begun.GetValueOrDefault(talk, _keeper.Now), _since.ToDictionary());
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The transcript of conversation {Tag} was not saved: {e.GetType().Name}");
        }

        Change(r => Rules.Saved(r, talk, isKept));
    }

    private void StartOver()
    {
        var userId = ReactiveScope.UserId;
        HushVoice();
        var before = Change(room =>
        {
            var isMine = room.IsHere(userId) && room.Ending is { IsSaving: false };
            return (isMine ? Rules.StartOver(room) : room, isMine ? room : null);
        });

        // "Don't keep" after a save that failed: the save may have written rows before it failed
        if (before is { Ending.IsFailed: true } && _keptIds.TryRemove(before.Talk, out var id))
        {
            _keeper.DropAsync(id).ObserveInBackground(e => Log.Instance.Error($"What was written of the transcript of conversation {Tag} before its saving failed could not be deleted: {e.GetType().Name}"));
        }
    }

    private async Task OpenKeptAsync()
    {
        _reading.Value = null;
        _titles.Value = null;
        _panel.Value = "kept";

        try
        {
            _titles.Value = await _keeper.TitlesAsync(ReactiveScope.UserId);
        }
        catch (Exception e)
        {
            // A list that can't be read is closed and said to have failed, and never shown as empty
            Log.Instance.Warning($"The kept transcripts of user {ReactiveScope.UserId} could not be listed: {e.GetType().Name}");
            _panel.Value = "";
            Notify(ReactiveScope.ClientId, "failed");
        }
    }

    private async Task ReadKeptAsync(string id) => _reading.Value = await _keeper.ReadAsync(ReactiveScope.UserId, id);

    private async Task DeleteKeptAsync(string id)
    {
        OnlyHumansAct.Require("delete a transcript");
        var userId = ReactiveScope.UserId;
        await _keeper.LetGoAsync(userId, id);
        _reading.Value = null;
        _titles.Value = await _keeper.TitlesAsync(userId);
    }

    /// <summary>The platform deletes the account's rows itself. This deletes the rest, and leaves the mark that every open conversation reads.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => ForgetEverywhereAsync(args.UserId);

    /// <summary>For guests too, who have no account to delete. The count of the day stays, or deleting would be a way past the limit.</summary>
    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        _panel.Value = "";
        _titles.Value = null;
        _reading.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    private async Task ForgetEverywhereAsync(string userId)
    {
        // This conversation first, because the rest takes a moment
        Forget(userId);

        try
        {
            // The mark first and the rows after it, so that a conversation which saves at this moment either sees the mark or has its rows deleted
            await _keeper.ForgetAsync(userId);
        }
        finally
        {
            // The other conversations are told also when the rows could not be deleted
            await SomebodyForgotten.PublishAsync(new Forgotten(userId));
        }
    }

    /// <summary>A message about a deletion may have been lost, so this reads the marks of the people whose phones are here.</summary>
    private async Task ForgetMissedAsync()
    {
        foreach (var (userId, since) in _since.ToList())
        {
            if (await _keeper.WasForgottenSinceAsync(userId, since))
            {
                Forget(userId);
            }
        }
    }

    /// <summary>The person's phone leaves this conversation, and so does everything that was said into it. What the other phone said stays.</summary>
    private void Forget(string userId)
    {
        CloseMicrophones(take => take.UserId == userId);
        _since.TryRemove(userId, out _);
        _chosen.TryRemove(userId, out _);
        var (before, room) = Change(r =>
        {
            var next = Rules.Forget(r, userId);
            return (next, (r, next));
        });
        Left(before, room, userId);
        HushVoice();

        if (room.Holders.Count == 0)
        {
            // Their page is still open, and gets a new conversation with nothing in it
            _since.Clear();
            Resettle();
        }
    }

    /// <summary>Deletes expired transcripts, languages not chosen for 90 days, the counts of days that are over and the marks of deletions older than a day.</summary>
    [Scheduled(Daily = "03:35", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var old = await _keeper.SweepAsync();

        if (old > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {old} transcripts that nobody had read for {Keeper.Lifetime.Days} days");
        }
    }
}

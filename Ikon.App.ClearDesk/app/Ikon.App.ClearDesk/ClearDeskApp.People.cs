/// <summary>The morning brief and its voice, a person's own tone, and how a person is forgotten.</summary>
public partial class ClearDeskApp
{
    // Google's Chirp 3 keeps nothing of what it is sent and trains on nothing (data/ai/ai_models.json in the platform's repository)
    private const SpeechGeneratorModel Speaker = SpeechGeneratorModel.GoogleChirp3;
    private const string SpeakerVoice = "Aoede";

    private const int LongestTone = 2000;

    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    // Every instance hears this. A person's own instance has their mail in memory
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    // When this instance last cleared its person's things, in milliseconds
    private long _clearedAt;

    // Emails that the person pasted as a sample of how they write
    private IReadOnlyList<string> _tone = [];

    /// <summary>One reading aloud. Each press is its own, so the end of one does not take the "Stop" of the next away.</summary>
    private sealed record Reading(string Words);

    private readonly ConcurrentDictionary<int, Reading> _readings = new();

    // What is being read aloud to this page
    private readonly ClientReactive<bool> _isAloud = new(false);

    /// <summary>The morning brief of a desk, put together by code. It counts what the lanes show: a conversation that a model is still to read is in no lane yet, and is said as such.
    /// It says which day it speaks of: a person's own desk is counted to today, and the sample to its invented morning.</summary>
    private static string BriefOf(Box box)
    {
        List<Card> all = [.. box.Cards.Where(c => !c.IsDone && c.Settled != null)];
        List<Card> open = [.. all.Where(c => c.State is not ("waiting" or "reading"))];
        var today = open.Where(c => c.Settled!.Placed.Lane == Lane.Today)
            .Select(c => new Due((Desk.Answered(c.Chain, box.Me) ?? c.Chain.Messages[^1]).From.Label, c.Settled!.Why, c.Settled.Facts.Days)).ToList();
        return Morning.Of(box.Me.Name, today, open.Count(c => c.Settled!.Placed.Lane == Lane.Week), open.Count(c => c.Settled!.Placed.Lane == Lane.Waiting),
            box.AsOf.ToString("dddd d MMMM", CultureInfo.InvariantCulture), all.Count - open.Count, open.Count(c => c.Settled!.Facts.Suspicion != null));
    }

    /// <summary>Reads the brief aloud, to that page only. One reading at a time: a second press while one begins does nothing.</summary>
    private async Task ReadAloudAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (BoxOf(client) is not { } box || _readings.ContainsKey(client))
        {
            return;
        }

        var reading = new Reading(BriefOf(box));

        if (!_readings.TryAdd(client, reading))
        {
            return;
        }

        _isAloud.SetFor(client, true);

        if (await WhyNotAsync(userId, Costly.Voice) is { } reason)
        {
            End(client, reading);
            throw new UserException(reason);
        }

        // The count took a moment. "Stop", or a turn to the other desk, during it ends the reading before it begins
        if (app.Clients[client] == null || !_readings.TryGetValue(client, out var now) || !ReferenceEquals(now, reading) || !ReferenceEquals(BoxOf(client), box))
        {
            End(client, reading);
            return;
        }

        SpeakAsync(client, userId, reading).ObserveInBackground(e => Log.Instance.Error($"Reading aloud for user {userId} failed: {e.GetType().Name}"));
    }

    private void End(int client, Reading reading)
    {
        if (_readings.TryRemove(new KeyValuePair<int, Reading>(client, reading)) && app.Clients[client] != null)
        {
            _isAloud.SetFor(client, false);
        }
    }

    private async Task SpeakAsync(int client, string userId, Reading reading)
    {
        var spoken = Audio.Speak(MediaTargets.To(client), reading.Words, new SpeechOptions { Model = Speaker, Voice = SpeakerVoice, Language = "en-US" }, new PlayOptions { Slot = "brief", Mode = AudioMixMode.Replace });
        await spoken.Completion;

        if (app.Clients[client] != null && spoken.Error is { } error && _readings.TryGetValue(client, out var now) && ReferenceEquals(now, reading))
        {
            Log.Instance.Warning($"The brief was not read aloud for user {userId}: {error.GetType().Name}");
            _problem.SetFor(client, "The brief couldn\u2019t be read aloud. Try again in a moment.");
        }

        End(client, reading);
    }

    /// <summary>Ends the reading aloud on a page. Whatever takes a desk off a page calls this, so no voice reads on without a "Stop".</summary>
    private void Hush(int client)
    {
        if (_readings.TryRemove(client, out _))
        {
            Audio.Stop(MediaTargets.To(client), "brief");

            if (app.Clients[client] != null)
            {
                _isAloud.SetFor(client, false);
            }
        }
    }

    /// <summary>Keeps up to three emails that the person wrote, as a sample of their tone for the drafts that are written from now on.</summary>
    private async Task SaveToneAsync(IReadOnlyList<string> pasted)
    {
        var (userId, began) = (ReactiveScope.UserId, DateTimeOffset.UtcNow);
        List<string> samples = [.. pasted.Select(t => Words.Cut(Words.Clean(t.Trim()), LongestTone)).Where(t => t.Length > 0).Take(Brief.MostTone)];

        // Saving over samples that were never read would delete them: the dialog would have opened with empty fields
        if (!_saved.IsRead)
        {
            throw new UserException("Your saved emails haven\u2019t been read yet. Try again in a moment.");
        }

        if (await KeepAsync(userId, began, () => SaveToneAsync(userId, samples, began), "tone") != Saved.Kept)
        {
            throw new UserException("Your emails couldn\u2019t be saved. Try again in a moment.");
        }

        if (!_keeping.IsForgottenSince(userId, began))
        {
            _tone = samples;
        }
    }

    private async Task DeleteMineAsync()
    {
        _dialog.Value = "";
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. Mail that is still on its way would write rows for them again, and their open pages still show their mail.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    /// <summary>Deletes what the database has of a person, and tells every instance. The one that asks may not be the person's own: the deletion of an account runs in an instance without a person.</summary>
    private async Task ForgetEverywhereAsync(string userId)
    {
        var at = DateTimeOffset.UtcNow;
        await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at));
        await ClearAsync(userId, at);

        try
        {
            // The rows are deleted, and the mark in the database keeps every instance from saving anything that began before. Pages that are open elsewhere show what they had until they are opened again
            if (!await SomebodyForgotten.PublishAsync(new Forgotten(userId, at.ToUnixTimeMilliseconds())))
            {
                Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: the message did not go out");
            }
        }
        catch (Exception e)
        {
            // As above: the deletion itself is done, and holds without this message
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody).ObserveInBackground(e => Log.Instance.Warning($"The pages of user {somebody.UserId} were not cleared after a deletion: {e.GetType().Name}"));

    private async Task HearForgottenAsync(Forgotten somebody)
    {
        if (somebody.UserId != UserId)
        {
            return;
        }

        var at = DateTimeOffset.FromUnixTimeMilliseconds(somebody.At);

        // The rows are deleted already. This instance learns the time, so that nothing of the person's that began before it is saved or shown here
        await _keeping.ForgetAsync(somebody.UserId, at, () => Task.CompletedTask);
        await ClearAsync(somebody.UserId, at);
    }

    /// <summary>Takes everything of a person out of this instance's memory and off its pages, when it is that person's instance.</summary>
    private async Task ClearAsync(string userId, DateTimeOffset at)
    {
        // Once for each deletion. The instance that deleted calls this itself, because no instance hears its own message; another instance of the same person calls it when it hears the message
        if (userId != UserId || Interlocked.Exchange(ref _clearedAt, at.ToUnixTimeMilliseconds()) >= at.ToUnixTimeMilliseconds())
        {
            return;
        }

        // A reply of the model that is still on its way finds no mailbox to belong to, and a draft finds its request ended. The calls that are under way for the mailbox are ended, so nothing more of it is sent
        var deleted = _box;
        _box = null;
        _tone = [];
        _drafts.EndAll();
        _saved.Emptied();
        _isMineUnread.Value = false;

        try
        {
            deleted?.Deleted.Cancel();
        }
        catch (AggregateException e)
        {
            // A call that fails while it is being ended is ended all the same
            Log.Instance.Debug($"Ending the model's calls for user {userId} raised {e.InnerExceptions.Count} errors");
        }

        // What the person did with the sample is theirs too: a note they typed for a draft of it, their picks, what they marked as done. The sample is read afresh
        _sample = LoadSampleAsync();
        var sample = await _sample;

        foreach (var page in app.Clients)
        {
            var client = page.SessionId;
            _turns.Begin(PageOf(client));
            Hush(client);
            _note.SetFor(client, "");
            _paste.SetFor(client, "");
            _toneA.SetFor(client, "");
            _toneB.SetFor(client, "");
            _toneC.SetFor(client, "");
            _ownerPicks.SetFor(client, "");
            _ownerMore.SetFor(client, "");
            _ownerName.SetFor(client, "");
            _dialog.SetFor(client, "");

            if (_isMine.ValueFor(client))
            {
                _isMine.SetFor(client, false);
                _open.SetFor(client, FirstOf(sample));
            }
        }

        Changed();
    }
}

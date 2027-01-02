// Only the owner can open a walk until it is shared. Others then get the list, the close-ups and the live camera. They get words only after a
// check has passed them.
public partial class SnagApp
{
    private const int LongestNote = 240;

    [ServerOnly]
    private readonly Reactive<bool> _isShared = new(false);

    // Counted up when somebody's part changes, a text is checked or a close-up is kept. Those values are not reactives, so this redraws the pages
    [ServerOnly]
    private readonly Reactive<int> _seats = new(0);

    private readonly ConcurrentDictionary<int, (string UserId, Part Part)> _clients = new();
    private Checked _checked = new();

    // Why texts of the shared walk are unchecked, for the owner's page. Read with _seats, which is bumped when it changes.
    private volatile Unchecked _unchecked;
    private int _checkFailures;
    private int _retrying;
    private readonly SemaphoreSlim _admitting = new(1, 1);
    private readonly SemaphoreSlim _checking = new(1, 1);
    private readonly ClientReactive<Word?> _word = new(null);
    private VideoPlayback? _showing;

    private Part PartOf(int client) => _clients.TryGetValue(client, out var who) ? who.Part : Part.Nobody;

    private int Watchers => _clients.Values.Count(c => c.Part == Part.Watcher);

    /// <exception cref="UserException">The person who pressed has a smaller part in this walk than <paramref name="least"/>.</exception>
    private Part Require(Part least, string refusal = "Only the person who started the walk can do that.")
    {
        var part = PartOf(ReactiveScope.ClientId);
        return part >= least ? part : throw new UserException(refusal);
    }

    private async Task AdmitAsync(int client, string userId, string? film)
    {
        await _admitting.WaitAsync();

        try
        {
            if (_owner is { } owner && Access.Of(userId, owner.UserId, owner.Helpers, _isShared.Value) < Part.Helper && Access.LetsIn(film, owner.Key, owner.Helpers.Count))
            {
                // The code is used up, so the address that still has it gives nobody else anything. The device is known by its user from now on.
                // The store adds the one device to its own list, so a device that was taken out a moment ago is not written back from memory.
                var key = NewKey();
                await using var db = await OpenAsync();
                var row = await db.QueryFirstOrDefaultAsync<HelpersRow>("""
                    UPDATE snag_walk SET key = @key, helpers = array_append(helpers, @userId)
                    WHERE room = @Room AND NOT @userId = ANY(helpers) AND cardinality(helpers) < @MostHelpers RETURNING helpers AS Helpers
                    """, new { key, userId, Room, Access.MostHelpers });

                if (row != null)
                {
                    _owner = owner with { Key = key, Helpers = row.Helpers };
                }
            }

            _clients[client] = (userId, Part.Nobody);
        }
        finally
        {
            _admitting.Release();
        }

        Seat();

        // Texts that could not be checked earlier are tried again when somebody comes
        CheckList();

        if (_owner is { IsSample: true } && PartOf(client) == Part.Owner && _walk.Value is { Snags.Count: 0 })
        {
            ShowSample(client);
        }
    }

    /// <summary>Gives everybody here their part again, and the camera only to those who may see it.</summary>
    private void Seat()
    {
        foreach (var (client, who) in _clients)
        {
            var part = _owner is { } owner ? Access.Of(who.UserId, owner.UserId, owner.Helpers, _isShared.Value) : Part.Nobody;
            _clients.TryUpdate(client, (who.UserId, part), who);

            if (part == Part.Nobody)
            {
                _word.SetFor(client, null);
            }
        }

        _seats.Value++;
        ShowVideo();
    }

    private void ShowVideo()
    {
        lock (_gate)
        {
            var filming = _filming.Value;
            int[] viewers = filming?.Camera == null ? [] : [.. _clients.Where(c => c.Value.Part > Part.Nobody && c.Key != filming.ClientSessionId).Select(c => c.Key)];

            if (viewers.Length == 0)
            {
                _showing?.Stop();
                _showing = null;
            }
            else if (_showing is { IsEnded: false } showing && showing.Input == filming!.Camera)
            {
                showing.SetAudience(MediaTargets.To(viewers));
            }
            else
            {
                _showing = Video.Play(MediaTargets.To(viewers), Surface, filming!.Camera!);
            }
        }
    }

    /// <summary>Opens the walk to everybody with its link, or closes it again. Everybody who is watching then loses the walk at once.</summary>
    private async Task ShareAsync(bool share)
    {
        Require(Part.Helper);

        if (share)
        {
            // What others get is checked before the first of them can come
            await CheckListAsync();
        }
        else
        {
            _isShared.Value = false;
            Seat();
        }

        await using (var db = await OpenAsync())
        {
            await db.ExecuteAsync("UPDATE snag_walk SET shared = @share WHERE room = @Room", new { share, Room });
        }

        _isShared.Value = share;
        Seat();
    }

    /// <summary>Whether others may read a text. The words on the app's own buttons need no check.</summary>
    private bool Passed(string text) => text.Length == 0 || Briefs.Any(b => b.Brief == text) || _checked.Passed(text);

    /// <summary>True when a check refused the text, so that its owner can be told that only they see it.</summary>
    private bool Refused(string text) => _checked.Refused(text);

    /// <summary>The texts that others would read and that no check has looked at.</summary>
    private List<string> Open() => _walk.Value?.Texts().Where(t => !Passed(t) && _checked.IsOpen(t)).ToList() ?? [];

    private void CheckList()
    {
        if (_isShared.Value && Open().Count > 0)
        {
            Task.Run(CheckListAsync).ObserveInBackground();
        }
    }

    private async Task CheckListAsync()
    {
        await _checking.WaitAsync();
        var why = Unchecked.Nothing;

        try
        {
            while (why == Unchecked.Nothing && _owner is { } owner && Open() is { Count: > 0 } open)
            {
                foreach (var text in open)
                {
                    (var isFit, why) = await TryCheckAsync(text, owner.UserId);

                    if (isFit is not { } fit)
                    {
                        // Not checked, so others don't get it. The owner's page says so.
                        break;
                    }

                    _checked.Set(text, fit);
                    SaveCheck(text, fit);
                }
            }
        }
        finally
        {
            _unchecked = why;
            _checkFailures = why == Unchecked.Failed ? _checkFailures + 1 : 0;
            _checking.Release();
            _seats.Value++;
        }

        if (why == Unchecked.Failed)
        {
            RetryLater(_checkFailures);
        }
    }

    /// <summary>
    /// Tries the list again after a while, as long as somebody is here. A day that is used up is not tried on a timer: the next change of the list
    /// or the next person who comes tries it.
    /// </summary>
    private void RetryLater(int failures)
    {
        if (_clients.IsEmpty || Interlocked.Exchange(ref _retrying, 1) == 1)
        {
            return;
        }

        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Checks.RetryAfter(failures), app.StoppingToken);
            }
            catch (OperationCanceledException)
            {
                // The instance stops, and the walk checks what is open when it starts again
                return;
            }
            finally
            {
                _retrying = 0;
            }

            CheckList();
        }).ObserveInBackground();
    }

    /// <returns>Null when the text could not be checked, or the person's checks of the day are used up.</returns>
    private async Task<bool?> CheckTextAsync(string text, string payer) => (await TryCheckAsync(text, payer)).IsFit;

    /// <returns>No answer and the reason, when the text was not checked.</returns>
    private async Task<(bool? IsFit, Unchecked Why)> TryCheckAsync(string text, string payer)
    {
        try
        {
            return await TakeAsync(payer, Use.Check) ? (await Guard.IsFitTextAsync(text), Unchecked.Nothing) : (null, Unchecked.DayUsedUp);
        }
        catch (Exception e)
        {
            // What isn't checked isn't shown to others, so nothing wrong gets out
            Log.Instance.Warning($"A text in walk {Tag} was not checked, so others don't get it: {Walk.Kind(e)}");
            return (null, Unchecked.Failed);
        }
    }

    private void ShowWord(Word? word, Func<Part, bool> to)
    {
        foreach (var (client, who) in _clients)
        {
            if (to(who.Part))
            {
                _word.SetFor(client, word);
            }
        }
    }

    /// <summary>Shows words to the owner's devices at once, and to those who watch only when a check has passed them.</summary>
    private void ShowOwnWord(string text, string payer)
    {
        var word = new Word(text, false, Interlocked.Increment(ref _beat));
        ShowWord(word, part => part >= Part.Helper);

        if (Watchers == 0)
        {
            return;
        }

        Task.Run(async () =>
        {
            if (await CheckTextAsync(text, payer) == true && _filming.Value != null)
            {
                ShowWord(word, part => part == Part.Watcher);
            }
        }).ObserveInBackground();
    }

    /// <summary>Somebody writes to the person filming. The line is spoken on the filming phone, because the person looks at the wall and not at the phone.</summary>
    private async Task WriteAsync(string text)
    {
        var part = Require(Part.Watcher, "This walk isn't shared.");
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        text = Walk.Clean(text, LongestNote);

        if (text.Length == 0 || _filming.Value is not { } filming || _owner is not { } owner)
        {
            return;
        }

        if (filming.ClientSessionId == client)
        {
            Hear(text, null);
            return;
        }

        if (part >= Part.Helper)
        {
            ShowOwnWord(text, owner.UserId);
            await SpeakAsync(filming, text, owner.UserId, Use.Line);
            return;
        }

        if (!await TakeAsync(userId, Use.Note))
        {
            throw new UserException(Limits.Enough(Use.Note));
        }

        switch (await CheckTextAsync(text, userId))
        {
            case null:
                throw new UserException("That couldn't be checked, so it wasn't sent. Try again.");
            case false:
                throw new UserException("That wasn't sent.");
        }

        ShowWord(new Word(text, true, Interlocked.Increment(ref _beat)), part => part > Part.Nobody);
        Speak(filming, text);
    }

    /// <summary>Speaks only while the person's day has lines left. Without them the words are still on the screen.</summary>
    private async Task SpeakAsync(Filming filming, string text, string payer, Use use)
    {
        if (await TakeAsync(payer, use))
        {
            Speak(filming, text);
        }
    }

    private void Speak(Filming filming, string text) =>
        Audio.Speak(MediaTargets.To([filming.ClientSessionId]), text, new SpeechOptions { Model = SpeechGeneratorModel.Gemini38FlashLiteTts, Voice = "Kore" });
}

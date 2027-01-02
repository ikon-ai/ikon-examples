/// <summary>A person's comparisons, their links, and how a person is forgotten.</summary>
public partial class RedlineApp
{
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);

    /// <summary>A safety model reads the words of a link in pieces of this size, and at most this many pieces.</summary>
    private const int CheckPiece = 6000;

    private const int MostCheckPieces = 8;

    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    [Ikon.Teleport.Teleport]
    private sealed partial record Stopped(string Id);

    // An instance does not receive its own signals, so the one that sends a signal also does itself what the others do when they receive it
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();
    private static readonly GlobalSignal<Stopped> LinkStopped = new();

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached or gave no scores. What nobody could check gets no link.</summary>
        NotChecked,
    }

    /// <summary>What a page says in place of a comparison that it can't show.</summary>
    /// <param name="IsFailed">The database could not be read. Otherwise the comparison is private or gone.</param>
    private sealed record Missing(string Id, bool IsFailed);

    private readonly ClientReactive<Missing?> _missing = new(null);

    // The comparison that a page is opening, for the page to say so
    private readonly ClientReactive<string?> _opening = new(null);

    // What somebody with the link would get, while the owner looks at it before the link is made. The page then draws exactly this, as a reader's page does
    private readonly ClientReactive<string?> _preview = new(null);

    /// <summary>Opens a saved comparison: one's own with both versions, or somebody else's by the address of its link, with its changed words only.</summary>
    /// <param name="byLink">The page was opened by the comparison's address. Such a page says so when it is gone, and any other stays as it is.</param>
    private async Task OpenAsync(int client, string userId, string id, bool byLink)
    {
        // What cannot be an id is not looked up
        if (!Stored.MayBeId(id))
        {
            _missing.SetFor(client, new Missing("", false));
            return;
        }

        // Whatever the person does on the page before this read is back begins another turn, and the read is then dropped
        var since = DateTimeOffset.UtcNow;
        var turn = _turns.Begin(client);
        _opening.SetFor(client, id);
        CompareRow? row;
        Loaded? loaded = null;

        try
        {
            row = await ReadAsync(id, userId).WaitAsync(LongestRead);

            // The owner may have come by the address of the link. Their comparison is known by its own id
            loaded = row is { IsMine: true } ? await LoadAsync(row.Id, row) : null;
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Comparison {Short(id)} could not be read for user {userId}: {e.GetType().Name}");
            Fail(true);
            return;
        }

        if (app.Clients[client] == null || !_turns.IsStill(client, turn))
        {
            return;
        }

        // A read that was under way when the person deleted this comparison on another page, or all of their data, does not put it back on the page
        if (row == null || (row.IsMine ? loaded == null || _keeping.IsForgottenSince(userId, since) || _works.IsDeletedSince(row.Id, since) : row.Reader == null))
        {
            if (row is { IsMine: true })
            {
                _loaded.TryRemove(row.Id, out _);
                _notes.TryRemove(row.Id, out _);
            }

            Fail(false);
            return;
        }

        _missing.SetFor(client, null);
        Leave(client);
        _shown.SetFor(client, loaded != null
            ? Of(loaded, _notes.GetValueOrDefault(row.Id) ?? new Explanations([], true), isSample: false, row.IsShared ? row.Link ?? "" : null, isExplaining: _explaining == row.Id)
            : new Shown(new object(), "", id, row.Reader!, "", 0, IsSample: false, IsShared: true, IsReader: true, IsExplaining: false));
        DropUnsaved();

        void Fail(bool isFailed)
        {
            if (app.Clients[client] == null || !_turns.IsStill(client, turn))
            {
                return;
            }

            _opening.SetFor(client, null);

            if (byLink)
            {
                _missing.SetFor(client, new Missing(id, isFailed));
            }
            else
            {
                _problem.SetFor(client, isFailed ? "The comparison can't be read right now. Try again in a moment." : "The comparison is gone.");
            }
        }
    }

    private string? WhyNotShare(Shown shown) =>
        shown.IsExplaining ? "The changes are still being explained."
        : shown.Id.Length == 0 ? "This comparison isn't saved, so it can't have a link."
        : _works.IsTaken(shown.Key) ? "A link is being made for this comparison."
        : null;

    /// <summary>Shows the owner what somebody with a link would get, exactly as a reader's page draws it. Nothing is shared yet.</summary>
    private async Task PreviewAsync()
    {
        if (_shown.Value is not { IsReader: false, IsSample: false } shown || !_loaded.TryGetValue(shown.Key, out var loaded))
        {
            return;
        }

        if (WhyNotShare(shown) is { } whyNot)
        {
            throw new UserException(whyNot);
        }

        _problem.Value = null;
        _preview.Value = Sheet.Shared(loaded.Compared, loaded.Changes, _notes.GetValueOrDefault(loaded.Key) ?? Explanations.None);
    }

    /// <summary>Gives the comparison on the page a link to what the owner has just looked at, after a safety model has read every word of it. One that could not be checked gets none.</summary>
    private async Task ShareAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (_shown.Value is not { IsReader: false, IsSample: false } shown || !_loaded.TryGetValue(shown.Key, out var loaded) || _preview.Value is not { } reader)
        {
            return;
        }

        if (WhyNotShare(shown) is { } whyNot)
        {
            throw new UserException(whyNot);
        }

        // One thing at a time writes to a comparison. A second press, or "Explain the rest" on another page, waits for this
        if (_works.Take(loaded.Key) is not { } hold)
        {
            throw new UserException("A link is being made for this comparison.");
        }

        try
        {
            var since = DateTimeOffset.UtcNow;
            var words = Sheet.SharedWords(reader);

            // The words themselves are not put into the message: the platform writes a refused press to its log
            if (words.Any(w => Decency.Address(w) != null))
            {
                throw new UserException("Changes that show a link, an email address or a phone number can't be shared.");
            }

            var pieces = Pieces(words).ToList();

            if (pieces.Count > MostCheckPieces)
            {
                throw new UserException("These changes are too long to be checked for a link.");
            }

            if (await WhyNotAsync(userId, Costly.Link) is { } reason)
            {
                throw new UserException(reason);
            }

            foreach (var piece in pieces)
            {
                switch (await CheckAsync(userId, piece))
                {
                    case Checked.Refused:
                        throw new UserException("The safety check refused this comparison, so it can't have a link.");
                    case Checked.NotChecked:
                        throw new UserException("A link can't be made right now. Try again in a moment.");
                }
            }

            // The comparison was deleted, or all of the person's data, while the words were checked
            if (_keeping.IsForgottenSince(userId, since) || _works.IsDeletedSince(loaded.Id, since) || !_loaded.ContainsKey(loaded.Key))
            {
                throw new UserException("The comparison was deleted, so it got no link.");
            }

            // What a reader gets is the text that was just checked, word for word, and it is never made again from the versions. Each sharing has an address of its own
            var link = NewId();

            if (!await ShareRowAsync(loaded.Id, userId, reader, link))
            {
                throw new UserException("The comparison was deleted on another page, so it got no link.");
            }

            SetShared(loaded.Id, link);
        }
        finally
        {
            _works.Release(loaded.Key, hold);

            if (app.Clients[client] != null)
            {
                _preview.SetFor(client, null);
            }
        }

        await LoadCardsAsync(userId);
    }

    private static IEnumerable<string> Pieces(IReadOnlyList<string> words)
    {
        var piece = new StringBuilder();

        foreach (var word in words)
        {
            for (var at = 0; at < word.Length; at += CheckPiece)
            {
                var part = word.Substring(at, Math.Min(CheckPiece, word.Length - at));

                if (piece.Length > 0 && piece.Length + part.Length > CheckPiece)
                {
                    yield return piece.ToString();
                    piece.Clear();
                }

                piece.Append(part).Append('\n');
            }
        }

        if (piece.Length > 0)
        {
            yield return piece.ToString();
        }
    }

    private async Task UnshareAsync()
    {
        if (_shown.Value is not { IsReader: false, Id: { Length: > 0 } id } shown)
        {
            return;
        }

        if (_works.Take(shown.Key) is not { } hold)
        {
            throw new UserException("A link is being made for this comparison. Stop sharing when it is done.");
        }

        string? link;

        try
        {
            link = await UnshareRowAsync(id, ReactiveScope.UserId);
        }
        finally
        {
            _works.Release(shown.Key, hold);
        }

        if (link == null)
        {
            throw new UserException("This comparison is gone.");
        }

        SetShared(id, null);
        await LoadCardsAsync(ReactiveScope.UserId);

        if (link.Length > 0)
        {
            await TellStoppedAsync(link);
        }
    }

    /// <param name="link">The address of the link, or null when the comparison has none any more.</param>
    private void SetShared(string id, string? link)
    {
        foreach (var page in app.Clients)
        {
            if (_shown.ValueFor(page.SessionId) is { IsReader: false } shown && shown.Id == id)
            {
                _shown.SetFor(page.SessionId, shown with { IsShared = link != null, Link = link ?? "" });
            }
        }
    }

    /// <summary>Takes a link off the pages that have it open, here and in every other instance. A page that misses this shows it until it is reloaded; the link itself opens nothing any more.</summary>
    /// <param name="link">The address of the link.</param>
    private async Task TellStoppedAsync(string link)
    {
        HearStopped(new Stopped(link));

        try
        {
            if (!await LinkStopped.PublishAsync(new Stopped(link)))
            {
                Log.Instance.Warning($"Pages that have link {Short(link)} open were not told that it stopped: the signal was not sent");
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Pages that have link {Short(link)} open were not told that it stopped: {e.GetType().Name}");
        }
    }

    private void HearStopped(Stopped stopped)
    {
        foreach (var page in app.Clients)
        {
            if (_shown.ValueFor(page.SessionId) is { IsReader: true } shown && shown.Id == stopped.Id)
            {
                _shown.SetFor(page.SessionId, null);
                _missing.SetFor(page.SessionId, new Missing(stopped.Id, false));
            }
        }
    }

    private async Task<Checked> CheckAsync(string userId, string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheck);
                var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                // An answer without scores is no check
                return scores.Count == 0 ? Checked.NotChecked : Decency.MayShow(scores) ? Checked.Passed : Checked.Refused;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} at a safety check for user {userId} failed: {e.GetType().Name}");
            }
        }

        return Checked.NotChecked;
    }

    private async Task DeleteOneAsync(string id)
    {
        // The database says whether it had a link, also when this page never read the list
        if (await DeleteAsync(id) is { Length: > 0 } link)
        {
            await TellStoppedAsync(link);
        }
    }

    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A comparison that is still on its way would write a row for them again, and their own instance still has them in memory.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var at = DateTimeOffset.UtcNow;
        IReadOnlyList<string> links = [];

        try
        {
            // The deletion itself returns the links that it took, so whichever instance deletes can tell the pages that have one open
            await _keeping.ForgetAsync(userId, at, async () => links = await DeletePersonAsync(userId, at));
        }
        finally
        {
            // Also when the database failed: the page then says so, and shows nothing that it may no longer have
            await DropFromMemoryAsync(userId);
        }

        try
        {
            if (!await SomebodyForgotten.PublishAsync(new Forgotten(userId, at.ToUnixTimeMilliseconds())))
            {
                // The rows are deleted, and the mark in the database keeps every instance from saving what began before
                Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: the signal was not sent");
            }
        }
        catch (Exception e)
        {
            // As above: the mark in the database holds without the signal
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }

        foreach (var link in links)
        {
            await TellStoppedAsync(link);
        }
    }

    /// <summary>Another instance has deleted somebody's rows and written the mark, and has told the pages that had a link of theirs open. This one deletes nothing: it only drops what it holds in memory, when it is that person's own.</summary>
    private void HearForgotten(Forgotten somebody)
    {
        _keeping.Forget(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At));
        DropFromMemoryAsync(somebody.UserId).ObserveInBackground(e => Log.Instance.Warning($"A deletion of user {somebody.UserId} could not be shown on their pages: {e.GetType().Name}"));
    }

    private async Task DropFromMemoryAsync(string userId)
    {
        // The person's own instance is the only one that has anything of theirs in memory. The mark in the database keeps every other from writing
        if (userId != UserId)
        {
            return;
        }

        _loaded.Clear();
        _notes.Clear();
        _slots.Clear();
        _mine.Value = [];

        foreach (var page in app.Clients)
        {
            var client = page.SessionId;

            // Versions that were read in and wait to be compared go too, and what is still being read is not kept when it is ready
            _oldName.SetFor(client, null);
            _newName.SetFor(client, null);
            _pasteText.SetFor(client, "");
            _pasting.SetFor(client, null);

            // A page that reads somebody else's comparison has nothing of this person's on it
            if (_shown.ValueFor(client) is not { IsReader: true })
            {
                await OpenSampleAsync(client);
            }
        }
    }
}

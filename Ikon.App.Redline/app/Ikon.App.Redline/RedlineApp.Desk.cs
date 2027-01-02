/// <summary>The two versions: how they come in, how they are compared, and how a comparison is opened and deleted.</summary>
public partial class RedlineApp
{
    private const long LargestFile = 10 * 1024 * 1024;
    private const int LongestPaste = 200_000;
    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestComparing = TimeSpan.FromSeconds(20);
    private static readonly string[] Kinds = [".pdf", ".docx", ".txt", ".md"];

    /// <summary>A comparison in memory: both versions, what code found, and how the page draws it.</summary>
    /// <param name="Key">The name by which the app has it in memory: its id, or a name of its own when it is not saved.</param>
    private sealed record Loaded(string Key, string Id, Source Old, Source New, Comparison Compared, IReadOnlyList<Change> Changes, IReadOnlyList<string> Parties, string View);

    /// <summary>The comparison that a page shows.</summary>
    /// <param name="Token">Tells this opening of the comparison from others. What arrives for an earlier opening is dropped.</param>
    /// <param name="Key">The name by which the app has it in memory.</param>
    /// <param name="Id">The id by which it is saved, or for a reader the address of the link. Empty for the ready pair and for one that could not be saved.</param>
    /// <param name="View">The comparison as the browser draws it: for its owner both versions, for a reader with a link the changed words only.</param>
    /// <param name="Notes">What was written about the changes, as the browser draws it.</param>
    /// <param name="IsExplaining">A model is writing about the changes right now.</param>
    /// <param name="Missing">How many changes have nothing written about them and no refusal either: the model was not asked, or it did not answer.</param>
    /// <param name="Link">The address of its link while its owner shares it, or nothing.</param>
    private sealed record Shown(object Token, string Key, string Id, string View, string Notes, int Changes, bool IsSample, bool IsShared, bool IsReader, bool IsExplaining, int Missing = 0, string Link = "");

    /// <summary>The versions that a page has read in and not compared yet.</summary>
    private sealed class Slots
    {
        public Source? Old { get; set; }

        public Source? New { get; set; }

        /// <summary>When the first of them began to arrive. A deletion after that keeps the comparison from being saved.</summary>
        public DateTimeOffset? Since { get; set; }
    }

    /// <summary>A file that is on its way.</summary>
    private sealed record Arrival(int Client, DateTimeOffset Since);

    /// <summary>The ready pair, compared and explained.</summary>
    private sealed record Ready(Loaded Loaded, Explanations Notes);

    private readonly ClientReactive<Shown?> _shown = new(null);

    // What the page says of the two versions that are waiting to be compared: their names, and which one is being read
    private readonly ClientReactive<string?> _oldName = new(null);
    private readonly ClientReactive<string?> _newName = new(null);
    private readonly ClientReactive<string?> _reading = new(null);
    private readonly ClientReactive<bool> _isComparing = new(false);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Card>> _mine = new([]);

    // One file at a time is read for a person, whichever of their pages sent it, and one pair at a time is compared. The pages read these, so they are drawn again when one ends
    private readonly Reactive<bool> _isReading = new(false);
    private readonly Reactive<bool> _isComparingAny = new(false);
    private Arrival? _arrival;
    private int _readBusy;
    private int _compareBusy;

    private readonly ConcurrentDictionary<int, Slots> _slots = new();

    // The person's comparisons that have been read from the database since the app started, and what was written about each
    private readonly ConcurrentDictionary<string, Loaded> _loaded = new();
    private readonly ConcurrentDictionary<string, Explanations> _notes = new();

    private Task<Ready?> _sample = Task.FromResult<Ready?>(null);

    private const string SampleKey = "sample";

    private static Loaded Build(string id, Source before, Source after, CancellationToken stop, string? key = null)
    {
        var compared = Align.Run(before, after, stop);
        var changes = Sheet.Changes(compared);
        return new Loaded(key ?? id, id, before, after, compared, changes, Parties.Of(compared.New), Sheet.View(compared, changes, before.Name, after.Name));
    }

    /// <summary>The pair that comes with the app. What is written about its changes is checked like anything a model writes, so a sentence that the versions no longer bear out is not shown here either.</summary>
    private async Task<Ready?> LoadSampleAsync()
    {
        try
        {
            var before = Reading.FromText(Samples.OldName, await app.Files.Private.ReadTextAsync(Samples.OldPath));
            var after = Reading.FromText(Samples.NewName, await app.Files.Private.ReadTextAsync(Samples.NewPath));
            var loaded = Build("", before, after, app.StoppingToken, SampleKey);
            var explainer = new Explainer(loaded.Changes, loaded.Parties);
            var refused = Draft.Read(await app.Files.Private.ReadTextAsync(Samples.NotesPath), isEnded: true).Count(c => explainer.Take(c) is { Refused: not null });

            if (refused > 0)
            {
                Log.Instance.Warning($"{refused} ready explanations are no longer borne out by the ready pair and are not shown");
            }

            // Under the ready pair nothing is counted as refused: its explanations were written once, long before this reader came
            var notes = explainer.Result(true);
            return new Ready(loaded, notes with { All = [.. notes.All.Where(e => e.Refused == null)] });
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The ready pair could not be read: {e.GetType().Name}");
            return null;
        }
    }

    private static Shown Of(Loaded loaded, Explanations notes, bool isSample, string? link, bool isExplaining) =>
        new(new object(), loaded.Key, loaded.Id, loaded.View, Sheet.Notes(loaded.Changes, notes), loaded.Changes.Count, isSample, link != null, false, isExplaining, isExplaining ? 0 : Unexplained(loaded, notes), link ?? "");

    /// <summary>How many of the changes that a comparison explains have nothing written about them and no refusal either.</summary>
    private static int Unexplained(Loaded loaded, Explanations notes) => loaded.Changes.Take(Sheet.MostExplained).Count(c => !notes.All.Any(e => e.Id == c.Id && e.Mark == c.Mark));

    /// <summary>Shows the ready pair with its ready explanations.</summary>
    private async Task OpenSampleAsync(int client)
    {
        var ready = await _sample;
        Leave(client);
        _shown.SetFor(client, ready == null ? null : Of(ready.Loaded, ready.Notes, isSample: true, link: null, isExplaining: false));
        DropUnsaved();

        // The first clause whose words changed is picked already, so the page shows at once what a pick does
        _picked.SetFor(client, SamplePick(ready));
    }

    private static int SamplePick(Ready? ready) => ready?.Loaded.Changes.FirstOrDefault(c => c.Kind == "changed")?.Id ?? 0;

    /// <summary>What a page leaves behind when it turns to another comparison. A read of a comparison that began before this is dropped when it arrives.</summary>
    private void Leave(int client)
    {
        _turns.Begin(client);
        _opening.SetFor(client, null);
        _preview.SetFor(client, null);
        _picked.SetFor(client, 0);
        _asking.SetFor(client, null);
        _answer.SetFor(client, null);
        _question.SetFor(client, "");

        // The next contract may have other parties
        _me.SetFor(client, "");
    }

    /// <summary>A comparison that could not be saved is in memory only while a page shows it.</summary>
    private void DropUnsaved()
    {
        foreach (var key in _loaded.Keys.Where(k => k.StartsWith('~')))
        {
            if (!app.Clients.Any(page => _shown.ValueFor(page.SessionId) is { } shown && shown.Key == key) && _explaining != key)
            {
                _loaded.TryRemove(key, out _);
                _notes.TryRemove(key, out _);
            }
        }
    }

    /// <summary>Somebody who has comparisons comes back to their newest. A database that is slow for two seconds is not waited for.</summary>
    private async Task OpenNewestAsync(int client, string userId)
    {
        var opening = _shown.ValueFor(client);
        var since = DateTimeOffset.UtcNow;
        IReadOnlyList<Card> mine;

        try
        {
            mine = await ReadCardsAsync(userId).WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The comparisons of user {userId} could not be listed on arrival: {e.GetType().Name}");
            LoadCardsAsync(userId).ObserveInBackground();
            return;
        }

        // A list that was read while the person deleted their data may hold what is gone
        if (_keeping.IsForgottenSince(userId, since))
        {
            return;
        }

        if (userId == UserId)
        {
            _mine.Value = mine;
        }

        // Only a page that has done nothing in the meantime: one that has begun a comparison or opened something stays where it is
        if (mine.Count > 0 && app.Clients[client] != null && ReferenceEquals(_shown.ValueFor(client), opening) && !_isNew.ValueFor(client) && !_isComparing.ValueFor(client) && _asking.ValueFor(client) == null && _picked.ValueFor(client) == SamplePick(await _sample))
        {
            await OpenAsync(client, userId, mine[0].Id, byLink: false);
        }
    }

    private async Task LoadCardsAsync(string userId)
    {
        if (userId != UserId)
        {
            return;
        }

        var since = DateTimeOffset.UtcNow;

        try
        {
            var mine = await ReadCardsAsync(userId).WaitAsync(LongestRead);

            // A list that was read while the person deleted their data may hold what is gone
            if (!_keeping.IsForgottenSince(userId, since))
            {
                _mine.Value = mine;
            }
        }
        catch (Exception e)
        {
            // The page works without the list. It is read again after the next comparison
            Log.Instance.Warning($"The comparisons of user {userId} could not be listed: {e.GetType().Name}");
        }
    }

    private string? WhyNotRead() => _isReading.Value ? "A file is being read. Add the next one when it is done." : null;

    /// <summary>One file at a time. Two pages that begin in the same moment do not both get through.</summary>
    private bool TryBeginReading()
    {
        if (Interlocked.CompareExchange(ref _readBusy, 1, 0) != 0)
        {
            return false;
        }

        _isReading.Value = true;
        return true;
    }

    private void EndReading()
    {
        Interlocked.Exchange(ref _readBusy, 0);
        _isReading.Value = false;
    }

    private Task<FileUploadResult> UploadStartAsync(FileUploadStartArgs args, bool isOld)
    {
        var whyNot = !Kinds.Contains(Path.GetExtension(args.FileName).ToLowerInvariant()) ? "Choose a PDF, a Word file (.docx) or a text file." : WhyNotRead();

        if (whyNot == null && !TryBeginReading())
        {
            whyNot = "A file is being read. Add the next one when it is done.";
        }

        _problem.Value = whyNot;

        if (whyNot == null)
        {
            // The clock of this version starts now, not when the last byte is in: "Delete my data" during a slow upload keeps it from being saved
            Interlocked.Exchange(ref _arrival, new Arrival(ReactiveScope.ClientId, DateTimeOffset.UtcNow));
            _reading.Value = isOld ? "old" : "new";
        }

        return Task.FromResult<FileUploadResult>(whyNot == null);
    }

    /// <summary>An upload that ended without a file. Only the page whose file it was frees the place.</summary>
    private void UploadFailed(string problem)
    {
        var client = ReactiveScope.ClientId;
        _problem.Value = problem;

        if (_arrival is { } arrival && arrival.Client == client && Interlocked.CompareExchange(ref _arrival, null, arrival) == arrival)
        {
            EndReading();
            _reading.Value = null;
        }
    }

    private async Task UploadCompleteAsync(FileUploadCompleteArgs args, bool isOld)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        Arrival? arrival = null;
        byte[] bytes;

        // Whatever happens below, the file does not stay on the server's disk
        try
        {
            // A file whose page had already given up its place, because the upload was reported as failed, is not read
            if (_arrival is not { } arrived || arrived.Client != client || Interlocked.CompareExchange(ref _arrival, null, arrived) != arrived)
            {
                return;
            }

            arrival = arrived;
            bytes = await File.ReadAllBytesAsync(args.LocalTempFilePath!);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A file of user {userId} could not be taken from where it arrived: {e.GetType().Name}");
            EndReading();
            _reading.Value = null;
            _problem.Value = "The file didn't arrive. Try again.";
            return;
        }
        finally
        {
            try
            {
                if (args.LocalTempFilePath is { Length: > 0 } path)
                {
                    File.Delete(path);
                }
            }
            catch (Exception e)
            {
                // The platform clears its temporary folder itself. The comparison does not depend on this
                Log.Instance.Warning($"A temporary file could not be deleted: {e.GetType().Name}");
            }
        }

        var kind = Path.GetExtension(args.FileName).ToLowerInvariant();
        var name = Stored.Name(Path.GetFileNameWithoutExtension(args.FileName), isOld ? "Earlier version" : "Later version");

        // The page is free again while the file is read
        ReadInAsync(client, userId, isOld, arrival!.Since, bytes.Length, stop => kind switch
        {
            ".pdf" => Reading.FromPages(name, Pdf.Pages(bytes, SourceLimits.Usual, stop), SourceLimits.Usual, stop),
            ".docx" => FromWord(name, bytes, stop),
            _ => Reading.FromText(name, Reading.Decode(bytes), SourceLimits.Usual, stop),
        }).ObserveInBackground(e => Log.Instance.Error($"Reading a file for user {userId} failed: {e.GetType().Name}"));
    }

    private static Source FromWord(string name, byte[] bytes, CancellationToken stop)
    {
        var (text, hasNotes) = Docx.Read(bytes, stop: stop);
        return Reading.FromText(name, text, SourceLimits.Usual, stop, hasNotes);
    }

    /// <summary>Takes text that the person pasted as one of the two versions.</summary>
    private async Task PasteAsync(bool isOld, string text)
    {
        if (text.Trim().Length == 0)
        {
            throw new UserException("Paste some text first.");
        }

        if (text.Length > LongestPaste)
        {
            throw new UserException($"This text is longer than {LongestPaste / 1000},000 characters. Add it as a file.");
        }

        if (!TryBeginReading())
        {
            throw new UserException("A file is being read. Add the next one when it is done.");
        }

        var name = isOld ? "Earlier version" : "Later version";
        _reading.Value = isOld ? "old" : "new";
        _pasting.Value = null;
        _pasteText.Value = "";
        ReadInAsync(ReactiveScope.ClientId, ReactiveScope.UserId, isOld, DateTimeOffset.UtcNow, text.Length, stop => Reading.FromText(name, text, SourceLimits.Usual, stop)).ObserveInBackground(e => Log.Instance.Error($"Reading pasted text failed: {e.GetType().Name}"));
    }

    /// <param name="since">When the file or the text began to arrive.</param>
    /// <param name="read">Makes the version from what arrived, and stops when it is told to. It runs off the page's thread, because a long PDF takes a while.</param>
    private async Task ReadInAsync(int client, string userId, bool isOld, DateTimeOffset since, long size, Func<CancellationToken, Source> read)
    {
        Task<Source>? reading = null;

        // The work itself is told to stop when the wait runs out, so a file that was made to take hours does not go on holding the server
        var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);

        try
        {
            if (size > LargestFile)
            {
                throw new SourceException($"The file is larger than {LargestFile / 1024 / 1024} MB.");
            }

            if (await WhyNotAsync(userId, Costly.Version) is { } reason)
            {
                throw new SourceException(reason);
            }

            stop.CancelAfter(LongestReading);
            reading = Task.Run(() => read(stop.Token), stop.Token);
            var source = await reading.WaitAsync(LongestReading + TimeSpan.FromSeconds(2), app.StoppingToken);

            // "Delete my data" was pressed while the file was on its way, or the page has closed: nothing of it is kept
            if (_keeping.IsForgottenSince(userId, since) || app.Clients[client] == null)
            {
                return;
            }

            var slots = _slots.GetOrAdd(client, _ => new Slots());

            lock (slots)
            {
                (slots.Old, slots.New) = isOld ? (source, slots.New) : (slots.Old, source);
                slots.Since = slots.Since is { } earlier && earlier < since ? earlier : since;
            }

            (isOld ? _oldName : _newName).SetFor(client, Said(source));
        }
        catch (Exception e)
        {
            if (e is not SourceException)
            {
                Log.Instance.Error($"Reading a version for user {userId} failed: {e.GetType().Name}");
            }

            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, e is SourceException ? e.Message : e is TimeoutException or OperationCanceledException ? "The file took too long to read. Try a smaller one." : "The file couldn't be read. Try it again.");
            }
        }
        finally
        {
            if (app.Clients[client] != null)
            {
                _reading.SetFor(client, null);
            }

            // A file that is still being read after the wait ran out holds the place until it has really stopped, so that hostile files can't pile up
            if (reading is { IsCompleted: false })
            {
                stop.Cancel();
                _ = reading.ContinueWith(_ =>
                {
                    stop.Dispose();
                    EndReading();
                }, TaskScheduler.Default);
            }
            else
            {
                stop.Dispose();
                EndReading();
            }
        }
    }

    private static string Said(Source source) => FormattableString.Invariant($"{source.Name} · {(source.Pages > 1 ? $"{source.Pages} pages" : $"{source.Paragraphs.Count} paragraphs")}{(source.HasNotes ? " · with its footnotes" : "")}");

    private string? WhyNotCompare(int client)
    {
        var slots = _slots.GetValueOrDefault(client);
        return slots?.Old == null || slots.New == null ? "Add both versions first."
            : _mine.Value.Count >= MostKept ? $"You have {MostKept} comparisons, the most you can keep. Delete one first."
            : _isComparingAny.Value ? "A comparison is being made. Start the next one when it is done."
            : null;
    }

    /// <summary>Compares the two versions that the page has read in. The page is free again at once.</summary>
    private async Task CompareAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (WhyNotCompare(client) is { } whyNot)
        {
            throw new UserException(whyNot);
        }

        if (Interlocked.CompareExchange(ref _compareBusy, 1, 0) != 0)
        {
            throw new UserException("A comparison is being made. Start the next one when it is done.");
        }

        _isComparingAny.Value = true;
        _slots.TryRemove(client, out var slots);
        var (before, after, since) = (slots!.Old!, slots.New!, slots.Since ?? DateTimeOffset.UtcNow);
        (_oldName.Value, _newName.Value, _isNew.Value, _isComparing.Value, _problem.Value) = (null, null, false, true, null);
        RunCompareAsync(client, userId, before, after, since).ObserveInBackground(e => Log.Instance.Error($"Comparing for user {userId} failed: {e.GetType().Name}"));
    }

    private async Task RunCompareAsync(int client, string userId, Source before, Source after, DateTimeOffset since)
    {
        var isShown = false;

        try
        {
            var clock = Stopwatch.StartNew();
            var id = NewId();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            stop.CancelAfter(LongestComparing);
            var loaded = await Task.Run(() => Build(id, before, after, stop.Token), stop.Token);
            var compared = clock.Elapsed.TotalSeconds;
            var saved = await KeepAsync(userId, since, () => SaveAsync(id, userId, before, after, loaded.Changes.Count, since), $"comparison {Short(id)}");

            // "Delete my data" was pressed while the versions were on their way, so nothing of them is kept or shown
            if (saved == Saved.Forgotten)
            {
                return;
            }

            if (saved == Saved.Refused)
            {
                throw new UserException($"You have {MostKept} comparisons, the most you can keep. Delete one first.");
            }

            // A comparison that could not be saved is still shown. It has no link and is gone when the page closes, and the page says so
            if (saved == null)
            {
                loaded = loaded with { Id = "", Key = $"~{id}" };
                Tell(client, "This comparison couldn't be saved, so it is here only while this page shows it.");
            }
            else
            {
                await LoadCardsAsync(userId);
            }

            // "Delete my data" may have been pressed while the list was read or a save was tried again. Nothing of the two versions goes back into memory, onto a page or to the model after it
            if (_keeping.IsForgottenSince(userId, since))
            {
                return;
            }

            _loaded[loaded.Key] = loaded;

            if (_keeping.IsForgottenSince(userId, since))
            {
                _loaded.TryRemove(loaded.Key, out _);
                return;
            }

            var shown = Of(loaded, new Explanations([], false), isSample: false, link: null, isExplaining: loaded.Changes.Count > 0);

            if (app.Clients[client] != null)
            {
                Leave(client);
                _shown.SetFor(client, shown);
                _isComparing.SetFor(client, false);
            }

            isShown = true;
            DropUnsaved();

            // Numbers only, never a word of a contract
            Log.Instance.Debug(FormattableString.Invariant(
                $"A comparison for user {userId}: {loaded.Compared.Old.Count} and {loaded.Compared.New.Count} clauses, {loaded.Changes.Count} changes, {loaded.Compared.Pairs.Count(p => p.IsQuiet)} set aside, compared in {compared:0.00} s"));

            if (loaded.Changes.Count > 0)
            {
                await ExplainAsync(userId, loaded, since, clock);
            }
            else if (saved != null)
            {
                await SaveNotesAsync(id, userId, Explanations.None, since);
                _notes[id] = Explanations.None;
            }
        }
        catch (Exception e)
        {
            if (e is not UserException)
            {
                Log.Instance.Error($"Comparing for user {userId} failed: {e.GetType().Name}");
            }

            Tell(client, e is UserException ? e.Message : e is OperationCanceledException ? "These two versions took too long to compare. Try shorter ones." : "The comparison didn't work. Try the two versions again.");

            // The two versions are still there to try again, unless the person has deleted their data or has added others since
            if (!isShown && !_keeping.IsForgottenSince(userId, since) && app.Clients[client] != null && _slots.TryAdd(client, new Slots { Old = before, New = after, Since = since }))
            {
                _oldName.SetFor(client, Said(before));
                _newName.SetFor(client, Said(after));
            }
        }
        finally
        {
            Interlocked.Exchange(ref _compareBusy, 0);
            _isComparingAny.Value = false;

            if (app.Clients[client] != null)
            {
                _isComparing.SetFor(client, false);
            }
        }
    }

    private void Tell(int client, string problem)
    {
        if (app.Clients[client] != null)
        {
            _problem.SetFor(client, problem);
        }
    }

    /// <summary>One of the person's comparisons, from memory or from what the database gave.</summary>
    private async Task<Loaded?> LoadAsync(string id, CompareRow row)
    {
        if (_loaded.TryGetValue(id, out var loaded))
        {
            return loaded;
        }

        if (JsonSerializer.Deserialize<Body>(row.Body, Stored.Json) is not { Old.Paragraphs: not null, New.Paragraphs: not null } body)
        {
            return null;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        stop.CancelAfter(LongestComparing);
        loaded = await Task.Run(() => Build(id, body.Old, body.New, stop.Token), stop.Token);
        _notes.TryAdd(id, JsonSerializer.Deserialize<Explanations>(row.Notes, Stored.Json) is { All: not null } notes ? notes : new Explanations([], true));
        return _loaded.GetOrAdd(id, loaded);
    }

    /// <summary>Deletes one comparison, with both versions and its link.</summary>
    /// <returns>The address of the link that it had, or null.</returns>
    private async Task<string?> DeleteAsync(string id)
    {
        var userId = ReactiveScope.UserId;

        // A read of it that is under way on another page does not put it back
        _works.Delete(id, DateTimeOffset.UtcNow);
        var link = await DeleteRowAsync(id, userId);
        _works.Delete(id, DateTimeOffset.UtcNow);
        _loaded.TryRemove(id, out _);
        _notes.TryRemove(id, out _);
        _mine.Value = [.. _mine.Value.Where(c => c.Id != id)];

        // No page of the person goes on showing it
        foreach (var page in app.Clients)
        {
            if (_shown.ValueFor(page.SessionId) is { IsReader: false } shown && shown.Id == id)
            {
                await OpenSampleAsync(page.SessionId);
            }
        }

        return link;
    }

    /// <summary>A page that closes takes the versions it had read in with it, and frees the place of a file that was still arriving.</summary>
    private void Depart(int client)
    {
        if (_arrival is { } arrival && arrival.Client == client && Interlocked.CompareExchange(ref _arrival, null, arrival) == arrival)
        {
            EndReading();
        }

        _slots.TryRemove(client, out _);
        _takes.TryRemove(client, out _);
        _turns.Leave(client);
        DropUnsaved();
    }
}

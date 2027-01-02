/// <summary>The documents: the ready ones, a person's own, and how one is added, opened and deleted.</summary>
public partial class FootnoteApp
{
    private const long LargestFile = 10 * 1024 * 1024;
    private const int LongestPaste = 200_000;
    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(30);
    private static readonly string[] Kinds = [".pdf", ".txt", ".md"];

    /// <summary>The document that a page shows.</summary>
    /// <param name="Json">Its paragraphs as the browser draws them. Empty while it is being read.</param>
    private sealed record Open(string Id, string Name, int Pages, bool IsSample, string Json);

    /// <summary>The ready documents with the answer that the first page shows.</summary>
    private sealed record Ready(IReadOnlyList<Indexed> Shelf, Answer? First);

    // Which documents the page is asking: the person's own, or the ready ones
    private readonly ClientReactive<bool> _isMine = new(false);
    private readonly ClientReactive<Open?> _open = new(null);

    // A document that is on its way in, as the page that sent it sees it
    private readonly ClientReactive<string?> _adding = new(null);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<DocCard>> _mine = new([]);

    // One document at a time is read for a person, whichever of their pages sent it. The place is held from the moment a file begins to arrive until its reading has really ended
    private readonly Reactive<bool> _isAdding = new(false);
    private readonly OneAtATime _place = new();

    // The hold of the page whose file is still arriving, or null
    private OneAtATime.Hold? _arriving;

    // The list of the person's documents could not be read, so the page says so and offers to try again
    private readonly Reactive<bool> _isMineUnread = new(false);

    // Which read or press each page is waiting for (Library/Rules.cs)
    private readonly Turns _turns = new();

    // The person's documents that have been read from the database since the app started, ready for a question
    private readonly ConcurrentDictionary<string, Indexed> _loaded = new();
    private readonly ConcurrentDictionary<string, string> _drawn = new();

    private Task<Ready> _samples = Task.FromResult(new Ready([], null));

    /// <summary>The documents that come with the app. The answer of the first page is put together again from its draft, so a sentence that the documents no longer confirm is not shown here either.</summary>
    private async Task<Ready> LoadSamplesAsync()
    {
        try
        {
            var shelf = new List<Indexed>();

            foreach (var sample in Samples.All)
            {
                shelf.Add(new Indexed(Layout.FromText(sample.Id, sample.Name, await app.Files.Private.ReadTextAsync(sample.Path))));
            }

            var checker = new Checker(Samples.First, Search.For(Samples.First, shelf), shelf);
            var refused = Draft.Read(await app.Files.Private.ReadTextAsync(Samples.FirstDraft), isEnded: true).Count(c => checker.Take(c) != null);

            if (refused > 0)
            {
                Log.Instance.Warning($"{refused} sentences of the ready answer are no longer confirmed by the ready documents and are not shown");
            }

            // The ready answer shows no refusals, because its draft was written in advance and not for this reader
            return new Ready(shelf, checker.Answer(isDone: true) with { Refused = [] });
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The ready documents could not be read: {e.GetType().Name}");
            return new Ready([], null);
        }
    }

    private string Drawn(Doc doc) => _drawn.GetOrAdd(doc.Id, _ => JsonSerializer.Serialize(doc.Blocks.Select(b => new { p = b.Page, h = b.IsHeading, t = b.Text }), Stored.Json));

    private static Open Of(Doc doc, bool isSample, string json) => new(doc.Id, doc.Name, doc.Pages, isSample, json);

    /// <summary>Shows the ready documents with their ready answer.</summary>
    private async Task OpenSamplesAsync(int client)
    {
        var ready = await _samples;
        _isMine.SetFor(client, false);
        _asking.SetFor(client, null);
        Hush(client);
        _answer.SetFor(client, ready.First is { } first ? new Shown(new object(), first, JsonSerializer.Serialize(first, Stored.Json), null, false, false) : null);
        var doc = (ready.Shelf.FirstOrDefault(d => d.Doc.Id == ready.First?.Notes.FirstOrDefault()?.Doc) ?? ready.Shelf.FirstOrDefault())?.Doc;
        _open.SetFor(client, doc == null ? null : Of(doc, true, Drawn(doc)));
    }

    /// <summary>Somebody who has documents comes back to their newest answer, or to their newest document when they have no answer. The list of documents and the list of answers are each waited for two seconds at most.</summary>
    /// <param name="turn">The page's turn at its arrival. A page that has done anything since stays where it is.</param>
    private async Task OpenMineAsync(int client, string userId, object turn)
    {
        var (opening, began) = (_answer.ValueFor(client), DateTimeOffset.UtcNow);
        IReadOnlyList<DocCard> mine;
        string? newest = null;

        try
        {
            mine = await ReadDocsAsync(userId).WaitAsync(TimeSpan.FromSeconds(2));
            newest = mine.Count == 0 ? null : (await ReadAnswersAsync(userId).WaitAsync(TimeSpan.FromSeconds(2))).FirstOrDefault()?.Id;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The documents of user {userId} could not be listed on arrival: {e.GetType().Name}");
            LoadMineAsync(userId).ObserveInBackground();
            return;
        }

        // What was read before the person deleted their data is not put back
        if (_keeping.IsForgottenSince(userId, began))
        {
            return;
        }

        if (userId == UserId)
        {
            _mine.Value = mine;
            _isMineUnread.Value = false;
        }

        // Only a page that has done nothing in the meantime: one that has asked or opened something stays where it is
        if (mine.Count == 0 || app.Clients[client] == null || !_turns.IsStill(client, turn) || !ReferenceEquals(_answer.ValueFor(client), opening) || _asking.ValueFor(client) != null || _adding.ValueFor(client) != null)
        {
            return;
        }

        if (newest != null)
        {
            await OpenAnswerAsync(client, userId, newest, byLink: false);
        }

        // Without an answer to come back to, or when it could not be read, the page shows the newest document
        if (ReferenceEquals(_answer.ValueFor(client), opening))
        {
            _isMine.SetFor(client, true);
            _answer.SetFor(client, null);
            await OpenDocAsync(client, userId, mine[^1].Id);
        }
    }

    private async Task LoadMineAsync(string userId)
    {
        if (userId != UserId)
        {
            return;
        }

        var began = DateTimeOffset.UtcNow;

        try
        {
            var mine = await ReadDocsAsync(userId).WaitAsync(LongestRead);

            // A list that was read before the person deleted their data would put the deleted documents back on the page
            if (!_keeping.IsForgottenSince(userId, began))
            {
                _mine.Value = mine;
                _isMineUnread.Value = false;
            }
        }
        catch (Exception e)
        {
            // The ready documents work without the list. The page says that the person's own can't be read, and offers to try again
            Log.Instance.Warning($"The documents of user {userId} could not be listed: {e.GetType().Name}");
            _isMineUnread.Value = true;
        }
    }

    /// <summary>One of the person's documents, from memory or from the database.</summary>
    private async Task<Indexed?> LoadAsync(string id, string userId)
    {
        if (_loaded.TryGetValue(id, out var loaded))
        {
            return loaded;
        }

        var began = DateTimeOffset.UtcNow;

        if (await ReadDocAsync(id, userId).WaitAsync(LongestRead) is not { } doc)
        {
            return null;
        }

        var indexed = await Task.Run(() => new Indexed(doc));

        // A document that was deleted while it was read is gone, and is not put back
        if (_keeping.IsForgottenSince(userId, began))
        {
            return null;
        }

        return _mine.Value.Any(c => c.Id == id) ? _loaded.GetOrAdd(id, indexed) : indexed;
    }

    /// <summary>The documents that a question is asked of: the ready ones, or all of the person's own.</summary>
    private async Task<IReadOnlyList<Indexed>> ShelfAsync(string userId, bool isMine)
    {
        if (!isMine)
        {
            return (await _samples).Shelf;
        }

        var shelf = new List<Indexed>();

        foreach (var card in _mine.Value)
        {
            if (await LoadAsync(card.Id, userId) is { } indexed)
            {
                shelf.Add(indexed);
            }
        }

        return shelf;
    }

    private async Task OpenDocAsync(int client, string userId, string id)
    {
        if (Samples.Of(id) != null)
        {
            var doc = (await _samples).Shelf.FirstOrDefault(d => d.Doc.Id == id)?.Doc;
            _open.SetFor(client, doc == null ? null : Of(doc, true, Drawn(doc)));
            return;
        }

        if (!Stored.MayBeId(id) || _mine.Value.FirstOrDefault(c => c.Id == id) is not { } card)
        {
            return;
        }

        if (_loaded.TryGetValue(id, out var ready))
        {
            _open.SetFor(client, Of(ready.Doc, false, Drawn(ready.Doc)));
            return;
        }

        var before = _open.ValueFor(client);
        _open.SetFor(client, new Open(id, card.Name, card.Pages, false, ""));

        // A document that can't be shown leaves the page on the one it had. Without one, its tab stays and can be pressed again
        void PutBack()
        {
            if (before is { Json.Length: > 0 })
            {
                _open.SetFor(client, before);
            }
        }

        try
        {
            var indexed = await LoadAsync(id, userId);

            // The page may have closed or turned to another document while this one was read
            if (app.Clients[client] != null && _open.ValueFor(client) is { Json.Length: 0 } now && now.Id == id)
            {
                if (indexed == null)
                {
                    _problem.SetFor(client, "That document is gone.");
                    PutBack();
                    await LoadMineAsync(userId);
                }
                else
                {
                    _open.SetFor(client, Of(indexed.Doc, false, Drawn(indexed.Doc)));
                }
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Document {Short(id)} could not be read for user {userId}: {e.GetType().Name}");

            if (app.Clients[client] != null && _open.ValueFor(client) is { Json.Length: 0 } now && now.Id == id)
            {
                _problem.SetFor(client, "The document can't be read right now. Try again in a moment.");
                PutBack();
            }
        }
    }

    /// <summary>Turns the page to the person's own documents or to the ready ones. The answer on the page belongs to the documents it was asked of, so it is taken off.</summary>
    private async Task SetShelfAsync(bool isMine)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (_isMine.Value == isMine)
        {
            return;
        }

        Turn(client);

        if (!isMine)
        {
            await OpenSamplesAsync(client);
            return;
        }

        if (_mine.Value.Count == 0)
        {
            return;
        }

        _isMine.Value = true;
        _answer.Value = null;
        _asking.Value = null;
        Hush(client);
        await OpenDocAsync(client, userId, _mine.Value[^1].Id);
    }

    /// <summary>The person did something on a page, so a slow read that began before it no longer changes the page.</summary>
    private object Turn(int client)
    {
        _opening.SetFor(client, null);
        return _turns.Begin(client);
    }

    private string? WhyNotAdd() =>
        _isAdding.Value ? "A document is being read. Add the next one when it is done."
        : _mine.Value.Count >= MostDocs ? $"You have {MostDocs} documents, the most there can be. Delete one first."
        : null;

    /// <summary>One document at a time. Two pages that begin in the same moment do not both get through.</summary>
    private OneAtATime.Hold? TryBeginAdding(int client)
    {
        var hold = _place.Take(client, DateTimeOffset.UtcNow);

        if (hold != null)
        {
            _isAdding.Value = true;
        }

        return hold;
    }

    /// <summary>Gives the place back, when this hold still has it.</summary>
    private void EndAdding(OneAtATime.Hold? hold)
    {
        if (_place.Release(hold))
        {
            _isAdding.Value = false;
        }
    }

    /// <summary>The hold of a page whose file is still arriving. It is handed out once: to the end of the upload, to its failure, or to the closing of the page.</summary>
    private OneAtATime.Hold? TakeArriving(int client) =>
        Volatile.Read(ref _arriving) is { } hold && hold.Page == client && ReferenceEquals(Interlocked.CompareExchange(ref _arriving, null, hold), hold) ? hold : null;

    private Task<FileUploadResult> UploadStartAsync(FileUploadStartArgs args)
    {
        var whyNot = !Kinds.Contains(Path.GetExtension(args.FileName).ToLowerInvariant()) ? "Choose a PDF or a text file." : WhyNotAdd();

        // The place is taken now, and what is saved in the end began now: a file that is still arriving when the person deletes their data is not saved afterwards
        var hold = whyNot == null ? TryBeginAdding(ReactiveScope.ClientId) : null;
        whyNot ??= hold == null ? WhyNotAdd() ?? "A document is being read. Add the next one when it is done." : null;
        _problem.Value = whyNot;

        if (hold != null)
        {
            Interlocked.Exchange(ref _arriving, hold);
            _adding.Value = Stored.Name(Path.GetFileNameWithoutExtension(args.FileName));
        }

        return Task.FromResult<FileUploadResult>(whyNot == null);
    }

    /// <summary>An upload failed. Only the page whose file was arriving gives the place back: a failure that is reported late does not free the place of another page's document.</summary>
    private void UploadFailed(string problem)
    {
        if (TakeArriving(ReactiveScope.ClientId) is not { } hold)
        {
            return;
        }

        EndAdding(hold);
        _adding.Value = null;
        _problem.Value = problem;
    }

    private async Task UploadCompleteAsync(FileUploadCompleteArgs args)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var hold = TakeArriving(client);
        byte[]? bytes = null;

        try
        {
            // A file whose place was given away, because its page had closed, is not read
            bytes = hold == null ? null : await File.ReadAllBytesAsync(args.LocalTempFilePath!);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A file of user {userId} could not be taken from where it arrived: {e.GetType().Name}");
        }
        finally
        {
            try
            {
                File.Delete(args.LocalTempFilePath!);
            }
            catch (Exception e)
            {
                // The platform clears its temporary folder itself. The document does not depend on this
                Log.Instance.Warning($"A temporary file could not be deleted: {e.GetType().Name}");
            }
        }

        if (hold == null)
        {
            return;
        }

        if (bytes == null)
        {
            EndAdding(hold);
            _adding.Value = null;
            _problem.Value = "The file didn't arrive. Try again.";
            return;
        }

        var (name, isPdf) = (Stored.Name(Path.GetFileNameWithoutExtension(args.FileName)), Path.GetExtension(args.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase));

        // The page is free again while the document is read
        AddAsync(client, userId, name, hold, (id, stop) => isPdf ? Layout.FromPages(id, name, Pdf.Pages(bytes, DocLimits.Usual, stop), null, stop) : Layout.FromText(id, name, Layout.Decode(bytes), null, stop), bytes.Length)
            .ObserveInBackground(e => Log.Instance.Error($"Adding a document for user {userId} failed: {e.GetType().Name}"));
    }

    /// <summary>Adds text that the person pasted.</summary>
    private async Task PasteAsync(string name, string text)
    {
        if (text.Trim().Length == 0)
        {
            throw new UserException("Paste some text first.");
        }

        if (text.Length > LongestPaste)
        {
            throw new UserException($"The text is longer than {LongestPaste / 1000},000 characters. Add it as a file.");
        }

        if (WhyNotAdd() != null || TryBeginAdding(ReactiveScope.ClientId) is not { } hold)
        {
            throw new UserException(WhyNotAdd() ?? "A document is being read. Add the next one when it is done.");
        }

        var tidy = Stored.Name(name);
        _adding.Value = tidy;
        _isPasting.Value = false;
        AddAsync(ReactiveScope.ClientId, ReactiveScope.UserId, tidy, hold, (id, stop) => Layout.FromText(id, tidy, text, null, stop), text.Length).ObserveInBackground(e => Log.Instance.Error($"Adding pasted text failed: {e.GetType().Name}"));
    }

    /// <param name="hold">The place that this document has. Its time is when the file began to arrive or the text was pasted.</param>
    /// <param name="read">Makes the document from what arrived. It runs off the page's thread, because a long PDF takes a while, and it ends when it is told to stop.</param>
    private async Task AddAsync(int client, string userId, string name, OneAtATime.Hold hold, Func<string, CancellationToken, Doc> read, long size)
    {
        var since = hold.Since;
        Task? work = null;

        try
        {
            if (size > LargestFile)
            {
                throw new DocException($"The file is larger than {LargestFile / 1024 / 1024} MB.");
            }

            if (await WhyNotAsync(userId, Costly.Document) is { } reason)
            {
                throw new DocException(reason);
            }

            var id = NewId();

            // The reading itself is told to stop after the time, not only the waiting for it. It is not disposed here, because the work may still look at it
            var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            stop.CancelAfter(LongestReading);
            var reading = Task.Run(() =>
            {
                var made = read(id, stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                return (Doc: made, Indexed: new Indexed(made));
            });
            work = reading;
            var (doc, indexed) = await reading.WaitAsync(LongestReading + TimeSpan.FromSeconds(2));

            if (await KeepAsync(userId, since, () => SaveDocAsync(userId, doc, since), $"document {Short(id)}") is not { } saved)
            {
                throw new DocException("The document couldn't be saved. Try again in a moment.");
            }

            // "Delete my data" was pressed while the document was on its way, so nothing of it is kept or shown
            if (saved == Saved.Forgotten)
            {
                return;
            }

            if (saved == Saved.Refused)
            {
                throw new DocException($"You have {MostDocs} documents, the most there can be. Delete one first.");
            }

            _loaded[id] = indexed;
            await LoadMineAsync(userId);

            // Only the page that still waits for this document is taken to it. Another finds it among its documents
            if (app.Clients[client] != null && _adding.ValueFor(client) == name)
            {
                Turn(client);
                _isMine.SetFor(client, true);
                _answer.SetFor(client, null);
                _asking.SetFor(client, null);
                Hush(client);
                _open.SetFor(client, Of(doc, false, Drawn(doc)));
            }
        }
        catch (Exception e)
        {
            var isSlow = e is TimeoutException or OperationCanceledException;

            if (e is not DocException && !isSlow)
            {
                Log.Instance.Error($"Adding a document for user {userId} failed: {e.GetType().Name}");
            }

            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, e is DocException ? e.Message : isSlow ? "The document took too long to read. Try a smaller one." : "The document couldn't be added. Try again.");
            }
        }
        finally
        {
            if (work is { IsCompleted: false })
            {
                // The reading was told to stop and has not ended yet: a page of a PDF is read to its end. The next document waits until it has, so that never two are read at once
                Log.Instance.Warning($"The reading of a document of user {userId} went on after its time");
                _ = work.ContinueWith(_ => EndAdding(hold), TaskScheduler.Default);
            }
            else
            {
                EndAdding(hold);
            }

            if (app.Clients[client] != null && _adding.ValueFor(client) == name)
            {
                _adding.SetFor(client, null);
            }
        }
    }

    /// <summary>Saves something of a person's, three times at most, and nothing that began before they deleted their data.</summary>
    /// <returns>Null when it could not be saved after every attempt.</returns>
    private async Task<Saved?> KeepAsync(string userId, DateTimeOffset since, Func<Task<Saved>> save, string what)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                var saved = await _keeping.KeepAsync(userId, since, async () => (object?)await save());
                return saved is Saved kept ? kept : Saved.Forgotten;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save {what} of user {userId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
            }
        }

        Log.Instance.Error($"The {what} of user {userId} was not saved after {SaveAttempts} attempts");
        return null;
    }

    /// <summary>Deletes one document, and with it every answer that quotes it.</summary>
    private async Task DeleteDocAsync(string id)
    {
        var userId = ReactiveScope.UserId;
        var shared = await DeleteDocRowsAsync(id, userId);
        Forget(id);
        await TellGoneAsync(shared);
        await LoadMineAsync(userId);
        _mine.Value = [.. _mine.Value.Where(c => c.Id != id)];

        // No page of the person goes on showing the document, or an answer that quotes it
        foreach (var page in app.Clients)
        {
            await LeaveAsync(page.SessionId, userId, id);
        }
    }

    private void Forget(string id)
    {
        _loaded.TryRemove(id, out _);
        _drawn.TryRemove(id, out _);
    }

    /// <summary>Takes a page off a document that is gone: to another of the person's documents, or to the ready ones.</summary>
    /// <param name="id">The document that is gone, or null when all of them are.</param>
    private async Task LeaveAsync(int client, string userId, string? id)
    {
        if (_answer.ValueFor(client) is { IsReader: false } shown && shown.Answer.Notes.Any(n => id == null ? Samples.Of(n.Doc) == null : n.Doc == id))
        {
            _answer.SetFor(client, null);
            Hush(client);
        }

        if (!_isMine.ValueFor(client) || (id != null && _open.ValueFor(client)?.Id != id))
        {
            return;
        }

        if (_mine.Value.Count == 0)
        {
            await OpenSamplesAsync(client);
        }
        else
        {
            await OpenDocAsync(client, userId, _mine.Value[^1].Id);
        }
    }

    /// <summary>A page that closes while its file is still arriving never finishes the upload, so the next document can be added.</summary>
    private void Depart(int client)
    {
        EndAdding(TakeArriving(client));
        _takes.TryRemove(client, out _);
        _turns.Leave(client);
    }
}

/// <summary>The offers: the ready ones, a person's own, and how one is added, opened and deleted.</summary>
public partial class ShortlistApp
{
    private const long LargestFile = 10 * 1024 * 1024;
    private const int LongestPaste = 200_000;
    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(30);
    private static readonly string[] Kinds = [".pdf", ".docx", ".txt", ".md"];

    /// <summary>What an offer may be at most. The page states these numbers.</summary>
    private static readonly DocLimits OfferLimits = new(Pages: 120, Chars: 300_000, Least: 40);

    /// <summary>The offer that a page shows beside the table.</summary>
    /// <param name="Json">Its paragraphs as the browser draws them.</param>
    private sealed record Open(string Id, string Name, int Pages, string Json);

    /// <summary>A table as a page draws it.</summary>
    /// <param name="Json">Everything but the ranking and the weights, which change while a weight is dragged and are sent by themselves.</param>
    private sealed record Drawn(Table Table, string Json);

    /// <summary>The ready offers with their ready comparison.</summary>
    private sealed record Ready(IReadOnlyList<Offer> Offers, Drawn? Drawn);

    // Which table the page shows: "sample", "mine" or "link"
    private readonly ClientReactive<string> _view = new("sample");
    private readonly ClientReactive<Open?> _open = new(null);

    // An offer that is on its way in, as the page that sent it sees it
    private readonly ClientReactive<string?> _adding = new(null);

    // The person's offers with their words. They are few, and all of them are needed to prove a cell
    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Offer>> _offers = new([]);

    // "loading" until the person's offers and comparison have been read, "failed" when they could not be, and then nothing
    private readonly Reactive<string> _mineState = new("loading");

    // One offer at a time is read for a person, whichever of their pages sent it. The place is held from the moment a file begins to arrive until its reading has really ended
    private readonly Reactive<bool> _isAdding = new(false);
    private readonly OneAtATime _place = new();

    // The hold of the page whose file is still arriving, or null
    private OneAtATime.Hold? _arriving;

    // Which read or press each page is waiting for (Rules/Keeping.cs)
    private readonly Turns _turns = new();

    private readonly ConcurrentDictionary<string, string> _drawnDocs = new();

    private Task<Ready> _samples = Task.FromResult(new Ready([], null));

    /// <summary>The offers that come with the app. Their comparison is put together from claims written in advance, by the same code that proves a model's claims, so a cell that the offers no longer carry is not shown as proven here either.</summary>
    private async Task<Ready> LoadSamplesAsync()
    {
        try
        {
            var offers = new List<Offer>();
            var board = Board.Empty with { Requirements = Samples.Requirements, Terms = Samples.Terms };

            foreach (var sample in Samples.All)
            {
                offers.Add(new Offer(Layout.FromText(sample.Id, sample.Name, await app.Files.Private.ReadTextAsync(sample.Path))));
                board = board.With(sample.Id, Samples.Requirements, Draft.Read(await app.Files.Private.ReadTextAsync(sample.Claims), isEnded: true));
            }

            var table = Table.Of(board, offers);

            if (table.Cells.SelectMany(c => c).Count(c => c.State is State.NotProven or State.Pending) is > 0 and var unproven)
            {
                Log.Instance.Warning($"{unproven} cells of the ready comparison are no longer proven by the ready offers");
            }

            return new Ready(offers, Draw(table));
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The ready offers could not be read: {e.GetType().Name}");
            return new Ready([], null);
        }
    }

    private static Drawn Draw(Table table) => new(table, JsonSerializer.Serialize(new { table.Requirements, table.Terms, table.Offers, table.Cells, table.RatesDay }, Stored.Json));

    private string DrawnDoc(Doc doc) => _drawnDocs.GetOrAdd(doc.Id, _ => JsonSerializer.Serialize(doc.Blocks.Select(b => new { p = b.Page, h = b.IsHeading, t = b.Text }), Stored.Json));

    private Open Of(Doc doc) => new(doc.Id, doc.Name, doc.Pages, DrawnDoc(doc));

    /// <summary>Shows the ready comparison, with its own weights.</summary>
    private async Task OpenSamplesAsync(int client)
    {
        var ready = await _samples;
        _view.SetFor(client, "sample");
        _weights.SetFor(client, null);
        _asked.SetFor(client, null);
        _open.SetFor(client, ready.Offers.Count == 0 ? null : Of(ready.Offers[0].Indexed.Doc));
    }

    /// <summary>Reads the person's offers and their comparison once, when their first page arrives. Somebody who has any comes back to them.</summary>
    /// <param name="turn">The page's turn at its arrival. A page that has done anything since stays where it is.</param>
    private async Task OpenMineAsync(int client, string userId, object turn)
    {
        if (userId != UserId)
        {
            return;
        }

        if (!await LoadMineAsync(userId))
        {
            // The page stays on the ready comparison. It says why, and "Yours" leads to "Try again"
            if (app.Clients[client] != null && _turns.IsStill(client, turn))
            {
                _problem.SetFor(client, "Your own offers and comparison can't be read right now. The sample works without them. Open \u201CYours\u201D to try again.");
            }

            return;
        }

        // Only a page that has done nothing in the meantime
        if (app.Clients[client] != null && _turns.IsStill(client, turn) && (_offers.Value.Count > 0 || BoardNow().Requirements.Count > 0))
        {
            ShowMine(client);
        }
    }

    private readonly SemaphoreSlim _loading = new(1, 1);

    // A plain field, not a reactive: an instance that starts again has nothing in memory and reads again
    private bool _isLoaded;

    /// <returns>True when the person's things are in memory.</returns>
    private async Task<bool> LoadMineAsync(string userId)
    {
        await _loading.WaitAsync();

        try
        {
            if (_isLoaded)
            {
                return true;
            }

            _mineState.Value = "loading";
            var began = DateTimeOffset.UtcNow;
            var (docs, board, version, link) = await ReadMineAsync(userId).WaitAsync(LongestRead);
            var offers = await Task.Run(() => docs.Select(d => new Offer(d)).ToList());

            // What was read before the person deleted their data is not put back
            if (!_keeping.IsForgottenSince(userId, began))
            {
                _offers.Value = offers;
                _link.Value = link;
                _isNamed.Value = link?.IsNamed ?? true;
                Reset(board ?? Board.Empty, began, version);
            }

            _isLoaded = true;
            _mineState.Value = "";
            return true;
        }
        catch (Exception e)
        {
            // The ready comparison works without it. The page says that the person's own can't be read, and offers to try again
            Log.Instance.Warning($"The offers of user {userId} could not be read: {e.GetType().Name}");
            _mineState.Value = "failed";
            return false;
        }
        finally
        {
            _loading.Release();
        }
    }

    /// <summary>Turns a page to the person's own comparison.</summary>
    private void ShowMine(int client)
    {
        _view.SetFor(client, "mine");
        _weights.SetFor(client, null);
        _asked.SetFor(client, null);
        var open = _open.ValueFor(client);

        if (open == null || _offers.Value.All(o => o.Id != open.Id))
        {
            _open.SetFor(client, _offers.Value.Count == 0 ? null : Of(_offers.Value[0].Indexed.Doc));
        }
    }

    /// <summary>The offer that a page shows beside the table: one of the ready ones, or one of the person's own.</summary>
    private async Task OpenOfferAsync(string id)
    {
        var client = ReactiveScope.ClientId;
        var offers = _view.Value == "mine" ? _offers.Value : _view.Value == "sample" ? (await _samples).Offers : [];

        if (offers.FirstOrDefault(o => o.Id == id) is { } offer && app.Clients[client] != null)
        {
            _open.SetFor(client, Of(offer.Indexed.Doc));
        }
    }

    private async Task SetViewAsync(string view)
    {
        var client = ReactiveScope.ClientId;

        if (_view.Value == "link" || _view.Value == view)
        {
            return;
        }

        _turns.Begin(client);

        if (view == "mine")
        {
            ShowMine(client);
        }
        else
        {
            await OpenSamplesAsync(client);
        }
    }

    private string? WhyNotAdd() =>
        _mineState.Value == "failed" ? "Your offers can't be read right now. Press \u201CTry again\u201D first."
        : _mineState.Value.Length > 0 ? "Your offers are still being read. Try again in a moment."
        : _isAdding.Value ? "An offer is being read. Add the next one when it is done."
        : _offers.Value.Count >= MostOffers ? $"You have {MostOffers} offers, the most a comparison takes. Delete one first."
        : null;

    /// <summary>One offer at a time. Two pages that begin in the same moment do not both get through.</summary>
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
        var whyNot = !Kinds.Contains(Path.GetExtension(args.FileName).ToLowerInvariant()) ? "Choose a PDF, a Word file (.docx) or a text file." : WhyNotAdd();

        // The place is taken now, and what is saved in the end began now: a file that is still arriving when the person deletes their data is not saved afterwards
        var hold = whyNot == null ? TryBeginAdding(ReactiveScope.ClientId) : null;
        whyNot ??= hold == null ? WhyNotAdd() ?? "An offer is being read. Add the next one when it is done." : null;
        _problem.Value = whyNot;

        if (hold != null)
        {
            Interlocked.Exchange(ref _arriving, hold);
            _adding.Value = Stored.Name(Path.GetFileNameWithoutExtension(args.FileName));
        }

        return Task.FromResult<FileUploadResult>(whyNot == null);
    }

    /// <summary>An upload failed. Only the page whose file was arriving gives the place back: a failure that is reported late does not free the place of another page's offer.</summary>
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
                // The platform clears its temporary folder itself. The offer does not depend on this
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

        var (name, kind) = (Stored.Name(Path.GetFileNameWithoutExtension(args.FileName)), Path.GetExtension(args.FileName).ToLowerInvariant());

        // The page is free again while the offer is read
        AddAsync(client, userId, name, hold, (id, stop) => kind switch
            {
                ".pdf" => Layout.FromPages(id, name, Pdf.Pages(bytes, OfferLimits, stop), OfferLimits, stop),
                ".docx" => Layout.FromText(id, name, Docx.Text(bytes, OfferLimits, stop), OfferLimits, stop),
                _ => Layout.FromText(id, name, Layout.Decode(bytes), OfferLimits, stop),
            }, bytes.Length)
            .ObserveInBackground(e => Log.Instance.Error($"Adding an offer for user {userId} failed: {e.GetType().Name}"));
    }

    /// <summary>Adds text that the person pasted.</summary>
    private async Task PasteAsync(string name, string text)
    {
        if (text.Trim().Length == 0)
        {
            throw new UserException("Paste the offer's text first.");
        }

        if (text.Length > LongestPaste)
        {
            throw new UserException($"The text is longer than {LongestPaste / 1000},000 characters. Add it as a file.");
        }

        if (WhyNotAdd() != null || TryBeginAdding(ReactiveScope.ClientId) is not { } hold)
        {
            throw new UserException(WhyNotAdd() ?? "An offer is being read. Add the next one when it is done.");
        }

        // A name of its own, also after an earlier offer was deleted: two offers called "Offer 2" could not be told apart
        var taken = _offers.Value.Select(o => o.Indexed.Doc.Name).ToHashSet(StringComparer.Ordinal);
        var tidy = Stored.Name(name) is var given && given != "Document" ? given : Enumerable.Range(1, MostOffers + 1).Select(n => $"Offer {n}").First(n => !taken.Contains(n));
        _adding.Value = tidy;
        _isPasting.Value = false;
        AddAsync(ReactiveScope.ClientId, ReactiveScope.UserId, tidy, hold, (id, stop) => Layout.FromText(id, tidy, text, OfferLimits, stop), text.Length).ObserveInBackground(e => Log.Instance.Error($"Adding pasted text failed: {e.GetType().Name}"));
    }

    /// <param name="hold">The place that this offer has. Its time is when the file began to arrive or the text was pasted.</param>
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

            if (await WhyNotAsync(userId, Costly.Offer) is { } reason)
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
                return new Offer(made);
            });
            work = reading;
            var offer = await reading.WaitAsync(LongestReading + TimeSpan.FromSeconds(2));

            if (await KeepAsync(userId, since, () => SaveOfferAsync(userId, offer.Indexed.Doc, since), $"offer {Short(id)}") is not { } saved)
            {
                throw new DocException("The offer couldn't be saved. Try again in a moment.");
            }

            // "Delete my data" was pressed while the offer was on its way, so nothing of it is kept or shown
            if (saved == Saved.Forgotten || _keeping.IsForgottenSince(userId, since))
            {
                return;
            }

            if (saved == Saved.Refused)
            {
                throw new DocException($"You have {MostOffers} offers, the most a comparison takes. Delete one first.");
            }

            _offers.Value = [.. _offers.Value.Where(o => o.Id != id), offer];
            Change(board => board, since);

            // Only the page that still waits for this offer is taken to it. Another finds it in its table
            if (app.Clients[client] != null && _adding.ValueFor(client) == name)
            {
                _turns.Begin(client);
                ShowMine(client);
                _open.SetFor(client, Of(offer.Indexed.Doc));
            }
        }
        catch (Exception e)
        {
            var isSlow = e is TimeoutException or OperationCanceledException;

            if (e is not DocException && !isSlow)
            {
                Log.Instance.Error($"Adding an offer for user {userId} failed: {e.GetType().Name}");
            }

            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, e is DocException ? e.Message : isSlow ? "The offer took too long to read. Try a smaller file." : "The offer couldn't be added. Try again.");
            }
        }
        finally
        {
            if (work is { IsCompleted: false })
            {
                // The reading was told to stop and has not ended yet: a page of a PDF is read to its end. The next offer waits until it has, so that never two are read at once
                Log.Instance.Warning($"The reading of an offer of user {userId} went on after its time");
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

    /// <summary>Deletes one offer, with what was found in it and with the link, which may quote it.</summary>
    private async Task DeleteOfferAsync(string id)
    {
        var userId = ReactiveScope.UserId;

        if (_offers.Value.All(o => o.Id != id))
        {
            return;
        }

        if (_mineState.Value.Length > 0)
        {
            throw new UserException("Your offers can't be changed until they have been read.");
        }

        if (Volatile.Read(ref _shareBusy) != 0)
        {
            throw new UserException("A link is being made for this table. Delete the offer when it is done.");
        }

        // The model stops reading the offer, and nothing more of it is sent
        StopReading(id);
        string? link;

        try
        {
            // The offer, the link and what was found in the offer go in one transaction. The comparison without the offer is saved under a number of its own, which every save that still waits is older than
            var version = _latest.Touch();
            var (board, since) = _latest.ToSave(version) ?? (BoardNow(), DateTimeOffset.UtcNow);
            link = await DeleteOfferRowsAsync(id, userId, board.Pruned([.. _offers.Value.Where(o => o.Id != id).Select(o => o.Id)]), version, since);
        }
        catch
        {
            // Nothing was deleted. What the page has is saved again, because the number taken above ended the save that was waiting
            SaveAgain();
            throw;
        }

        _offers.Value = [.. _offers.Value.Where(o => o.Id != id)];
        _drawnDocs.TryRemove(id, out _);
        _link.Value = null;
        Change(board => board, DateTimeOffset.UtcNow);

        // The pages are told after the rows are gone, so a reader's page that asks again finds nothing
        await TellGoneAsync(link);

        // No page of the person goes on showing the offer
        foreach (var page in app.Clients)
        {
            if (_open.ValueFor(page.SessionId)?.Id == id)
            {
                _open.SetFor(page.SessionId, _view.ValueFor(page.SessionId) == "mine" && _offers.Value.Count > 0 ? Of(_offers.Value[0].Indexed.Doc) : null);
            }
        }
    }

    /// <summary>A page that closes while its file is still arriving never finishes the upload, so the next offer can be added.</summary>
    private void Depart(int client)
    {
        EndAdding(TakeArriving(client));
        _takes.TryRemove(client, out _);
        _hearings.TryRemove(client, out _);
        _turns.Leave(client);

        // The person's last page: a change of the last moment is saved now, and does not wait for a page that is no longer there
        if (app.Clients.All(page => page.SessionId == client))
        {
            FlushAsync().ObserveInBackground(e => Log.Instance.Error($"The comparison of user {UserId} was not saved when their last page left: {e.GetType().Name}"));
        }
    }
}

/// <summary>The link to a person's table, the page of somebody who reads it, and how a person is forgotten.</summary>
public partial class ShortlistApp
{
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);

    // The safety model reads this much in one call. A table is checked in pieces, and one with more pieces than this gets no link
    private const int CheckPiece = 6000;
    private const int MostCheckPieces = 12;

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached or gave no scores. A table that could not be checked gets no link.</summary>
        NotChecked,
    }

    /// <summary>What a page says in place of a shared table that it can't show.</summary>
    /// <param name="IsFailed">The database could not be read. Otherwise the table is no longer shared.</param>
    /// <param name="Proposed">The weights that the link carried, so that "Try again" opens it with them.</param>
    private sealed record Missing(string Id, bool IsFailed, string? Proposed = null);

    /// <summary>A shared table on the page of somebody who reads it.</summary>
    /// <param name="IsMine">The reader is its owner, who may take proposed weights over.</param>
    /// <param name="IsProposal">The link carried weights for this table.</param>
    /// <param name="IsStale">The link carried weights that were set for an earlier list of requirements. They are not used.</param>
    private sealed record Linked(string Id, Drawn Drawn, bool IsMine, bool IsProposal, bool IsStale);

    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    [Ikon.Teleport.Teleport]
    private sealed partial record Gone(string LinkId);

    // Every other instance hears these. An instance does not receive its own signals, so the one that sends also does itself what the others do when they hear it.
    // A person's own instance has their offers and pages in memory, and a reader's instance has the shared table
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();
    private static readonly GlobalSignal<Gone> LinkGone = new();

    // When this instance last cleared its person's things, in milliseconds
    private long _clearedAt;

    private readonly ClientReactive<Missing?> _missing = new(null);

    // Somebody else's table is on this page alone. It is the reader's copy and holds only what the link shows
    private readonly ClientReactive<Linked?> _linked = new(null);

    // The person's own link, or null
    private readonly Reactive<LinkCard?> _link = new(null);
    private int _shareBusy;

    /// <summary>Opens a table by its link. The reader gets the table as its owner shared it, and never an offer.</summary>
    private async Task OpenLinkAsync(int client, string userId, string id, string? proposed)
    {
        _view.SetFor(client, "link");

        // What cannot be an id is not looked up
        if (!Stored.MayBeId(id))
        {
            _missing.SetFor(client, new Missing("", false));
            return;
        }

        LinkRow? row;

        try
        {
            row = await ReadLinkAsync(id, userId).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Link {Short(id)} could not be read for user {userId}: {e.GetType().Name}");
            Show(new Missing(id, true, proposed));
            return;
        }

        if (row == null || ReadTable(row.Body) is not { } table)
        {
            Show(new Missing(id, false));
            return;
        }

        if (app.Clients[client] == null)
        {
            return;
        }

        // Weights are bound to the requirements they were set for. After the owner has changed the list, they belong to no row of it
        var (weights, isStale) = Proposal.Read(proposed, [.. table.Requirements.Select(r => r.Id)]);
        _missing.SetFor(client, null);
        _weights.SetFor(client, weights);
        _linked.SetFor(client, new Linked(id, Draw(table), row.IsMine, weights != null, isStale));

        void Show(Missing missing)
        {
            if (app.Clients[client] != null)
            {
                _missing.SetFor(client, missing);
            }
        }
    }

    private static Table? ReadTable(string json)
    {
        try
        {
            // The ranking is worked out again from the cells, by the code of today
            return JsonSerializer.Deserialize<Table>(json, Stored.Json) is { Requirements.Count: > 0, Offers.Count: > 0, Cells: not null, Terms: not null } table && table.Cells.Count == table.Offers.Count
                   && table.Cells.All(c => c.Count == table.Requirements.Count)
                ? table.Weighed([.. table.Requirements.Select(r => r.Weight)])
                : null;
        }
        catch (JsonException)
        {
            // A row from an older version of the app may not be readable as a table
            return null;
        }
    }

    private string? WhyNotShare() =>
        _mine.Value is not { Table: var table } ? "There is nothing to share yet."
        : _reading.Value.Count > 0 ? "The offers are being read."
        : table.Offers.Count < 2 || table.Requirements.Count == 0 || table.Cells.SelectMany(c => c).All(c => c.State == State.Pending) ? "Compare at least two offers first."
        : !table.IsRead ? "An offer has not been read to its end. Press Compare first."
        : !table.IsSettled ? "An offer has a number with two readings. Choose a reading to rank it, then share."
        : null;

    /// <summary>Gives the person's table a link, or brings the link up to date, after a safety model has read every word that a reader would see: the requirements and the quoted words. A table that could not be checked gets none.
    /// The names of the offers are checked by themselves, and a reader sees them only when they passed.</summary>
    private async Task ShareAsync()
    {
        var (userId, since) = (ReactiveScope.UserId, DateTimeOffset.UtcNow);

        if (WhyNotShare() is { } whyNot)
        {
            throw new UserException(whyNot);
        }

        // One at a time: two presses would each pay for a check and write the same row
        if (Interlocked.CompareExchange(ref _shareBusy, 1, 0) != 0)
        {
            throw new UserException("The link is being made.");
        }

        try
        {
            var table = _mine.Value!.Table;
            var words = table.Words().ToList();

            if (words.Select(Decency.Address).FirstOrDefault(a => a != null) is { } address)
            {
                // The words go to the person's page and not into an exception: the platform writes the message of a refused press to its log, and the log holds no word of an offer
                _problem.Value = $"A table that shows a link, an email address or a phone number can't be shared. This one has \u201C{Stored.Cut(address, 60)}\u201D in its quoted words or requirements.";
                return;
            }

            var pieces = Pieces(words).ToList();

            if (pieces.Count > MostCheckPieces)
            {
                throw new UserException("This table quotes more words than can be checked for a link.");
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
                        throw new UserException("This table can't be shared, because a safety check refused its words.");
                    case Checked.NotChecked:
                        throw new UserException("A link can't be made right now. Try again in a moment.");
                }
            }

            // An offer's name is the person's own words too. Names that hold an address, are refused or could not be checked are left out, and the link says "Offer A", "Offer B"
            var names = table.Names().ToList();
            var isNamed = names.All(n => Decency.Address(n) == null) && await CheckAsync(userId, string.Join("\n", names)) == Checked.Passed;
            var body = JsonSerializer.Serialize(table.ForReader(isNamed), Stored.Json);
            string[] offers = [.. table.Offers.Select(o => o.Id)];
            var link = await _keeping.KeepAsync(userId, since, async () => await SaveLinkAsync(userId, NewId(), body, isNamed, offers, since));

            // The person deleted an offer or their data while the table was checked
            if (link == null || _keeping.IsForgottenSince(userId, since) || offers.Any(id => _offers.Value.All(o => o.Id != id)))
            {
                if (link != null)
                {
                    await TellGoneAsync(await DeleteLinkAsync(userId));
                }

                throw new UserException("The table changed while it was checked, so it got no link. Share it again.");
            }

            _link.Value = link;
            _isNamed.Value = isNamed;

            // A reader who has the old table open is told to read the new one
            await TellGoneAsync(link.Id);
        }
        finally
        {
            Interlocked.Exchange(ref _shareBusy, 0);
        }
    }

    /// <summary>The words of a table in pieces that the safety model reads whole. A word that is longer than a piece is cut.</summary>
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
        // An update that is under way would put the row back after this had deleted it
        if (Volatile.Read(ref _shareBusy) != 0)
        {
            throw new UserException("A link is being made for this table. Stop sharing when it is done.");
        }

        var gone = await DeleteLinkAsync(ReactiveScope.UserId);
        _link.Value = null;
        await TellGoneAsync(gone);
    }

    /// <summary>Tells every instance that a link is gone or shows another table now, so that a page which reads it stops showing the old one. Called after the row is written or deleted.
    /// This instance does not hear its own word, so its own pages are brought up to date here: the owner's other tab that has the shared table open, too.</summary>
    private async Task TellGoneAsync(string? link)
    {
        if (link == null)
        {
            return;
        }

        HearGone(new Gone(link));

        try
        {
            if (!await LinkGone.PublishAsync(new Gone(link)))
            {
                // The row is right in the database. A page in another instance that already shows the table shows it until it is opened again
                Log.Instance.Warning($"Pages in other instances were not told that link {Stored.Short(link)} changed: the signal was not sent");
            }
        }
        catch (Exception e)
        {
            // As above: the row is right, and only pages that are already open elsewhere are behind
            Log.Instance.Warning($"Pages in other instances were not told that link {Stored.Short(link)} changed: {e.GetType().Name}");
        }
    }

    private void HearGone(Gone gone)
    {
        foreach (var page in app.Clients)
        {
            if (_linked.ValueFor(page.SessionId) is { } linked && linked.Id == gone.LinkId)
            {
                // The page reads the link again: it shows the new table, or says that the table is no longer shared
                var (client, userId) = (page.SessionId, page.UserId);
                var weights = _weights.ValueFor(client) is { } own ? Proposal.Write(own, linked.Drawn.Table.Requirements.Select(r => r.Id)) : null;
                OpenLinkAsync(client, userId, gone.LinkId, weights).ObserveInBackground(e => Log.Instance.Warning($"A page was not brought up to date with link {Short(gone.LinkId)}: {e.GetType().Name}"));
            }
        }
    }

    /// <summary>The owner of a table takes over the weights that a link proposes.</summary>
    private async Task UseProposalAsync()
    {
        var userId = ReactiveScope.UserId;

        if (_linked.Value is not { IsMine: true } linked || _weights.Value is not { } weights)
        {
            return;
        }

        if (!await LoadMineAsync(userId))
        {
            throw new UserException("Your comparison can't be read right now. Try again in a moment.");
        }

        var proposed = linked.Drawn.Table.Requirements.Select((r, i) => (r.Id, Weight: weights[i])).ToDictionary(x => x.Id, x => x.Weight, StringComparer.Ordinal);

        // The requirements may have changed since the table was shared. Only those that are still there take their proposed weight
        Change(board => board with { Requirements = [.. board.Requirements.Select(r => proposed.TryGetValue(r.Id, out var weight) ? r with { Weight = weight } : r)] }, DateTimeOffset.UtcNow);
        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { }));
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

    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. An offer or a comparison that is still on its way would write a row for them again, and their open pages still show their things.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    /// <summary>Deletes what the database has of a person, and tells every instance. The one that asks may not be the person's own: the deletion of an account runs in an instance without a person.</summary>
    private async Task ForgetEverywhereAsync(string userId)
    {
        var at = DateTimeOffset.UtcNow;
        string? link = null;

        // The rows go first. When that fails, the page still shows what is still there, and the person presses again
        await _keeping.ForgetAsync(userId, at, async () => link = await DeletePersonAsync(userId, at));
        await ClearAsync(userId, at);

        try
        {
            if (!await SomebodyForgotten.PublishAsync(new Forgotten(userId, at.ToUnixTimeMilliseconds())))
            {
                // The rows are deleted, and the mark in the database keeps every instance from saving anything that began before. Pages that are open elsewhere show what they had until they are opened again
                Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: the signal was not sent");
            }
        }
        catch (Exception e)
        {
            // As above: the mark in the database holds without the signal
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }

        await TellGoneAsync(link);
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
        // Once for each deletion. The instance that deleted clears here directly, because it does not hear its own word, and another instance's word about the same deletion finds it done
        if (userId != UserId || Interlocked.Exchange(ref _clearedAt, at.ToUnixTimeMilliseconds()) >= at.ToUnixTimeMilliseconds())
        {
            return;
        }

        // The model stops reading, and no offer that still waits for its turn is sent to it
        StopReading();
        _offers.Value = [];
        _drawnDocs.Clear();
        _link.Value = null;
        _isNamed.Value = true;
        _isUnsaved.Value = false;

        // An empty board that began now: a save that is waiting carries an older version and is dropped, and nothing from before is in the next one
        Reset(Board.Empty, DateTimeOffset.UtcNow);

        foreach (var page in app.Clients)
        {
            var client = page.SessionId;

            // What is still being read or heard is not shown when it is ready, and it is not saved
            _turns.Begin(client);
            _adding.SetFor(client, null);
            _request.SetFor(client, "");
            _needs.SetFor(client, []);
            _needsFrom.SetFor(client, null);
            _quantity.SetFor(client, "1");
            _months.SetFor(client, "36");
            _currency.SetFor(client, "EUR");
            _limitCurrency.SetFor(client, "EUR");
            _vat.SetFor(client, "");
            _isDrafted.SetFor(client, false);
            _pasteName.SetFor(client, "");
            _pasteText.SetFor(client, "");
            _isPasting.SetFor(client, false);
            _isNeeds.SetFor(client, false);
            _isQuestions.SetFor(client, false);
            _asked.SetFor(client, null);

            // A page that reads somebody else's table has nothing of this person's on it
            if (_view.ValueFor(client) != "link")
            {
                await OpenSamplesAsync(client);
            }
        }
    }
}

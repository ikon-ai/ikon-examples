/// <summary>
/// Sending a report to an approver. A link carries the report's numbers and marks as they were when it was sent, and never a picture.
/// A safety model reads every word of it first, and the approver's one line before the owner sees it. What could not be checked is shown to nobody.
/// </summary>
public partial class PaperTrailApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Changed(string LinkId);

    /// <summary>Something about a link changed in the database: it was decided, or stopped. Whoever shows it reads it again.</summary>
    private static readonly GlobalSignal<Changed> LinkChanged = new();

    /// <summary>What a page shows that was opened by an approver's link.</summary>
    /// <param name="State">"loading", "shown", "gone" or "failed" (the database could not be read, which is not the link being gone).</param>
    /// <param name="Decision">"approved", "returned" or empty.</param>
    private sealed record Review(string State, string Id, string OwnerId, string Report, string Decision, string Note)
    {
        public static readonly Review Gone = new("gone", "", "", "", "", "");

        /// <summary>The fingerprint of the report as it was sent. The page gets it and gives it back with a decision.</summary>
        public string Seen => Stored.Print(Report);
    }

    // Server-side: it holds the id of the report's owner, which the page that reads the report must not get
    [ServerOnly]
    private readonly ClientReactive<Review?> _review = new(null);

    /// <summary>Called with the gate held.</summary>
    private string? WhyNotShare(Folder? folder) =>
        folder == null ? "That report is no longer here."
        : folder == _sample ? "The sample trip can't be sent. Start your own report."
        : Approval.WhyNotSend([.. folder.Papers.Select(p => p.Phase)]);

    /// <summary>
    /// Gives the report on the page its link for an approver, after a safety model has read all its words. A report that could not be checked gets none.
    /// A report has one link: sending again replaces what the link shows and clears the decision. One sending runs at a time, and a link that is stopped or a report that is deleted meanwhile gets none.
    /// </summary>
    /// <returns>The link's id.</returns>
    private async Task<string> ShareAsync(int client)
    {
        Folder? folder;
        List<Receipt> receipts;
        Summary summary;
        string name;
        string digest;

        lock (_gate)
        {
            folder = _at.TryGetValue(client, out var place) ? Find(place.ReportId) : null;

            if (WhyNotShare(folder) is { } reason)
            {
                throw new UserException(reason);
            }

            receipts = [.. folder!.Papers.Select(p => p.Receipt).OfType<Receipt>()];
            summary = Sum(folder);
            name = NameOf(folder, summary);
            digest = Report.Digest(receipts);

            // Nothing changed since it was sent, and it was not sent back: the link is as it should be
            if (folder.Link is { } made && !Approval.IsSendNeeded(made.Digest, made.Decision, digest))
            {
                return made.Id;
            }
        }

        if (!_sends.Begin(folder.Id))
        {
            throw new UserException("This report is being sent. Wait a moment.");
        }

        var isEnded = false;

        try
        {
            if (await WhyNotAsync(Costly.Share) is { } limit)
            {
                throw new UserException(limit);
            }

            // Every word a model copied from a picture, before anybody else sees it. Figures go out as numbers that code wrote, so none of their text is in the report
            var words = string.Join("\n", receipts.SelectMany(r => r.Read.Lines.Select(l => l.Text).Append(r.Read.Merchant).Append(r.Read.VatNumber).Append(r.Read.Currency)).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal));

            switch (await CheckAsync(words))
            {
                case Fit.No:
                    throw new UserException("This report can't be given a link, because a check found unsuitable words in it.");
                case Fit.NotChecked:
                    throw new UserException("A link can't be made right now. Try again in a moment.");
            }

            lock (_gate)
            {
                // Deleted, or its link stopped, while the words were checked: nothing is written
                if (!_folders.Contains(folder) || _sends.IsStopped(folder.Id))
                {
                    throw new UserException("The report was deleted or its link stopped meanwhile, so it was not sent.");
                }
            }

            var userId = UserId;
            var json = JsonSerializer.Serialize(new { Name = name, Sent = Dates.Plain(Today), Summary = Drawn(summary) }, ViewFormat);
            var linkId = await _keeping.KeepAsync(userId, folder.Since, () => WriteLinkAsync(userId, folder.Id, folder.Since, folder.Link?.Id ?? Stored.NewId(), digest, json));

            if (linkId == null)
            {
                throw new UserException("Your data was deleted, so this report gets no link.");
            }

            if (linkId.Length == 0)
            {
                throw new UserException("This report is not saved yet. Try again in a moment.");
            }

            bool stands;

            lock (_gate)
            {
                isEnded = true;
                stands = _sends.End(folder.Id) && _folders.Contains(folder);
                folder.Link = stands ? new Link(linkId, digest, null, null) : null;
            }

            if (!stands)
            {
                // Stopped or deleted in the moment the row was written: the row goes again, so that no link outlives its stop
                await DeleteLinkAsync(userId, folder.Id);
                TellLinkAsync(linkId).ObserveInBackground();
                Show();
                throw new UserException("The report was deleted or its link stopped meanwhile, so it was not sent.");
            }

            Show();
            // A page that has the link open shows what was sent now, and an earlier decision is gone with what it was about
            TellLinkAsync(linkId).ObserveInBackground();
            return linkId;
        }
        finally
        {
            if (!isEnded)
            {
                _sends.End(folder.Id);
            }
        }
    }

    /// <returns>The id of the report's link, which is the one it had when it had one. Empty when the report's row is not in the database, and null when the person has deleted their data since the report began.</returns>
    private async Task<string?> WriteLinkAsync(string userId, string reportId, DateTimeOffset since, string id, string digest, string json)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);

        if (await db.QueryFirstAsync<bool>(IsForgotten, new { mark, since }, saving))
        {
            return null;
        }

        // One row for a report, and only for a report that is there. The row keeps the id it has, and the id that comes back is the one in the row
        var linkId = await db.QueryFirstOrDefaultAsync<string>("""
            INSERT INTO papertrail_share (id, report_id, user_id, digest, report)
            SELECT @id, @reportId, @userId, @digest, @json WHERE EXISTS (SELECT 1 FROM papertrail_report p WHERE p.id = @reportId AND p.user_id = @userId)
            ON CONFLICT (report_id) DO UPDATE SET digest = EXCLUDED.digest, report = EXCLUDED.report, made_at = now(), decision = NULL, note = NULL, decided_by = NULL, decided_at = NULL
            WHERE papertrail_share.user_id = @userId
            RETURNING id
            """, new { id, reportId, userId, digest, json }, saving);
        await saving.CommitAsync();
        return linkId ?? "";
    }

    private async Task DeleteLinkAsync(string userId, string reportId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM papertrail_share WHERE report_id = @reportId AND user_id = @userId", new { reportId, userId });
    }

    private void ShowLink(int client)
    {
        lock (_gate)
        {
            _link.SetFor(client, _at.TryGetValue(client, out var place) ? Find(place.ReportId)?.Link?.Id : null);
        }
    }

    /// <summary>Stops a link: what was sent is deleted, with any decision, and pages that show it stop showing it. A sending of the same report that is under way leaves no link either.</summary>
    /// <param name="linkId">The link the person saw when they pressed "Stop", which need not be the link of the report the page shows now.</param>
    private async Task UnshareAsync(string linkId)
    {
        Folder? folder;

        lock (_gate)
        {
            folder = _folders.FirstOrDefault(f => f.Link?.Id == linkId);

            if (folder != null)
            {
                _sends.Stop(folder.Id);
            }
        }

        if (folder != null)
        {
            // By the report, not by the link's id: whatever row the report has is the one that goes
            await DeleteLinkAsync(UserId, folder.Id);

            lock (_gate)
            {
                folder.Link = folder.Link?.Id == linkId ? null : folder.Link;
            }
        }

        foreach (var desk in Desks)
        {
            if (_link.ValueFor(desk) == linkId)
            {
                _link.SetFor(desk, null);
            }
        }

        Show();

        if (folder != null)
        {
            await TellLinkAsync(linkId);
        }
    }

    /// <summary>Tells this instance's pages and every other instance that a link changed.</summary>
    private async Task TellLinkAsync(string linkId)
    {
        HearLink(new Changed(linkId));

        try
        {
            await LinkChanged.PublishAsync(new Changed(linkId));
        }
        catch (Exception e)
        {
            // The database has the change. A page that shows the link shows what it had until it is opened again
            Log.Instance.Warning($"Other instances were not told that link {Stored.Short(linkId)} changed: {e.GetType().Name}");
        }
    }

    private void HearLink(Changed changed) => HearLinkAsync(changed.LinkId).ObserveInBackground();

    private async Task HearLinkAsync(string linkId)
    {
        // Pages that show the link as an approver sees it
        foreach (var client in app.Clients)
        {
            if (_review.ValueFor(client.SessionId) is { Id: var id } && id == linkId)
            {
                await OpenReviewAsync(client.SessionId, linkId, isAgain: true);
            }
        }

        // The owner's desk, when the link is theirs
        Folder? folder;

        lock (_gate)
        {
            folder = _folders.FirstOrDefault(f => f.Link?.Id == linkId);
        }

        if (folder == null)
        {
            return;
        }

        try
        {
            var row = await ReadLinkAsync(linkId).WaitAsync(LongestRead);

            lock (_gate)
            {
                if (folder.Link?.Id == linkId && row != null && row.UserId == UserId)
                {
                    folder.Link = new Link(linkId, row.Digest, row.Decision, row.Note);
                }
            }

            Show();
        }
        catch (Exception e)
        {
            // The decision is in the database and is read at the owner's next visit
            Log.Instance.Warning($"Link {Stored.Short(linkId)} could not be read again for user {UserId}: {e.GetType().Name}");
        }
    }

    private sealed record LinkRow(string UserId, string Digest, string Report, string? Decision, string? Note);

    private async Task<LinkRow?> ReadLinkAsync(string id)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<LinkRow>("SELECT user_id AS UserId, digest AS Digest, report AS Report, decision AS Decision, note AS Note FROM papertrail_share WHERE id = @id", new { id });
    }

    private async Task OpenReviewAsync(int client, string id, bool isAgain = false)
    {
        // What cannot be an id is not looked up
        if (!Stored.MayBeId(id))
        {
            _review.SetFor(client, Review.Gone);
            return;
        }

        if (!isAgain)
        {
            _review.SetFor(client, new Review("loading", id, "", "", "", ""));
        }

        try
        {
            var row = await ReadLinkAsync(id).WaitAsync(LongestRead);

            if (app.Clients[client] != null)
            {
                _review.SetFor(client, row == null ? Review.Gone : new Review("shown", id, row.UserId, row.Report, row.Decision ?? "", row.Note ?? ""));
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Link {Stored.Short(id)} could not be read: {e.GetType().Name}");

            if (app.Clients[client] != null && !isAgain)
            {
                _review.SetFor(client, new Review("failed", id, "", "", "", ""));
            }
        }
    }

    /// <summary>
    /// An approver approves the report behind the link or sends it back with one line. The decision is for the report the page showed when the button was pressed:
    /// one that was sent again meanwhile is not decided. The line is checked before it is saved, so the owner never sees one that was not.
    /// </summary>
    /// <param name="seen">The fingerprint of the report the page showed (<see cref="Review.Seen"/>).</param>
    private async Task DecideAsync(int client, bool isApproved, string note, string seen)
    {
        // Taken at the press: a decision that was pressed before its approver deleted their data is not saved after it
        var pressed = DateTimeOffset.UtcNow;
        var me = ReactiveScope.UserId;

        if (_review.ValueFor(client) is not { State: "shown" } review)
        {
            return;
        }

        note = Approval.Tidy(note);

        if (Approval.WhyNotDecide(review.OwnerId, me, review.Decision, seen, review.Seen, isApproved, note) is { } reason)
        {
            throw new UserException(reason);
        }

        if (await WhyNotAsync(Costly.Decide) is { } limit)
        {
            throw new UserException(limit);
        }

        if (note.Length > 0)
        {
            switch (await CheckAsync(note))
            {
                case Fit.No:
                    throw new UserException("That line can't be sent. Write it another way.");
                case Fit.NotChecked:
                    throw new UserException("Your decision can't be sent right now. Try again in a moment.");
            }
        }

        var decided = await _keeping.KeepAsync(me, pressed, () => WriteDecisionAsync(me, pressed, review, isApproved ? Approval.Approved : Approval.Returned, note.Length == 0 ? null : note));

        if (decided == null)
        {
            throw new UserException("Your data was deleted, so this decision was not saved.");
        }

        if (decided.Length == 0)
        {
            await OpenReviewAsync(client, review.Id, isAgain: true);
            throw new UserException("This report changed or was decided meanwhile. Look again.");
        }

        await TellLinkAsync(review.Id);
    }

    /// <returns>"decided", empty when the link no longer has this report undecided, and null when the approver has deleted their data since they pressed.</returns>
    private async Task<string?> WriteDecisionAsync(string me, DateTimeOffset pressed, Review review, string decision, string? note)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(me);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);

        if (await db.QueryFirstAsync<bool>(IsForgotten, new { mark, since = pressed }, saving))
        {
            return null;
        }

        // One statement: the first decision stands, the user id that sent the report can't decide on it, and a report that was sent again meanwhile is not decided by a page that showed the old one
        var decided = await db.ExecuteAsync("""
            UPDATE papertrail_share SET decision = @decision, note = @note, decided_by = @me, decided_at = now()
            WHERE id = @Id AND decision IS NULL AND user_id <> @me AND report = @Report
            """, new { review.Id, review.Report, me, decision, note }, saving);
        await saving.CommitAsync();
        return decided == 0 ? "" : "decided";
    }
}

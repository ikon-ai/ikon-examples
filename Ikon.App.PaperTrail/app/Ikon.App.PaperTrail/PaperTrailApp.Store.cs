// What the app keeps:
//   papertrail_report     one row for each report of a person: its id and when it began. Deleted with its receipts when its owner deletes it, on "Delete my data",
//                         and 90 days after its owner last opened the app. Whose: its owner's.
//   papertrail_receipt    one row for each receipt that was read: what the model copied, what the person corrected, a small copy of the picture, and the picture itself
//                         with a bar over the card number where the model placed one. A PDF's file is not kept, and neither is a picture with a card number that nobody
//                         could place: their rows have figures only. Deleted with its report, or alone when its owner deletes it. Whose: its owner's.
//   papertrail_share      a report that its owner sent for approval: its numbers and marks as they were then (no picture), their fingerprint, and what the approver
//                         decided with their one line and their id. Deleted when the owner stops the link or deletes the report or their data; the decision is taken
//                         out when the approver deletes theirs. Whose: its owner's, and the decision the approver's.
//   papertrail_used       how much a person has used in a day of what costs money. A day's rows are deleted two nights later. Whose: that person's.
//   papertrail_forgotten  when somebody last deleted their data, under a hash of their id, for 91 days. Every instance checks it in the transaction
//                         that saves a report, a receipt, a link or a decision, so nothing that began before a deletion is written after it. Whose: nobody's; it holds no id.
public partial class PaperTrailApp
{
    // When the database is slow, a page waits at most this long and then goes on without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestCheckOfWords = TimeSpan.FromSeconds(7);
    private const int KeptDays = 90;

    private readonly Keeping _keeping = new();

    private bool _isLoaded;
    private bool _isLoading;

    /// <summary>The saved reports could not be read, so the page says that there may be some.</summary>
    private bool _isUnread;

    /// <summary>Something on the desk is not saved, after several attempts. The page says so, and saving goes on being tried.</summary>
    private bool _isUnsaved;

    private bool _isSaving;

    /// <summary>What is still to be written, under the id of what it writes. A later change to the same thing takes the place of an earlier one.</summary>
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);

    /// <param name="Since">When the report began that this belongs to. Nothing that began before the person deleted their data is written.</param>
    /// <param name="IsWanted">Asked with the gate held before each attempt: false when what it writes was deleted meanwhile, so that a write that failed is not tried again after the deletion.</param>
    /// <param name="Done">Called once the write is committed.</param>
    private sealed record Pending(DateTimeOffset Since, Func<DbConnection, DbTransaction, Task> Write, Func<bool>? IsWanted = null, Action? Done = null);

    /// <param name="ForgottenAt">When the person deleted their data, if the database says that they did since this began. Nothing was written then.</param>
    private sealed record Written(DateTimeOffset? ForgottenAt);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>Makes the tables, and tries again for a while when the database does not answer.</summary>
    private async Task PrepareTablesAsync()
    {
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                await using var db = await OpenAsync();
                await db.ExecuteAsync("""
                    CREATE TABLE IF NOT EXISTS papertrail_report (id text PRIMARY KEY, user_id text NOT NULL, since timestamptz NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS papertrail_report_user ON papertrail_report (user_id);
                    CREATE TABLE IF NOT EXISTS papertrail_receipt (id text PRIMARY KEY, report_id text NOT NULL, user_id text NOT NULL, place integer NOT NULL, kind text NOT NULL, receipt text NOT NULL, thumb text NOT NULL, file bytea NOT NULL, made_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS papertrail_receipt_user ON papertrail_receipt (user_id);
                    CREATE TABLE IF NOT EXISTS papertrail_share (id text PRIMARY KEY, report_id text NOT NULL UNIQUE, user_id text NOT NULL, digest text NOT NULL, report text NOT NULL, made_at timestamptz NOT NULL DEFAULT now(), decision text, note text, decided_by text, decided_at timestamptz);
                    CREATE INDEX IF NOT EXISTS papertrail_share_user ON papertrail_share (user_id);
                    CREATE TABLE IF NOT EXISTS papertrail_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS papertrail_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    """);
                return;
            }
            catch (Exception e) when (attempt < 6)
            {
                // Until the tables are there, every read and count fails, and each caller says what it goes on without
                Log.Instance.Warning($"Attempt {attempt} to prepare the tables failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 5), app.StoppingToken);
            }
        }
    }

    /// <summary>Counts one more of what costs money, for the person who asks. The count and the check are one statement, so two pages can't both get the last one.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(Costly what)
    {
        var userId = ReactiveScope.UserId;

        try
        {
            var used = await CountAsync(userId, what).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used. The sample trip goes on
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO papertrail_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = papertrail_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";
    private const string IsForgotten = "SELECT EXISTS (SELECT 1 FROM papertrail_forgotten f WHERE f.mark = @mark AND f.at >= @since)";
    private const string WhenForgotten = "SELECT max(f.at) FROM papertrail_forgotten f WHERE f.mark = @mark AND f.at >= @since";

    private static readonly JsonSerializerOptions RowFormat = new();

    /// <summary>What of a receipt is kept beside its file.</summary>
    private sealed record KeptReceipt(Reading Read, Dictionary<string, string> Fixes, bool HasBar, double Seconds);

    /// <summary>A report is new: its row is written soon. Called with the gate held.</summary>
    private void KeepFolder(Folder folder)
    {
        var (userId, id, since) = (UserId, folder.Id, folder.Since);
        Keep($"report {id}", since, (db, saving) => db.ExecuteAsync("INSERT INTO papertrail_report (id, user_id, since) VALUES (@id, @userId, @since) ON CONFLICT (id) DO NOTHING", new { id, userId, since }, saving));
    }

    /// <summary>A receipt was read or corrected: it is written soon, as it is now. The file is written once, and only a picture's. Called with the gate held.</summary>
    private void KeepPaper(Folder folder, Paper paper)
    {
        if (folder == _sample || paper.Read is not { } read)
        {
            return;
        }

        var (userId, id, reportId, kind, thumb, place) = (UserId, paper.Id, folder.Id, paper.Kind, paper.Thumb, paper.Place);
        var json = JsonSerializer.Serialize(new KeptReceipt(read, paper.Fixes, paper.HasBar, paper.Seconds), RowFormat);

        Keep($"receipt {id}", folder.Since, async (db, saving) =>
        {
            bool isKept;
            byte[] file;

            lock (_gate)
            {
                (isKept, file) = (paper.IsKept, kind == "picture" ? paper.File ?? [] : []);
            }

            if (isKept)
            {
                if (await db.ExecuteAsync("UPDATE papertrail_receipt SET receipt = @json WHERE id = @id AND user_id = @userId", new { id, userId, json }, saving) == 0)
                {
                    lock (_gate)
                    {
                        // The row is not there after all, so the next attempt writes the whole receipt
                        paper.IsKept = false;
                    }

                    throw new InvalidOperationException("The receipt's row is not there");
                }

                return;
            }

            // Only into a report that is there: a receipt is never written back after its report was deleted
            var written = await db.ExecuteAsync("""
                INSERT INTO papertrail_receipt (id, report_id, user_id, place, kind, receipt, thumb, file)
                SELECT @id, @reportId, @userId, @place, @kind, @json, @thumb, @file WHERE EXISTS (SELECT 1 FROM papertrail_report p WHERE p.id = @reportId AND p.user_id = @userId)
                ON CONFLICT (id) DO UPDATE SET receipt = EXCLUDED.receipt
                """, new { id, reportId, userId, place, kind, json, thumb, file }, saving);

            if (written == 0)
            {
                throw new InvalidOperationException("The receipt's report is not there yet");
            }
        }, isWanted: () => _folders.Contains(folder) && folder.Papers.Contains(paper), done: () =>
        {
            lock (_gate)
            {
                paper.IsKept = true;
            }
        });
    }

    /// <summary>A receipt was deleted: its row goes, and nothing waiting to be written for it is written. Called with the gate held.</summary>
    private void ForgetPaper(Paper paper)
    {
        var (userId, id) = (UserId, paper.Id);
        paper.Attempt++;
        Keep($"receipt {id}", DateTimeOffset.MaxValue, (db, saving) => db.ExecuteAsync("DELETE FROM papertrail_receipt WHERE id = @id AND user_id = @userId", new { id, userId }, saving));
    }

    /// <summary>A report was deleted: its row, its receipts and its link go. A page that shows the link is told once they are gone, and not before: told earlier, it would read the row that is still there. Called with the gate held.</summary>
    private void ForgetFolder(Folder folder)
    {
        var (userId, id, link) = (UserId, folder.Id, folder.Link);

        foreach (var paper in folder.Papers)
        {
            // A reading that is still out comes back to a receipt that is no longer on the desk
            paper.Attempt++;
            _pending.Remove($"receipt {paper.Id}");
        }

        _pending.Remove($"share {id}");
        Keep($"report {id}", DateTimeOffset.MaxValue, (db, saving) => db.ExecuteAsync("""
            DELETE FROM papertrail_share WHERE report_id = @id AND user_id = @userId;
            DELETE FROM papertrail_receipt WHERE report_id = @id AND user_id = @userId;
            DELETE FROM papertrail_report WHERE id = @id AND user_id = @userId;
            """, new { id, userId }, saving), done: link == null ? null : () => TellLinkAsync(link.Id).ObserveInBackground());
    }

    /// <summary>Called with the gate held.</summary>
    private void Keep(string key, DateTimeOffset since, Func<DbConnection, DbTransaction, Task> write, Func<bool>? isWanted = null, Action? done = null)
    {
        _pending[key] = new Pending(since, write, isWanted, done);

        if (_isSaving)
        {
            return;
        }

        _isSaving = true;
        SaveLoopAsync().ObserveInBackground();
    }

    private async Task SaveLoopAsync()
    {
        var failures = 0;

        while (true)
        {
            KeyValuePair<string, Pending>[] batch;

            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    _isSaving = false;
                    return;
                }

                // A report's row goes first, because a receipt is written only into a report that is there
                batch = [.. _pending.Where(p => p.Value.IsWanted?.Invoke() ?? true).OrderBy(p => p.Key.StartsWith("report ", StringComparison.Ordinal) ? 0 : 1)];
                _pending.Clear();
            }

            DateTimeOffset? forgottenAt = null;
            var hasFailed = false;

            foreach (var (key, pending) in batch)
            {
                try
                {
                    // A deletion carries the latest time there is, so it is written whatever was forgotten
                    var since = pending.Since == DateTimeOffset.MaxValue ? DateTimeOffset.UtcNow : pending.Since;
                    var written = await _keeping.KeepAsync(UserId, since, () => WriteAsync(UserId, pending));

                    if (written == null)
                    {
                        forgottenAt = _keeping.ForgottenAt(UserId) ?? forgottenAt;
                    }
                    else if (written.ForgottenAt is { } at)
                    {
                        // Deleted in another instance, which this one did not hear of
                        _keeping.Learn(UserId, at);
                        forgottenAt = at;
                    }
                    else
                    {
                        pending.Done?.Invoke();
                    }
                }
                catch (Exception e)
                {
                    hasFailed = true;
                    Log.Instance.Warning($"Something of user {UserId} was not saved and is tried again: {e.GetType().Name}");

                    lock (_gate)
                    {
                        // Tried again, unless the same thing has changed since (then the newer change is what gets written) or was deleted
                        if (pending.IsWanted?.Invoke() ?? true)
                        {
                            _pending.TryAdd(key, pending);
                        }
                    }
                }
            }

            var isForgotten = forgottenAt != null;

            if (forgottenAt is { } deleted)
            {
                // The person deleted their data after this began, here or in another instance: it is not kept in memory either.
                // Only what began before the deletion goes: a report they began after it stays
                ClearMine(deleted);
                Tell("Your data was deleted, so this report is gone too.");
            }

            bool wasUnsaved;

            lock (_gate)
            {
                failures = hasFailed ? failures + 1 : 0;
                wasUnsaved = _isUnsaved;
                _isUnsaved = failures >= 3;
            }

            if (wasUnsaved != (failures >= 3) || isForgotten)
            {
                if (failures == 3)
                {
                    Log.Instance.Error($"Reports of user {UserId} are not saved after 3 attempts, and saving goes on being tried");
                }

                Show();
            }

            if (hasFailed)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, failures * 3)), app.StoppingToken);
                }
                catch (OperationCanceledException)
                {
                    // The instance is stopping: nothing more can be saved from here
                    return;
                }
            }
        }
    }

    /// <returns>What happened: written, or not written because the person has deleted their data since the report began, with the time of the deletion.</returns>
    private async Task<Written?> WriteAsync(string userId, Pending pending)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);

        if (pending.Since != DateTimeOffset.MaxValue && await db.QueryFirstAsync<DateTime?>(WhenForgotten, new { mark, since = pending.Since }, saving) is { } at)
        {
            return new Written(new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)));
        }

        await pending.Write(db, saving);
        await saving.CommitAsync();
        return new Written(null);
    }

    private sealed record ReportRow(string Id, DateTime Since);

    private sealed record ReceiptRow(string Id, string ReportId, string Kind, string Receipt, string Thumb, int Place);

    private sealed record ShareRow(string Id, string ReportId, string Digest, string? Decision, string? Note);

    /// <summary>Brings back the person's reports, once for an instance, and notes that they were here, which keeps the reports for another 90 days. Pictures are read when a page opens one.</summary>
    private async Task LoadAsync()
    {
        lock (_gate)
        {
            if (_isLoaded || _isLoading)
            {
                return;
            }

            _isLoading = true;
        }

        try
        {
            var (reports, receipts, shares) = await ReadMineAsync(UserId).WaitAsync(LongestRead);

            lock (_gate)
            {
                (_isLoaded, _isUnread) = (true, false);

                foreach (var row in reports.Where(r => _folders.All(f => f.Id != r.Id)))
                {
                    var folder = new Folder { Id = row.Id, Since = new DateTimeOffset(DateTime.SpecifyKind(row.Since, DateTimeKind.Utc)) };

                    // Read before the person deleted their data, and arriving after it
                    if (_keeping.IsForgottenSince(UserId, folder.Since))
                    {
                        continue;
                    }

                    foreach (var kept in receipts.Where(r => r.ReportId == row.Id))
                    {
                        if (JsonSerializer.Deserialize<KeptReceipt>(kept.Receipt, RowFormat) is { } receipt)
                        {
                            folder.Papers.Add(new Paper { Id = kept.Id, Phase = "read", Kind = kept.Kind, Place = kept.Place, Read = receipt.Read, Fixes = receipt.Fixes, Thumb = kept.Thumb, IsKept = true, HasBar = receipt.HasBar, Seconds = receipt.Seconds });
                        }
                    }

                    folder.Link = shares.Where(s => s.ReportId == row.Id).Select(s => new Link(s.Id, s.Digest, s.Decision, s.Note)).FirstOrDefault();
                    _folders.Add(folder);
                }

                _folders.Sort((a, b) => a.Since.CompareTo(b.Since));

                // A page that arrived on the sample trip moves to the person's latest report, unless they have started doing something
                if (_folders.Count > 0 && _lastReport == null)
                {
                    _lastReport = _folders[^1].Id;

                    foreach (var client in _at.Keys.ToList())
                    {
                        _at[client] = new Place(_lastReport, null, "receipts");
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The reports of user {UserId} could not be read: {e.GetType().Name}");

            lock (_gate)
            {
                _isUnread = !_isLoaded;
            }
        }
        finally
        {
            lock (_gate)
            {
                _isLoading = false;
            }

            Show();
        }
    }

    private async Task<(List<ReportRow>, List<ReceiptRow>, List<ShareRow>)> ReadMineAsync(string userId)
    {
        await using var db = await OpenAsync();
        var reports = (await db.QueryAsync<ReportRow>("UPDATE papertrail_report SET seen_at = now() WHERE user_id = @userId RETURNING id AS Id, since AS Since", new { userId })).ToList();
        var receipts = (await db.QueryAsync<ReceiptRow>("SELECT id AS Id, report_id AS ReportId, kind AS Kind, receipt AS Receipt, thumb AS Thumb, place AS Place FROM papertrail_receipt WHERE user_id = @userId ORDER BY place, made_at", new { userId })).ToList();
        var shares = (await db.QueryAsync<ShareRow>("SELECT id AS Id, report_id AS ReportId, digest AS Digest, decision AS Decision, note AS Note FROM papertrail_share WHERE user_id = @userId", new { userId })).ToList();
        return (reports, receipts, shares);
    }

    /// <summary>Reads a kept picture for the pages that have its receipt open.</summary>
    private async Task FetchPictureAsync(Paper paper)
    {
        byte[]? file;

        try
        {
            await using var db = await OpenAsync();
            file = await db.QueryFirstOrDefaultAsync<byte[]>("SELECT file FROM papertrail_receipt WHERE id = @Id AND user_id = @userId", new { paper.Id, userId = UserId }).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            // The figures and the marks are on the page all the same. The picture is asked for again when the receipt is opened again
            Log.Instance.Warning($"A picture of user {UserId} could not be read: {e.GetType().Name}");
            return;
        }

        lock (_gate)
        {
            // Deleted meanwhile, or already there
            if (file == null || paper.File != null || !_folders.Any(f => f.Papers.Contains(paper)))
            {
                return;
            }

            paper.File = file;
        }

        Show();
    }

    /// <returns>NotChecked also when the check could not run. What nobody could check is shown to nobody else.</returns>
    private async Task<Fit> CheckAsync(string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheckOfWords);
                return Friendly.Judge(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check words of user {ReactiveScope.UserId} failed: {e.GetType().Name}");
            }
        }

        return Fit.NotChecked;
    }

    /// <summary>"Delete my data". Only the counts of what they used stay, or deleting would lift the day's limits.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is written after this, by any instance.</param>
    /// <returns>The ids of other people's links on which this person's decision was taken back.</returns>
    private async Task<IReadOnlyList<string>> DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO papertrail_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(papertrail_forgotten.at, EXCLUDED.at);
            DELETE FROM papertrail_share WHERE user_id = @userId;
            DELETE FROM papertrail_receipt WHERE user_id = @userId;
            DELETE FROM papertrail_report WHERE user_id = @userId;
            """, new { userId, mark, at }, deleting);
        // What they decided about somebody else's report is theirs too: the decision and its line go, and the report waits for an approver again
        var undecided = (await db.QueryAsync<string>("UPDATE papertrail_share SET decision = NULL, note = NULL, decided_by = NULL, decided_at = NULL WHERE decided_by = @userId RETURNING id", new { userId }, deleting)).ToList();
        await deleting.CommitAsync();
        return undecided;
    }

    /// <summary>Deletes the reports of people who have not been here for 90 days with their receipts and links, receipts and links left without a report, the counts from before yesterday, and the marks of deletions after 91 days. It also empties the file of a PDF that was saved before PDFs stopped being saved.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM papertrail_used WHERE day < current_date - 1;
            DELETE FROM papertrail_report WHERE seen_at < now() - interval '90 days';
            DELETE FROM papertrail_receipt r WHERE r.made_at < now() - interval '1 hour' AND NOT EXISTS (SELECT 1 FROM papertrail_report p WHERE p.id = r.report_id);
            DELETE FROM papertrail_share s WHERE s.made_at < now() - interval '1 hour' AND NOT EXISTS (SELECT 1 FROM papertrail_report p WHERE p.id = s.report_id);
            DELETE FROM papertrail_forgotten WHERE at < now() - interval '91 days';
            UPDATE papertrail_receipt SET file = ''::bytea WHERE kind <> 'picture' AND length(file) > 0;
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}

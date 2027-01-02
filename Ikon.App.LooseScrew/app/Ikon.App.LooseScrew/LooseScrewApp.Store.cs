// What the app keeps:
//   loosescrew_job        one row for each person: the job they have open, as the app holds it (what a model saw, their note and answers, the card, the ticks, the step).
//                         No photo. Deleted when the job is ended, on "Delete my data", and after 90 days without a visit. Whose: that person's.
//                         began_at is when the job began. "Delete my data" deletes what began before it was asked for, so a job begun right after it stays.
//   loosescrew_card       a job card that its owner gave a link: the thing, the fault, the tools, parts and steps. No photo, no note, no answers. Deleted when the owner stops the link,
//                         on "Delete my data", and 90 days after it was made. Whose: its owner's.
//   loosescrew_used       how much a person has used in a day of what costs money. A day's rows are deleted two nights later. Whose: that person's.
//   loosescrew_forgotten  when somebody last deleted their data, under a hash of their id, for 91 days. Every instance checks it in the statement
//                         that saves a job or a card, so nothing that began before a deletion is written after it. Whose: nobody's; it holds no id.
public partial class LooseScrewApp
{
    // When the database is slow, a page waits at most this long and then goes on without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestCheckOfWords = TimeSpan.FromSeconds(7);
    private const int MostLinks = 10;

    private readonly Keeping _keeping = new();

    private bool _isLoaded;
    private bool _isLoading;

    /// <summary>The saved job could not be read, so the page says that there may be one.</summary>
    private bool _isUnread;

    private bool _isDirty;
    private bool _isSaving;

    /// <summary>The job on the page is not saved, after several attempts. The page says so, and saving goes on being tried.</summary>
    private bool _isUnsaved;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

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
                    CREATE TABLE IF NOT EXISTS loosescrew_job (user_id text PRIMARY KEY, job_id text NOT NULL, version bigint NOT NULL, job text NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS loosescrew_card (id text PRIMARY KEY, user_id text NOT NULL, job_id text NOT NULL, fault text NOT NULL, card text NOT NULL, made_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS loosescrew_card_user ON loosescrew_card (user_id);
                    CREATE TABLE IF NOT EXISTS loosescrew_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS loosescrew_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    ALTER TABLE loosescrew_job ADD COLUMN IF NOT EXISTS began_at timestamptz NOT NULL DEFAULT 'epoch';
                    ALTER TABLE loosescrew_card ADD COLUMN IF NOT EXISTS began_at timestamptz NOT NULL DEFAULT 'epoch';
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

    /// <summary>Counts one more of what costs money, for the person this instance belongs to. The count and the check are one statement, so two pages can't both get the last one.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(Costly what)
    {
        var userId = UserId;

        try
        {
            var used = await CountAsync(userId, what).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used. The sample jobs go on
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO loosescrew_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = loosescrew_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";
    private const string IsForgotten = "SELECT EXISTS (SELECT 1 FROM loosescrew_forgotten f WHERE f.mark = @mark AND f.at >= @since)";

    /// <summary>The job has changed: it is saved as it is now, soon. Changes that come while a save runs are saved by one more save after it.</summary>
    private void SaveSoon()
    {
        lock (_gate)
        {
            _isDirty = true;

            if (_isSaving)
            {
                return;
            }

            _isSaving = true;
        }

        SaveLoopAsync().ObserveInBackground();
    }

    private async Task SaveLoopAsync()
    {
        var failures = 0;

        while (true)
        {
            Job? job;
            string? json;

            lock (_gate)
            {
                if (!_isDirty)
                {
                    _isSaving = false;
                    return;
                }

                _isDirty = false;
                (job, json) = (_job, _job?.ToJson());
            }

            try
            {
                var kept = await _keeping.KeepAsync(UserId, job?.Since ?? DateTimeOffset.UtcNow, () => WriteJobAsync(UserId, job, json));
                var wasUnsaved = false;

                lock (_gate)
                {
                    (wasUnsaved, _isUnsaved, failures) = (_isUnsaved, false, 0);

                    // The person deleted their data after this job began, here or in another instance: it is not kept in memory either
                    if (kept == null && _job == job && job != null)
                    {
                        Clear();
                        wasUnsaved = true;
                    }
                }

                if (kept == null && job != null)
                {
                    Hush();
                    Tell("Your data was deleted, so this job is gone too.");
                }

                if (wasUnsaved)
                {
                    Show();
                }
            }
            catch (Exception e)
            {
                failures++;
                Log.Instance.Warning($"Attempt {failures} to save the job of user {UserId} failed: {e.GetType().Name}");

                lock (_gate)
                {
                    // Tried again with whatever the job is by then
                    _isDirty = true;

                    if (failures == 3)
                    {
                        _isUnsaved = true;
                    }
                }

                if (failures == 3)
                {
                    Log.Instance.Error($"The job of user {UserId} is not saved after 3 attempts, and saving goes on being tried");
                    Show();
                }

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

    /// <returns>"saved", or null when the person has deleted their data since the job began, so that nothing is kept.</returns>
    private async Task<string?> WriteJobAsync(string userId, Job? job, string? json)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);

        if (job == null)
        {
            await db.ExecuteAsync("DELETE FROM loosescrew_job WHERE user_id = @userId", new { userId }, saving);
        }
        else if (await db.QueryFirstAsync<bool>(IsForgotten, new { mark, since = job.Since }, saving))
        {
            return null;
        }
        else
        {
            // Two instances of one person exist for a moment at a deploy. The one that is stopping may save late: it never writes an earlier state over a later one of the same job,
            // nor an older job over a newer one
            await db.ExecuteAsync("""
                INSERT INTO loosescrew_job (user_id, job_id, version, job, began_at) VALUES (@userId, @Id, @Version, @json, @Since)
                ON CONFLICT (user_id) DO UPDATE SET job_id = EXCLUDED.job_id, version = EXCLUDED.version, job = EXCLUDED.job, began_at = EXCLUDED.began_at, seen_at = now()
                WHERE (loosescrew_job.job_id = EXCLUDED.job_id AND loosescrew_job.version <= EXCLUDED.version) OR (loosescrew_job.job_id <> EXCLUDED.job_id AND loosescrew_job.began_at <= EXCLUDED.began_at)
                """, new { userId, job.Id, job.Version, json, job.Since }, saving);
        }

        await saving.CommitAsync();
        return "saved";
    }

    /// <summary>Brings back the job the person had open, once for an instance, and notes that they were here, which keeps it for another 90 days.</summary>
    private async Task LoadJobAsync()
    {
        lock (_gate)
        {
            if (_isLoaded || _isLoading)
            {
                return;
            }

            _isLoading = true;
        }

        var isLost = false;

        try
        {
            var json = await ReadJobAsync(UserId).WaitAsync(LongestRead);

            lock (_gate)
            {
                _isUnread = false;

                // A safeguard: no job begins while the saved one is being read (WhyNotBegin). If one ever does, it stays
                if (_isLoaded)
                {
                    return;
                }

                _isLoaded = true;

                if (json != null && Job.FromJson(json) is var saved && (saved == null || !_keeping.IsForgottenSince(UserId, saved.Since)))
                {
                    // A job that began with a photo and has no card yet can't go on: the photo was only in memory
                    _job = saved is { } job && (job.Sample != null || job.Phase != Phase.Asking) ? job : null;
                    isLost = _job == null;
                }
            }

            if (isLost)
            {
                Tell("Your last job had no card yet, and its photo was not kept. Take the photo again.");
                SaveSoon();
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The job of user {UserId} could not be read: {e.GetType().Name}");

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

    private async Task<string?> ReadJobAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<string>("UPDATE loosescrew_job SET seen_at = now() WHERE user_id = @userId RETURNING job", new { userId });
    }

    /// <summary>A link that the person made to one of their cards.</summary>
    private sealed record Link(string Id, string Fault);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Link>> _links = new([]);

    private async Task LoadLinksAsync()
    {
        try
        {
            _links.Value = await ReadLinksAsync(UserId).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            // The list in the menu stays as it was. It is read again after the next link is made or stopped
            Log.Instance.Warning($"The links of user {UserId} could not be listed: {e.GetType().Name}");
        }
    }

    private async Task<IReadOnlyList<Link>> ReadLinksAsync(string userId)
    {
        await using var db = await OpenAsync();
        return [.. await db.QueryAsync<Link>("SELECT id AS Id, fault AS Fault FROM loosescrew_card WHERE user_id = @userId ORDER BY made_at DESC", new { userId })];
    }

    /// <summary>Gives the open job's card a link, after a safety model has read all of it. A card that could not be checked gets none.</summary>
    /// <returns>The link's id.</returns>
    private async Task<string> ShareAsync()
    {
        Job job;
        Card card;
        string thing;

        lock (_gate)
        {
            if (_job is not { Card: { } written } current)
            {
                throw new UserException("There is no job card to send.");
            }

            // "Send" pressed on two pages at once makes one link and counts once
            if (_isSharing)
            {
                throw new UserException("Still making the link.");
            }

            (job, card, thing, _isSharing) = (current, written, current.Seen?.Thing ?? "", true);
        }

        try
        {
            var userId = UserId;

            if (await FindLinkAsync(userId, job.Id) is { } made)
            {
                return made;
            }

            if (await WhyNotAsync(Costly.Share) is { } reason)
            {
                throw new UserException(reason);
            }

            var everything = string.Join("\n", card.Steps.SelectMany(s => new[] { s.Do, s.Result, s.Caution }).Concat(card.Items.Select(i => i.Name)).Append(card.Fault).Append(thing).Where(t => t.Length > 0));

            switch (await CheckAsync(everything))
            {
                case Fit.No:
                    throw new UserException("This card can't be given a link.");
                case Fit.NotChecked:
                    throw new UserException("A link can't be made right now. Try again in a moment.");
            }

            lock (_gate)
            {
                // The job was ended, or refused by a photo check, while its card was read: what is thrown away gets no link
                if (_job != job || job.Card != card)
                {
                    throw new UserException("That job has ended, so its card gets no link.");
                }
            }

            var json = JsonSerializer.Serialize(new { Thing = thing, Card = Drawn(card), IsSample = job.Sample != null }, ViewFormat);
            var kept = await _keeping.KeepAsync(userId, job.Since, () => WriteCardAsync(userId, Stored.NewId(), job, card.Fault, json));
            await LoadLinksAsync();

            return kept switch
            {
                null => throw new UserException("Your data was deleted, so this card gets no link."),
                "full" => throw new UserException($"You have {MostLinks} links. Stop one in the menu first."),
                _ => kept,
            };
        }
        finally
        {
            lock (_gate)
            {
                _isSharing = false;
            }
        }
    }

    private async Task<string?> FindLinkAsync(string userId, string jobId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<string>("SELECT id FROM loosescrew_card WHERE user_id = @userId AND job_id = @jobId", new { userId, jobId });
    }

    /// <summary>Looking for the job's link and making one are one step, under the person's lock, so one job never gets two links, from two pages or two instances.</summary>
    /// <returns>The link's id, which is the one the job has already when it has one; "full" (which no id can be) when the person has as many links as they may; null when they have deleted their data since the job began.</returns>
    private async Task<string?> WriteCardAsync(string userId, string id, Job job, string fault, string json)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);

        if (await db.QueryFirstAsync<bool>(IsForgotten, new { mark, since = job.Since }, saving))
        {
            return null;
        }

        if (await db.QueryFirstOrDefaultAsync<string>("SELECT id FROM loosescrew_card WHERE user_id = @userId AND job_id = @jobId", new { userId, jobId = job.Id }, saving) is { } made)
        {
            return made;
        }

        if (await db.QueryFirstAsync<long>("SELECT count(*) FROM loosescrew_card WHERE user_id = @userId", new { userId }, saving) >= MostLinks)
        {
            return "full";
        }

        await db.ExecuteAsync("INSERT INTO loosescrew_card (id, user_id, job_id, fault, card, began_at) VALUES (@id, @userId, @jobId, @fault, @json, @Since)",
            new { id, userId, jobId = job.Id, fault, json, job.Since }, saving);
        await saving.CommitAsync();
        return id;
    }

    [Ikon.Teleport.Teleport]
    private sealed partial record Stopped(string CardId);

    private static readonly GlobalSignal<Stopped> LinkStopped = new();

    /// <summary>Stops a link: the card behind it is deleted, and pages that show it stop showing it.</summary>
    private async Task UnshareAsync(string id)
    {
        var userId = ReactiveScope.UserId;

        await using (var db = await OpenAsync())
        {
            await db.ExecuteAsync("DELETE FROM loosescrew_card WHERE id = @id AND user_id = @userId", new { id, userId });
        }

        await LoadLinksAsync();

        // An instance does not hear its own signal, and the owner may have the card's link open in another tab of theirs
        HearStopped(new Stopped(id));

        try
        {
            if (!await LinkStopped.PublishAsync(new Stopped(id)))
            {
                // The card is deleted, so the link opens nothing. A page of another instance that has it open shows it until it is reloaded
                Log.Instance.Warning($"Pages that show card {Stored.Short(id)} were not told that its link stopped: the signal was not sent");
            }
        }
        catch (Exception e)
        {
            // As above: the link opens nothing, and only pages that have it open already go on showing it
            Log.Instance.Warning($"Pages that show card {Stored.Short(id)} were not told that its link stopped: {e.GetType().Name}");
        }
    }

    private void HearStopped(Stopped stopped)
    {
        foreach (var client in app.Clients)
        {
            if (_cardPage.ValueFor(client.SessionId) is { Id: var id } && id == stopped.CardId)
            {
                _cardPage.SetFor(client.SessionId, CardPage.Gone);
            }
        }
    }

    /// <summary>What a page shows that was opened by a card's link.</summary>
    /// <param name="State">"loading", "shown", "gone" or "failed" (the database could not be read, which is not the card being gone).</param>
    private sealed record CardPage(string State, string Id, string OwnerId, string Card)
    {
        public static readonly CardPage Gone = new("gone", "", "", "");
    }

    // Server-side: it holds the id of the card's owner, which the page that reads the card must not get
    [ServerOnly]
    private readonly ClientReactive<CardPage?> _cardPage = new(null);

    private sealed record CardRow(string UserId, string Card);

    private async Task OpenCardPageAsync(int client, string id)
    {
        // What cannot be an id is not looked up
        if (!Stored.MayBeId(id))
        {
            _cardPage.SetFor(client, CardPage.Gone);
            return;
        }

        _cardPage.SetFor(client, new CardPage("loading", id, "", ""));

        try
        {
            var row = await ReadCardAsync(id).WaitAsync(LongestRead);

            if (app.Clients[client] != null)
            {
                _cardPage.SetFor(client, row == null ? CardPage.Gone : new CardPage("shown", id, row.UserId, row.Card));
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Card {Stored.Short(id)} could not be read: {e.GetType().Name}");

            if (app.Clients[client] != null)
            {
                _cardPage.SetFor(client, new CardPage("failed", id, "", ""));
            }
        }
    }

    private async Task<CardRow?> ReadCardAsync(string id)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<CardRow>("SELECT user_id AS UserId, card AS Card FROM loosescrew_card WHERE id = @id", new { id });
    }

    /// <returns>NotChecked also when the check could not run. What nobody could check gets no link.</returns>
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
                Log.Instance.Warning($"Attempt {attempt} to check a card of user {UserId} failed: {e.GetType().Name}");
            }
        }

        return Fit.NotChecked;
    }

    /// <summary>"Delete my data". Only the counts of what they used stay, or deleting would lift the day's limits.</summary>
    /// <param name="at">When the person asked for it. What began before is deleted, and nothing of it is written after this, by any instance. A job that they begin after it is theirs to keep.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO loosescrew_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(loosescrew_forgotten.at, EXCLUDED.at);
            DELETE FROM loosescrew_job WHERE user_id = @userId AND began_at <= @at;
            DELETE FROM loosescrew_card WHERE user_id = @userId AND began_at <= @at;
            """, new { userId, mark, at }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the jobs of people who have not been here for 90 days, cards made 90 days ago, the counts from before yesterday, and the marks of deletions after 91 days.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM loosescrew_used WHERE day < current_date - 1;
            DELETE FROM loosescrew_job WHERE seen_at < now() - interval '90 days';
            DELETE FROM loosescrew_card WHERE made_at < now() - interval '90 days';
            DELETE FROM loosescrew_forgotten WHERE at < now() - interval '91 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}

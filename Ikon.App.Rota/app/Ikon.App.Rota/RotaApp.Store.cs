// What the app keeps:
//   rota_team       one row for each team: its owner, and its people, cover, plan and settled conflicts as one document. Deleted by its owner's "Delete this team", "Delete my data" or account deletion,
//                   and 90 days after anybody last opened or changed it. Whose: its owner's.
//   rota_member     which user said they are which team member. Deleted with the team, when the member or the manager lets go of it, and with that user's data. Whose: that user's.
//   rota_ask        one row for each wish and each trade request: the rule or the two shifts, and for a wish the words it was asked in, when a safety model passed them.
//                   Deleted with the team, when it is removed or done, and with the data of the user who asked (for a trade, also of the user who agreed). Whose: that user's.
//   rota_used       how much a person has used in a day of what costs money, and under "*" how much everybody has together. A day's rows are deleted two nights later.
//                   Whose: that person's; the "*" rows are nobody's.
//   rota_forgotten  when somebody last deleted their data, under a hash of their id, for 91 days. The transaction that saves anything of a person, a new team included, checks it,
//                   so nothing that began before a deletion is written after it. Whose: nobody's; it holds no id.
// The example ward is never saved.
public partial class RotaApp
{
    // When the database is slow, a page waits at most this long and then goes on without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestCheckOfWords = TimeSpan.FromSeconds(7);
    private const int KeptDays = 90;
    private const int MostTeams = 5;

    private readonly Keeping _keeping = new();
    private bool _isLoading;
    private bool _isSaving;

    /// <summary>Something of the team is not saved, after several attempts. The page says so, and saving goes on being tried.</summary>
    private bool _isUnsaved;

    /// <summary>Something could not be saved at all and was given up, while other things were saved. The page says so until the instance stops.</summary>
    private bool _isLost;

    /// <summary>A save of the team's document found no team: it was deleted from elsewhere.</summary>
    private bool _isFoundGone;

    /// <summary>The UTC day on which this instance last noted that somebody opened the team.</summary>
    private DateOnly _seenDay;

    /// <summary>What is still to be written, under the id of what it writes. A later change to the same thing takes the place of an earlier one.</summary>
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);

    /// <param name="Owners">Whose it is, and when each one's part began. Nothing that began before a person deleted their data is written.</param>
    /// <param name="Failed">How often writing it has failed.</param>
    private sealed record Pending((string UserId, DateTimeOffset Since)[] Owners, Func<DbConnection, DbTransaction, Task> Write, int Failed = 0);

    // A write that fails this often while other writes go through is not failing for the database's sake
    private const int MostAttempts = 5;

    /// <summary>A team as its row holds it. The wishes, trades and claims are rows of their own, so that a person's can be deleted without reading any team.</summary>
    private sealed record Doc(Team Team, string[] Rows, List<Note> Notes, Made? Made, Conflict? Conflict, bool IsStale, int[]? Held = null, bool IsMoved = false);

    private sealed record AskBody(Wish? Wish, Trade? Trade, string State, string? By, long At);

    private static readonly JsonSerializerOptions RowFormat = new();

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>Makes the tables, and tries again for a while when the database does not answer.</summary>
    private async Task PrepareAsync()
    {
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                await using var db = await OpenAsync();
                await db.ExecuteAsync("""
                    CREATE TABLE IF NOT EXISTS rota_team (id text PRIMARY KEY, user_id text NOT NULL, doc text NOT NULL, version bigint NOT NULL, since timestamptz NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS rota_team_user ON rota_team (user_id);
                    CREATE TABLE IF NOT EXISTS rota_member (team_id text NOT NULL, person_id text NOT NULL, user_id text NOT NULL, since timestamptz NOT NULL, PRIMARY KEY (team_id, person_id));
                    CREATE INDEX IF NOT EXISTS rota_member_user ON rota_member (user_id);
                    CREATE TABLE IF NOT EXISTS rota_ask (id text PRIMARY KEY, team_id text NOT NULL, user_id text NOT NULL, other_user_id text, body text NOT NULL, words text, made_at timestamptz NOT NULL);
                    CREATE INDEX IF NOT EXISTS rota_ask_team ON rota_ask (team_id);
                    CREATE INDEX IF NOT EXISTS rota_ask_user ON rota_ask (user_id);
                    CREATE TABLE IF NOT EXISTS rota_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS rota_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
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

    private sealed record Used(int Mine, int? All);

    /// <summary>
    /// Counts one more of what costs money, for the person who asks and for everybody together. The counts and the check are one statement, so two pages can't both get the last one.
    /// What a person is refused for their own day is not counted for everybody, so nobody can use up the others' day by pressing on.
    /// </summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        try
        {
            await using var db = await OpenAsync();
            var used = await db.QueryFirstAsync<Used>("""
                WITH mine AS (
                    INSERT INTO rota_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
                    ON CONFLICT (user_id, day, what) DO UPDATE SET used = rota_used.used + 1 RETURNING used),
                everybody AS (
                    INSERT INTO rota_used (user_id, day, what, used) SELECT @all, @day, @what, 1 FROM mine WHERE mine.used <= @most
                    ON CONFLICT (user_id, day, what) DO UPDATE SET used = rota_used.used + 1 RETURNING used)
                SELECT mine.used AS Mine, (SELECT used FROM everybody) AS "All" FROM mine
                """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString(), all = DailyLimit.Everybody, most = DailyLimit.Most(what) }).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used.Mine, used.All);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used. The plan, the checks and "why me?" go on: they cost nothing
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    /// <returns>NotChecked also when the check could not run. What nobody could check is shown to nobody else.</returns>
    private async Task<Fit> CheckAsync(string words, string userId)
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
                Log.Instance.Warning($"Attempt {attempt} to check words of user {userId} failed: {e.GetType().Name}");
            }
        }

        return Fit.NotChecked;
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";
    private const string IsForgotten = "SELECT EXISTS (SELECT 1 FROM rota_forgotten f WHERE f.mark = @mark AND f.at >= @since)";

    /// <summary>The team's document is written soon, as it is now. Called with the gate held.</summary>
    private void KeepBoard(Board board)
    {
        if (board.IsExample)
        {
            return;
        }

        var (id, ownerId, version) = (board.Id, board.OwnerId, board.Epoch);
        var doc = JsonSerializer.Serialize(ToDoc(board), RowFormat);

        // An update and never an insert: a team that was deleted is not brought back. The version keeps an older instance's late save from going over a newer one.
        // A save also counts as somebody having opened the team. One that updates no row, for a team that is not there, means that the team was deleted from elsewhere
        Keep("team", [(ownerId, board.Since)], async (db, saving) =>
        {
            var updated = await db.ExecuteAsync("UPDATE rota_team SET doc = @doc, version = @version, seen_at = now() WHERE id = @id AND user_id = @ownerId AND version <= @version", new { id, ownerId, doc, version }, saving);

            if (updated == 0 && !await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM rota_team WHERE id = @id)", new { id }, saving))
            {
                _isFoundGone = true;
            }
        });
    }

    /// <summary>Notes that somebody opened the team, at most once a day, which keeps it for another 90 days. Called with the gate held.</summary>
    private void Seen()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (_seenDay == today || !Stored.MayBeId(TeamId))
        {
            return;
        }

        _seenDay = today;
        var id = TeamId;
        Keep("seen", [], (db, saving) => db.ExecuteAsync("UPDATE rota_team SET seen_at = now() WHERE id = @id", new { id }, saving));
    }

    private static Doc ToDoc(Board board) => new(board.Team, [.. board.Rows.Select(r => string.Concat(r.Select(k => k < 0 ? '-' : "ELN"[k])))], board.Notes, board.Made, board.Conflict, board.IsStale, [.. board.Held], board.IsMoved);

    /// <summary>Called with the gate held.</summary>
    private void KeepAsk(Board board, Ask ask)
    {
        if (!board.IsExample)
        {
            KeepRow(board.Id, ask.Wish.Id, [(ask.ByUser, ask.At)], new AskBody(ask.Wish, null, ask.State, ask.By, ask.At.ToUnixTimeMilliseconds()), ask.Words, ask.At);
        }
    }

    /// <summary>Called with the gate held.</summary>
    private void KeepTrade(Board board, Trade trade)
    {
        if (!board.IsExample)
        {
            // What belongs to the person who agreed began when they agreed, not when they were asked
            (string, DateTimeOffset)[] owners = trade.OtherUser == null ? [(trade.ByUser, trade.At)] : [(trade.ByUser, trade.At), (trade.OtherUser, trade.AgreedAt ?? trade.At)];
            KeepRow(board.Id, trade.Id, owners, new AskBody(null, trade with { ByUser = "", OtherUser = null }, trade.State, null, trade.At.ToUnixTimeMilliseconds()), null, trade.At);
        }
    }

    private void KeepRow(string teamId, string id, (string UserId, DateTimeOffset Since)[] owners, AskBody row, string? words, DateTimeOffset at)
    {
        var body = JsonSerializer.Serialize(row, RowFormat);
        var (userId, otherUserId) = (owners[0].UserId, owners.Length > 1 ? owners[1].UserId : null);

        // Nothing is written for a team that is no longer there
        Keep($"ask {id}", owners, (db, saving) => db.ExecuteAsync("""
            INSERT INTO rota_ask (id, team_id, user_id, other_user_id, body, words, made_at)
            SELECT @id, @teamId, @userId, @otherUserId, @body, @words, @at WHERE EXISTS (SELECT 1 FROM rota_team t WHERE t.id = @teamId)
            ON CONFLICT (id) DO UPDATE SET body = EXCLUDED.body, words = EXCLUDED.words, other_user_id = EXCLUDED.other_user_id WHERE rota_ask.team_id = EXCLUDED.team_id AND rota_ask.user_id = EXCLUDED.user_id
            """, new { id, teamId, userId, otherUserId, body, words, at }, saving));
    }

    /// <summary>A wish or a trade is gone: its row goes, and nothing waiting to be written for it is written. Called with the gate held.</summary>
    private void DropAsk(Board board, string id)
    {
        if (!board.IsExample)
        {
            var teamId = board.Id;
            Keep($"ask {id}", [], (db, saving) => db.ExecuteAsync("DELETE FROM rota_ask WHERE id = @id AND team_id = @teamId", new { id, teamId }, saving));
        }
    }

    /// <summary>Somebody said which team member they are, or no longer is. Called with the gate held.</summary>
    private void KeepClaim(Board board, string personId, string? userId)
    {
        var (teamId, since) = (board.Id, DateTimeOffset.UtcNow);

        if (userId == null)
        {
            Keep($"member {personId}", [], (db, saving) => db.ExecuteAsync("DELETE FROM rota_member WHERE team_id = @teamId AND person_id = @personId", new { teamId, personId }, saving));
            return;
        }

        Keep($"member {personId}", [(userId, since)], (db, saving) => db.ExecuteAsync("""
            INSERT INTO rota_member (team_id, person_id, user_id, since)
            SELECT @teamId, @personId, @userId, @since WHERE EXISTS (SELECT 1 FROM rota_team t WHERE t.id = @teamId)
            ON CONFLICT (team_id, person_id) DO UPDATE SET user_id = EXCLUDED.user_id, since = EXCLUDED.since
            """, new { teamId, personId, userId, since }, saving));
    }

    /// <summary>Called with the gate held.</summary>
    private void Keep(string key, (string UserId, DateTimeOffset Since)[] owners, Func<DbConnection, DbTransaction, Task> write)
    {
        _pending[key] = new Pending(owners, write);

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

                batch = [.. _pending];
                _pending.Clear();
            }

            var (hasFailed, hasSaved, isLost) = (false, false, false);
            List<(string Key, Pending Pending)> failed = [];

            foreach (var (key, pending) in batch)
            {
                try
                {
                    await WriteAsync(pending);
                    hasSaved = true;
                }
                catch (Exception e)
                {
                    hasFailed = true;
                    Log.Instance.Warning($"Something of team {TeamMark} was not saved and is tried again: {e.GetType().Name}");
                    failed.Add((key, pending with { Failed = pending.Failed + 1 }));
                }
            }

            lock (_gate)
            {
                foreach (var (key, pending) in failed)
                {
                    // The database took other writes and has refused this one several times: it will never take it, and it must not keep every later save waiting
                    if (hasSaved && pending.Failed >= MostAttempts)
                    {
                        isLost = true;
                        Log.Instance.Error($"A row of team {TeamMark} ({key.Split(' ')[0]}) was given up after {pending.Failed} attempts and is not saved");
                        continue;
                    }

                    // Tried again, unless the same thing has changed since: then the newer change is what gets written
                    _pending.TryAdd(key, pending);
                }

                hasFailed = failed.Count > 0 && _pending.Count > 0;

                if (_isFoundGone && _board != null)
                {
                    (_board, _boardState) = (null, "gone");
                    _pending.Clear();
                    isLost = false;
                    hasFailed = false;
                }
                else if (isLost)
                {
                    _isLost = true;
                }
            }

            if (isLost || _boardState == "gone")
            {
                ShowAll();
            }

            bool wasUnsaved;

            lock (_gate)
            {
                failures = hasFailed ? failures + 1 : 0;
                wasUnsaved = _isUnsaved;
                _isUnsaved = failures >= 3;
            }

            if (wasUnsaved != (failures >= 3))
            {
                if (failures == 3)
                {
                    Log.Instance.Error($"Team {TeamMark} is not saved after 3 attempts, and saving goes on being tried");
                }

                ShowAll();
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

    /// <summary>Writes one thing in a transaction of its own. When one of its owners has deleted their data since it began, nothing is written.</summary>
    private async Task WriteAsync(Pending pending)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();

        // Always in the same order, so that two writes for the same two people can't wait for each other
        foreach (var (userId, since) in pending.Owners.OrderBy(o => o.UserId, StringComparer.Ordinal))
        {
            var mark = Stored.Mark(userId);
            await db.ExecuteAsync(LockPerson, new { mark }, saving);

            if (await db.QueryFirstAsync<bool>(IsForgotten, new { mark, since }, saving))
            {
                return;
            }
        }

        await pending.Write(db, saving);
        await saving.CommitAsync();
    }

    private sealed record TeamRow(string UserId, string Doc, long Version, DateTime Since);

    private sealed record MemberRow(string PersonId, string UserId, DateTime Since);

    private sealed record AskRow(string Id, string UserId, string? OtherUserId, string Body, string? Words);

    /// <summary>Reads the team of this instance, once.</summary>
    private async Task LoadAsync()
    {
        lock (_gate)
        {
            if (_boardState is "here" or "gone" || _isLoading)
            {
                return;
            }

            (_isLoading, _boardState) = (true, "loading");
        }

        ShowAll();
        Board? board = null;
        var state = "gone";

        try
        {
            if (Stored.MayBeId(TeamId))
            {
                board = await ReadAsync(TeamId).WaitAsync(LongestRead);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Team {TeamMark} could not be read: {e.GetType().Name}");
            state = "unread";
        }

        lock (_gate)
        {
            _isLoading = false;

            if (board != null)
            {
                // Somebody may have deleted their data while the team was read: what was read of theirs is let go before anybody sees it
                foreach (var (userId, at) in _keeping.Forgotten)
                {
                    board = board == null || board.Without(userId, at) ? null : board;
                }

                // Their rows are deleted already
                board?.Out.Clear();
            }

            (_board, _boardState, _isFoundGone) = (board, board == null ? state : "here", false);
        }

        ShowAll();
    }

    private async Task<Board?> ReadAsync(string teamId)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<TeamRow>("UPDATE rota_team SET seen_at = now() WHERE id = @teamId RETURNING user_id AS UserId, doc AS Doc, version AS Version, since AS Since", new { teamId });

        if (row == null || JsonSerializer.Deserialize<Doc>(row.Doc, RowFormat) is not { } doc)
        {
            return null;
        }

        var members = (await db.QueryAsync<MemberRow>("SELECT person_id AS PersonId, user_id AS UserId, since AS Since FROM rota_member WHERE team_id = @teamId", new { teamId })).ToList();
        var asks = (await db.QueryAsync<AskRow>("SELECT id AS Id, user_id AS UserId, other_user_id AS OtherUserId, body AS Body, words AS Words FROM rota_ask WHERE team_id = @teamId ORDER BY made_at, id", new { teamId })).ToList();
        var team = doc.Team;
        var rows = new Model(team, []).Empty();

        for (var p = 0; p < rows.Length && p < doc.Rows.Length; p++)
        {
            for (var d = 0; d < rows[p].Length && d < doc.Rows[p].Length; d++)
            {
                rows[p][d] = (sbyte)"ELN".IndexOf(doc.Rows[p][d], StringComparison.Ordinal);
            }
        }

        List<Ask> wishes = [];
        List<Trade> trades = [];

        foreach (var kept in asks)
        {
            if (JsonSerializer.Deserialize<AskBody>(kept.Body, RowFormat) is not { } body)
            {
                continue;
            }

            if (body.Wish is { } wish && wish.WhyNot(team) == null)
            {
                wishes.Add(new Ask(wish, body.State, body.By, kept.UserId, kept.Words, DateTimeOffset.FromUnixTimeMilliseconds(body.At)));
            }
            else if (body.Trade is { } trade)
            {
                trades.Add(trade with { ByUser = kept.UserId, OtherUser = kept.OtherUserId });
            }
        }

        var board = new Board(team, rows, wishes)
        {
            Id = teamId, OwnerId = row.UserId, Since = new DateTimeOffset(DateTime.SpecifyKind(row.Since, DateTimeKind.Utc)), Epoch = row.Version,
            Made = doc.Made, Conflict = doc.Conflict, IsStale = doc.IsStale, IsMoved = doc.IsMoved,
        };

        // A trade that can't be made on the plan as it is stays hidden until a solve deletes it, as it does while the instance runs
        board.Trades.AddRange(trades);

        foreach (var member in members.Where(m => team.People.Any(p => p.Id == m.PersonId)))
        {
            board.Claims[member.PersonId] = member.UserId;
        }

        // A note quotes a wish. One whose wish is no longer there is not read: its person may have deleted their data while no instance had the team open
        board.Notes.AddRange((doc.Notes ?? []).Where(n => n.WishId != null && board.AskOf(n.WishId) != null));
        board.Held.UnionWith((doc.Held ?? []).Where(c => c >= 0 && c < team.People.Count * team.Days));
        return board;
    }

    /// <summary>
    /// Saves a board as a team of the person's own, once: a second save of the same id changes nothing. The mark of a deletion is checked in the same transaction,
    /// so a team whose saving began before its person deleted their data is not saved after it, whichever instance was asked to delete.
    /// </summary>
    private async Task InsertTeamAsync(Board saved)
    {
        var (id, userId, since) = (saved.Id, saved.OwnerId, saved.Since);
        var doc = JsonSerializer.Serialize(ToDoc(saved), RowFormat);
        var result = await _keeping.KeepAsync(userId, since, async () =>
        {
            await using var db = await OpenAsync();
            await using var saving = await db.BeginTransactionAsync();
            var mark = Stored.Mark(userId);
            await db.ExecuteAsync(LockPerson, new { mark }, saving);

            if (await db.QueryFirstAsync<bool>(IsForgotten, new { mark, since }, saving))
            {
                return "forgotten";
            }

            if (await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM rota_team WHERE id = @id AND user_id = @userId)", new { id, userId }, saving))
            {
                return "saved";
            }

            if (await db.QueryFirstAsync<long>("SELECT count(*) FROM rota_team WHERE user_id = @userId", new { userId }, saving) >= MostTeams)
            {
                return "full";
            }

            if (await db.ExecuteAsync("INSERT INTO rota_team (id, user_id, doc, version, since) VALUES (@id, @userId, @doc, 0, @since) ON CONFLICT (id) DO NOTHING", new { id, userId, doc, since }, saving) == 0)
            {
                return "taken";
            }

            foreach (var ask in saved.Asks)
            {
                var body = JsonSerializer.Serialize(new AskBody(ask.Wish, null, ask.State, ask.By, since.ToUnixTimeMilliseconds()), RowFormat);
                await db.ExecuteAsync("INSERT INTO rota_ask (id, team_id, user_id, body, made_at) VALUES (@askId, @id, @userId, @body, @since)", new { askId = ask.Wish.Id, id, userId, body, since }, saving);
            }

            await saving.CommitAsync();
            return "saved";
        });

        if (result != "saved")
        {
            throw new Refused(result == "full" ? string.Create(CultureInfo.InvariantCulture, $"You have {MostTeams} teams, which is the most. Delete one under \"Your teams\" first.") : "The team can't be saved right now.");
        }
    }

    /// <summary>"Delete my data". Only the counts of what they used stay, or deleting would lift the day's limits.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is written after this, by any instance.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO rota_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(rota_forgotten.at, EXCLUDED.at);
            DELETE FROM rota_ask a USING rota_team t WHERE a.team_id = t.id AND t.user_id = @userId;
            DELETE FROM rota_member m USING rota_team t WHERE m.team_id = t.id AND t.user_id = @userId;
            DELETE FROM rota_team WHERE user_id = @userId;
            DELETE FROM rota_ask WHERE user_id = @userId OR other_user_id = @userId;
            DELETE FROM rota_member WHERE user_id = @userId;
            """, new { userId, mark, at }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the teams that nobody opened for 90 days with everything in them, rows left without a team, the counts from before yesterday, and the marks of deletions after 91 days.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM rota_used WHERE day < current_date - 1;
            DELETE FROM rota_team WHERE seen_at < now() - interval '90 days';
            DELETE FROM rota_ask a WHERE a.made_at < now() - interval '1 hour' AND NOT EXISTS (SELECT 1 FROM rota_team t WHERE t.id = a.team_id);
            DELETE FROM rota_member m WHERE m.since < now() - interval '1 hour' AND NOT EXISTS (SELECT 1 FROM rota_team t WHERE t.id = m.team_id);
            DELETE FROM rota_forgotten WHERE at < now() - interval '91 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}

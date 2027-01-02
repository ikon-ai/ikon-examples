// What the app keeps, all of it in the database and none of it in files:
//   cleardesk_box        one row for a person's mailbox: whose addresses it is sorted for, what was left out of it, and its version. Whose: that person's. Nobody else ever reads it.
//   cleardesk_thread     a conversation of that mailbox: its messages as far as the app keeps them (headers that it reads and the sender's own words, no attachment and no file),
//                        the model's reply as it came, the person's note, their picks, and whether they are done with it. Whose: that person's.
//   cleardesk_tone       up to three emails that a person pasted as a sample of how they write. Whose: that person's.
//   cleardesk_used       how much a person has used today and yesterday of what costs money. The row with the id "*" counts for everybody together. Whose: that person's.
//   cleardesk_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statements that save check it,
//                        so nothing that began before a deletion is written after it. Whose: nobody's; it holds no id.
public partial class ClearDeskApp
{
    // When the database is slow, a page waits at most this long and then says that it can't be read right now
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    /// <summary>A mailbox is deleted when its owner has not opened it for this many days. Mail is the most private thing a person has, so this is shorter than the 90 days of other example apps.</summary>
    private const int KeptDays = 30;

    private readonly Keeping _keeping = new();

    private sealed record BoxRow(string Id, string Name, string MeName, string MeEmail, string Owners, DateTime AsOf, string Notice, int Version, string AlsoMine, bool IsOwnerPicked);

    private sealed record ThreadRow(string Id, string Chain, string State, string? Reply, string Note, string? Moved, string Picks, bool IsDone, bool IsLifted);

    private sealed record BoxVersion(string Id, int Version);

    private sealed record Counted(int Mine, int Everybody);

    private enum Saved
    {
        Kept,

        /// <summary>The person deleted their data after this began, or the mailbox it belongs to is gone, so nothing is kept.</summary>
        Gone,

        /// <summary>The mailbox in the database is another one, or a newer version, than the one this was worked out from. Nothing was written over it.</summary>
        Other,
    }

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
                    CREATE TABLE IF NOT EXISTS cleardesk_box (user_id text PRIMARY KEY, id text NOT NULL, name text NOT NULL, me_name text NOT NULL, me_email text NOT NULL, owners jsonb NOT NULL, as_of timestamptz NOT NULL,
                        notice text NOT NULL DEFAULT '', made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS cleardesk_thread (user_id text NOT NULL, id text NOT NULL, box_id text NOT NULL, place integer NOT NULL, chain jsonb NOT NULL, state text NOT NULL, reply text, note text NOT NULL DEFAULT '',
                        moved text, picks jsonb NOT NULL DEFAULT '{}', done boolean NOT NULL DEFAULT false, PRIMARY KEY (user_id, id));
                    CREATE TABLE IF NOT EXISTS cleardesk_tone (user_id text PRIMARY KEY, samples jsonb NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS cleardesk_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS cleardesk_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    ALTER TABLE cleardesk_box ADD COLUMN IF NOT EXISTS version integer NOT NULL DEFAULT 0;
                    ALTER TABLE cleardesk_box ADD COLUMN IF NOT EXISTS also_mine jsonb NOT NULL DEFAULT '[]';
                    ALTER TABLE cleardesk_box ADD COLUMN IF NOT EXISTS owner_picked boolean NOT NULL DEFAULT true;
                    ALTER TABLE cleardesk_thread ADD COLUMN IF NOT EXISTS lifted boolean NOT NULL DEFAULT false;
                    """);
                return;
            }
            catch (Exception e) when (attempt < 6)
            {
                // Until the tables are there, every count fails, and so nothing that costs money runs
                Log.Instance.Warning($"Attempt {attempt} to prepare the tables failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 5), app.StoppingToken);
            }
        }
    }

    /// <summary>Counts one more of what costs money, for the person and for everybody together.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        try
        {
            var used = await CountAsync(userId, what).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used.Mine, used.Everybody);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    /// <summary>One statement counts and reads both counts, so two pages that ask in the same moment can't both get the last one.
    /// What a person asks for past their own limit is not counted for everybody, so one account can't use up the day of all. Twenty visitors who have not signed in can:
    /// each is a person with a day of their own, and what stops them together is the limit for everybody.</summary>
    private async Task<Counted> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<Counted>("""
            WITH mine AS (
                INSERT INTO cleardesk_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = cleardesk_used.used + 1 RETURNING used),
            everybody AS (
                INSERT INTO cleardesk_used (user_id, day, what, used) SELECT @everybody, @day, @what, 1 FROM mine WHERE mine.used <= @most
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = cleardesk_used.used + 1 RETURNING used)
            SELECT mine.used AS Mine, COALESCE((SELECT used FROM everybody), 0) AS Everybody FROM mine
            """, new { userId, day = Today, what = what.ToString(), everybody = Stored.Everybody, most = DailyLimit.Most(what) });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    private const string IsForgotten = "EXISTS (SELECT 1 FROM cleardesk_forgotten f WHERE f.mark = @mark AND f.at >= @since)";

    private static object RowOf(string userId, string boxId, Card card, int place) => new
    {
        userId, boxId, place, id = card.Id, chain = JsonSerializer.Serialize(card.Chain, Stored.Json), state = card.State, reply = card.Raw, note = card.Note, moved = card.Moved?.ToString(),
        picks = JsonSerializer.Serialize(card.Picks, Stored.Json), done = card.IsDone, lifted = card.IsLifted,
    };

    /// <summary>Saves a mailbox in place of the person's earlier one: the row of the box and every conversation, in one transaction.
    /// Every save carries the version that it read. When the database holds another mailbox, or a newer version of this one, nothing is written: mail that this instance never saw is not replaced.</summary>
    /// <param name="since">When the upload began that made or changed it.</param>
    /// <param name="read">The version of the mailbox that this one was worked out from, or null when the person had none.</param>
    /// <returns>What became of it, and the version that the mailbox now has.</returns>
    private async Task<(Saved Saved, int Version)> SaveBoxAsync(string userId, Box box, IReadOnlyList<Card> cards, DateTimeOffset since, int? read)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);

        if (await db.QueryFirstAsync<bool>($"SELECT {IsForgotten}", new { mark, since }, saving))
        {
            await saving.CommitAsync();
            return (Saved.Gone, 0);
        }

        // A row that the nightly clean-up took away is written again whole, so that is no conflict. A row that this instance did not read, or read in an older version, is
        var there = await db.QueryFirstOrDefaultAsync<BoxVersion>("SELECT id AS Id, version AS Version FROM cleardesk_box WHERE user_id = @userId", new { userId }, saving);

        if (there is { } row && (read == null || row.Id != box.Id || row.Version != read))
        {
            await saving.CommitAsync();
            return (Saved.Other, row.Version);
        }

        var version = (read ?? 0) + 1;
        await db.ExecuteAsync("""
            INSERT INTO cleardesk_box (user_id, id, name, me_name, me_email, owners, as_of, notice, version, also_mine, owner_picked)
            VALUES (@userId, @id, @name, @meName, @meEmail, @owners::jsonb, @asOf, @notice, @version, @alsoMine::jsonb, @ownerPicked)
            ON CONFLICT (user_id) DO UPDATE SET id = EXCLUDED.id, name = EXCLUDED.name, me_name = EXCLUDED.me_name, me_email = EXCLUDED.me_email, owners = EXCLUDED.owners, as_of = EXCLUDED.as_of, notice = EXCLUDED.notice,
                version = EXCLUDED.version, also_mine = EXCLUDED.also_mine, owner_picked = EXCLUDED.owner_picked, seen_at = now()
            """, new
        {
            userId, id = box.Id, name = box.Name, meName = box.Me.Name, meEmail = box.Me.Email, owners = JsonSerializer.Serialize(box.Owners, Stored.Json), asOf = box.AsOf.UtcDateTime, notice = string.Join('\n', box.Notices), version,
            alsoMine = JsonSerializer.Serialize(box.Me.Emails.Skip(1), Stored.Json), ownerPicked = box.IsOwnerPicked,
        }, saving);
        await db.ExecuteAsync("DELETE FROM cleardesk_thread WHERE user_id = @userId", new { userId }, saving);
        await db.ExecuteAsync("""
            INSERT INTO cleardesk_thread (user_id, id, box_id, place, chain, state, reply, note, moved, picks, done, lifted) VALUES (@userId, @id, @boxId, @place, @chain::jsonb, @state, @reply, @note, @moved, @picks::jsonb, @done, @lifted)
            """, cards.Select((c, i) => RowOf(userId, box.Id, c, i)), saving);
        await saving.CommitAsync();
        return (Saved.Kept, version);
    }

    /// <summary>Saves what changed of one conversation: the model's reply, the note, the picks, the lane the person chose, whether they lifted a flag, and whether they are done with it.
    /// Only into the mailbox that it belongs to, in the version that this instance has. A change is something the person did, so it also keeps the mailbox for another 30 days.</summary>
    private async Task<Saved> SaveCardAsync(string userId, string boxId, int version, Card card, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var rows = await db.ExecuteAsync($"""
            UPDATE cleardesk_thread SET state = @state, reply = @reply, note = @note, moved = @moved, picks = @picks::jsonb, done = @done, lifted = @lifted
            WHERE user_id = @userId AND id = @id AND box_id = @boxId AND NOT {IsForgotten}
                AND EXISTS (SELECT 1 FROM cleardesk_box b WHERE b.user_id = @userId AND b.id = @boxId AND b.version = @version)
            """, new
        {
            userId, boxId, version, id = card.Id, state = card.State == "reading" ? "waiting" : card.State, reply = card.Raw, note = card.Note, moved = card.Moved?.ToString(), picks = JsonSerializer.Serialize(card.Picks, Stored.Json), done = card.IsDone,
            lifted = card.IsLifted, mark, since,
        }, saving);

        if (rows > 0)
        {
            await db.ExecuteAsync("UPDATE cleardesk_box SET seen_at = now() WHERE user_id = @userId AND id = @boxId", new { userId, boxId }, saving);
        }

        await saving.CommitAsync();
        return rows > 0 ? Saved.Kept : Saved.Gone;
    }

    /// <summary>The person has come back to a mailbox that this instance still holds in memory. Arriving keeps it for another 30 days, as reading it from the database does.</summary>
    private async Task TouchAsync(string userId)
    {
        try
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync("UPDATE cleardesk_box SET seen_at = now() WHERE user_id = @userId; UPDATE cleardesk_tone SET seen_at = now() WHERE user_id = @userId", new { userId }).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            // The mailbox is kept as long as the last touch that worked, and the next arrival or change touches it again
            Log.Instance.Warning($"The mailbox of user {userId} could not be marked as opened: {e.GetType().Name}");
        }
    }

    /// <summary>A person's mailbox, for that person alone. Reading it keeps it for another 30 days.</summary>
    private async Task<(BoxRow Box, IReadOnlyList<ThreadRow> Threads)?> ReadBoxAsync(string userId)
    {
        await using var db = await OpenAsync();
        var box = await db.QueryFirstOrDefaultAsync<BoxRow>("""
            UPDATE cleardesk_box SET seen_at = now() WHERE user_id = @userId
            RETURNING id AS Id, name AS Name, me_name AS MeName, me_email AS MeEmail, owners::text AS Owners, as_of AS AsOf, notice AS Notice, version AS Version, also_mine::text AS AlsoMine, owner_picked AS IsOwnerPicked
            """, new { userId });

        if (box == null)
        {
            return null;
        }

        List<ThreadRow> threads = [.. await db.QueryAsync<ThreadRow>("""
            SELECT id AS Id, chain::text AS Chain, state AS State, reply AS Reply, note AS Note, moved AS Moved, picks::text AS Picks, done AS IsDone, lifted AS IsLifted
            FROM cleardesk_thread WHERE user_id = @userId AND box_id = @boxId ORDER BY place LIMIT @most
            """, new { userId, boxId = box.Id, most = MailLimits.Usual.Threads })];
        return (box, threads);
    }

    private async Task<IReadOnlyList<string>> ReadToneAsync(string userId)
    {
        await using var db = await OpenAsync();
        var json = await db.QueryFirstOrDefaultAsync<string>("UPDATE cleardesk_tone SET seen_at = now() WHERE user_id = @userId RETURNING samples::text", new { userId });
        return json == null ? [] : JsonSerializer.Deserialize<List<string>>(json, Stored.Json) ?? [];
    }

    private async Task<Saved> SaveToneAsync(string userId, IReadOnlyList<string> samples, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var rows = samples.Count == 0
            ? await db.ExecuteAsync("DELETE FROM cleardesk_tone WHERE user_id = @userId", new { userId }, saving) + 1
            : await db.ExecuteAsync($"""
                INSERT INTO cleardesk_tone (user_id, samples) SELECT @userId, @samples::jsonb WHERE NOT {IsForgotten}
                ON CONFLICT (user_id) DO UPDATE SET samples = EXCLUDED.samples, seen_at = now()
                """, new { userId, samples = JsonSerializer.Serialize(samples, Stored.Json), mark, since }, saving);
        await saving.CommitAsync();
        return rows > 0 ? Saved.Kept : Saved.Gone;
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is kept after this, by any instance.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("INSERT INTO cleardesk_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(cleardesk_forgotten.at, EXCLUDED.at)", new { mark, at }, deleting);
        await db.ExecuteAsync("DELETE FROM cleardesk_thread WHERE user_id = @userId; DELETE FROM cleardesk_box WHERE user_id = @userId; DELETE FROM cleardesk_tone WHERE user_id = @userId", new { userId }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the mailboxes and tone samples that their owner has not opened for 30 days, conversations without a mailbox, the counts from before yesterday, and the marks of deletions that are older than a day.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync($"""
            DELETE FROM cleardesk_used WHERE day < current_date - 1;
            DELETE FROM cleardesk_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM cleardesk_box WHERE seen_at < now() - interval '{KeptDays} days';
            DELETE FROM cleardesk_tone WHERE seen_at < now() - interval '{KeptDays} days';
            DELETE FROM cleardesk_thread t WHERE NOT EXISTS (SELECT 1 FROM cleardesk_box b WHERE b.user_id = t.user_id AND b.id = t.box_id);
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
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
                return saved is Saved kept ? kept : Saved.Gone;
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
}

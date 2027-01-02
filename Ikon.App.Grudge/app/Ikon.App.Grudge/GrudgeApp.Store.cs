// What the app keeps:
//   grudge_person  what somebody is called, and whether they want to hear the arena. Names come only from here, so a new name or a deletion counts everywhere. Whose: that person's.
//   grudge_form    every form of every boss, in order. The boss of the world is '' and a room's boss has the room's name. Nobody's.
//   grudge_winner  who beat which form. Whose: the winner's.
//   grudge_habit   what a person did against a boss in all rounds together, without the names of friends. Whose: that person's.
//   grudge_used    how much of what costs money a person has used today. Whose: that person's.
public partial class GrudgeApp
{
    private sealed record PersonRow(string Name, bool IsMuted);

    private sealed record FormRow(int No, string Plan, int Rounds, DateTime? BeatenAt, string? CardId);

    private sealed record WinnerRow(int No, string UserId, string? Name);

    private sealed record CardRow(string Boss, int No, string Plan, DateTime BeatenAt);

    /// <summary>A form in the boss's story.</summary>
    private sealed record Chapter(int No, Plan Plan, int Rounds, DateTime? BeatenAt, IReadOnlyList<Winner> Winners);

    /// <summary>A win that somebody sent a link to.</summary>
    private sealed record Card(string Id, int No, Plan Plan, DateTime BeatenAt, IReadOnlyList<Winner> Winners);

    private sealed record Winner(string UserId, string Name);

    private static IReadOnlyList<Winner> WinnersOf(IEnumerable<WinnerRow> rows)
    {
        var all = rows.ToList();
        return [.. all.Zip(Words.NamesOf(all.Select(r => (r.UserId, r.Name))), (row, name) => new Winner(row.UserId, name))];
    }

    /// <summary>The boss of this instance: the world's, or a room's own.</summary>
    private string BossKey => app.SessionIdentity.Room ?? "";

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS grudge_person (user_id text PRIMARY KEY, name text NOT NULL, is_muted boolean NOT NULL);
            CREATE TABLE IF NOT EXISTS grudge_form (
                boss text NOT NULL, no integer NOT NULL, plan jsonb NOT NULL, rounds integer NOT NULL DEFAULT 0, born_at timestamptz NOT NULL DEFAULT now(),
                beaten_at timestamptz, card_id text UNIQUE, PRIMARY KEY (boss, no));
            CREATE TABLE IF NOT EXISTS grudge_winner (boss text NOT NULL, no integer NOT NULL, user_id text NOT NULL, damage integer NOT NULL, PRIMARY KEY (boss, no, user_id));
            CREATE TABLE IF NOT EXISTS grudge_habit (boss text NOT NULL, user_id text NOT NULL, tally jsonb NOT NULL, last_at timestamptz NOT NULL, PRIMARY KEY (boss, user_id));
            CREATE TABLE IF NOT EXISTS grudge_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            ALTER TABLE grudge_person ADD COLUMN IF NOT EXISTS seen_at timestamptz NOT NULL DEFAULT now();
            ALTER TABLE grudge_form ADD COLUMN IF NOT EXISTS seen_at timestamptz NOT NULL DEFAULT now();
            ALTER TABLE grudge_winner DROP COLUMN IF EXISTS name;
            """);
    }

    private async Task<PersonRow?> FindPersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<PersonRow>("UPDATE grudge_person SET seen_at = now() WHERE user_id = @userId RETURNING name AS Name, is_muted AS IsMuted", new { userId });
    }

    /// <summary>Keeps what is given and leaves the rest as it was.</summary>
    /// <param name="name">Only one that has passed the check.</param>
    private async Task SavePersonAsync(string userId, string? name = null, bool? isMuted = null)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO grudge_person (user_id, name, is_muted) VALUES (@userId, COALESCE(@name::text, ''), COALESCE(@isMuted::boolean, false))
            ON CONFLICT (user_id) DO UPDATE SET name = COALESCE(@name::text, grudge_person.name), is_muted = COALESCE(@isMuted::boolean, grudge_person.is_muted)
            """, new { userId, name, isMuted });
    }

    /// <summary>The form that the boss has now. Other instances of the world's arena may have changed it.</summary>
    private async Task<(int No, Plan Plan, int Rounds)> CurrentFormAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO grudge_form (boss, no, plan) VALUES (@BossKey, 1, @plan::jsonb) ON CONFLICT (boss, no) DO UPDATE SET seen_at = now()", new { BossKey, plan = Plan.First.ToJson() });
        var row = await db.QueryFirstAsync<FormRow>("SELECT no AS No, plan::text AS Plan, rounds AS Rounds, beaten_at AS BeatenAt, card_id AS CardId FROM grudge_form WHERE boss = @BossKey ORDER BY no DESC LIMIT 1", new { BossKey });
        return (row.No, Plan.FromJson(row.Plan), row.Rounds);
    }

    /// <summary>Writes down a win and the form that comes after it. When two arenas beat the same form, the first one decides what comes next.</summary>
    /// <returns>The id of the win's card.</returns>
    private async Task<string> SaveWinAsync(int no, Plan next)
    {
        await using var db = await OpenAsync();
        await using var change = await db.BeginTransactionAsync();
        var card = await db.QueryFirstAsync<string>("""
            UPDATE grudge_form SET beaten_at = COALESCE(beaten_at, now()), rounds = rounds + 1, card_id = COALESCE(card_id, @id) WHERE boss = @BossKey AND no = @no RETURNING card_id
            """, new { BossKey, no, id = NewId() }, change);
        await db.ExecuteAsync("INSERT INTO grudge_form (boss, no, plan) VALUES (@BossKey, @next, @plan::jsonb) ON CONFLICT DO NOTHING", new { BossKey, next = no + 1, plan = next.ToJson() }, change);
        await change.CommitAsync();
        return card;
    }

    private async Task SaveWinnerAsync(int no, string userId, double damage)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO grudge_winner (boss, no, user_id, damage) VALUES (@BossKey, @no, @userId, @damage) ON CONFLICT DO NOTHING", new { BossKey, no, userId, damage = (int)damage });
    }

    /// <summary>Takes somebody off a win. The win itself stays.</summary>
    private async Task RemoveWinnerAsync(string card, string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM grudge_winner w USING grudge_form f WHERE f.card_id = @card AND w.boss = f.boss AND w.no = f.no AND w.user_id = @userId", new { card, userId });
    }

    private async Task SaveLossAsync(int no, Plan next)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("UPDATE grudge_form SET plan = @plan::jsonb, rounds = rounds + 1 WHERE boss = @BossKey AND no = @no AND beaten_at IS NULL", new { BossKey, no, plan = next.ToJson() });
    }

    private async Task<Tally?> FindTallyAsync(string userId)
    {
        await using var db = await OpenAsync();
        var json = await db.QueryFirstOrDefaultAsync<string>("SELECT tally::text FROM grudge_habit WHERE boss = @BossKey AND user_id = @userId", new { BossKey, userId });
        return json == null ? null : JsonSerializer.Deserialize<Tally>(json);
    }

    private async Task SaveTallyAsync(string userId, Tally tally)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO grudge_habit (boss, user_id, tally, last_at) VALUES (@BossKey, @userId, @json::jsonb, now())
            ON CONFLICT (boss, user_id) DO UPDATE SET tally = EXCLUDED.tally, last_at = now()
            """, new { BossKey, userId, json = JsonSerializer.Serialize(tally) });
    }

    private async Task<IReadOnlyList<Chapter>> StoryAsync()
    {
        await using var db = await OpenAsync();
        var forms = await db.QueryAsync<FormRow>("SELECT no AS No, plan::text AS Plan, rounds AS Rounds, beaten_at AS BeatenAt, card_id AS CardId FROM grudge_form WHERE boss = @BossKey ORDER BY no DESC LIMIT 60", new { BossKey });
        var winners = (await db.QueryAsync<WinnerRow>("""
            SELECT no AS No, w.user_id AS UserId, p.name AS Name FROM grudge_winner w LEFT JOIN grudge_person p ON p.user_id = w.user_id WHERE boss = @BossKey AND no > (SELECT max(no) - 60 FROM grudge_form WHERE boss = @BossKey) ORDER BY damage DESC
            """, new { BossKey })).ToLookup(w => w.No);
        return [.. forms.Select(f => new Chapter(f.No, Plan.FromJson(f.Plan), f.Rounds, f.BeatenAt, WinnersOf(winners[f.No])))];
    }

    private async Task<Card?> FindCardAsync(string id)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<CardRow>("UPDATE grudge_form SET seen_at = now() WHERE card_id = @id RETURNING boss AS Boss, no AS No, plan::text AS Plan, beaten_at AS BeatenAt", new { id });

        if (row == null)
        {
            return null;
        }

        var winners = await db.QueryAsync<WinnerRow>("SELECT no AS No, w.user_id AS UserId, p.name AS Name FROM grudge_winner w LEFT JOIN grudge_person p ON p.user_id = w.user_id WHERE boss = @Boss AND no = @No ORDER BY damage DESC", new { row.Boss, row.No });
        return new Card(id, row.No, Plan.FromJson(row.Plan), row.BeatenAt, WinnersOf(winners));
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstAsync<int>("""
            INSERT INTO grudge_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = grudge_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
        return Allowance.WhyNot(what, used);
    }

    /// <summary>Deletes what is kept about a person, except for what they have used today: deleting it would give them a new day.</summary>
    private async Task DeletePersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            DELETE FROM grudge_winner WHERE user_id = @userId;
            DELETE FROM grudge_habit WHERE user_id = @userId;
            DELETE FROM grudge_person WHERE user_id = @userId;
            """, new { userId });
    }

    /// <summary>Deletes what nobody has used for 90 days. The story of the world's boss stays, with nicknames for those who are gone.</summary>
    [Scheduled(Daily = "03:35", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM grudge_used WHERE day < current_date - 1;
            DELETE FROM grudge_person WHERE seen_at < now() - interval '90 days';
            DELETE FROM grudge_habit WHERE last_at < now() - interval '90 days';
            DELETE FROM grudge_form WHERE boss IN (SELECT boss FROM grudge_form WHERE boss <> '' GROUP BY boss HAVING max(seen_at) < now() - interval '90 days');
            DELETE FROM grudge_winner w WHERE NOT EXISTS (SELECT 1 FROM grudge_form f WHERE f.boss = w.boss AND f.no = w.no);
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }
}

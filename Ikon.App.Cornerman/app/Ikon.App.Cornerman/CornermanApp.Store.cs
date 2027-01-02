// What the app keeps:
//   cornerman_coach      what a person is called, the language they shout in and who is in the ring for them. Whose: that person's.
//   cornerman_fighter    a person's fighter with everything it remembers. Its id is in the link that others wrestle against. Whose: the coach's.
//   cornerman_used       how much a person has used today of what costs money. Whose: that person's.
//   cornerman_language   the words of a language that an AI wrote. Nobody's.
public partial class CornermanApp
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record CoachRow(string Name, string Language, bool IsMuted, string Kind);

    private sealed record FighterRow(string Id, string Kind, string Name, string Career)
    {
        public Fighter Read() => new(Id, Cast.Of(Kind).Kind, Name, JsonSerializer.Deserialize<Career>(Career, Json) ?? global::Career.New);
    }

    private const string FighterColumns = "id AS Id, kind AS Kind, name AS Name, career::text AS Career";

    /// <summary>How others have fared against a shared fighter.</summary>
    private sealed record Challenges(int Won, int Lost);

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
            CREATE TABLE IF NOT EXISTS cornerman_coach (user_id text PRIMARY KEY, name text NOT NULL, language text NOT NULL, is_muted boolean NOT NULL, kind text NOT NULL);
            CREATE TABLE IF NOT EXISTS cornerman_fighter (
                id text PRIMARY KEY, user_id text NOT NULL, kind text NOT NULL, name text NOT NULL, career jsonb NOT NULL,
                challenges_won integer NOT NULL DEFAULT 0, challenges_lost integer NOT NULL DEFAULT 0, UNIQUE (user_id, kind));
            ALTER TABLE cornerman_coach ADD COLUMN IF NOT EXISTS seen_at timestamptz NOT NULL DEFAULT now();
            ALTER TABLE cornerman_fighter ADD COLUMN IF NOT EXISTS seen_at timestamptz NOT NULL DEFAULT now();
            CREATE TABLE IF NOT EXISTS cornerman_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS cornerman_language (code text PRIMARY KEY, pack jsonb NOT NULL);
            ALTER TABLE cornerman_language ADD COLUMN IF NOT EXISTS is_checked boolean NOT NULL DEFAULT false;
            """);
    }

    private readonly Keeping _keeping = new();

    // When the database is slow, a page waits at most this long and then opens without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);

    private async Task<Coach> LoadCoachAsync(string userId)
    {
        try
        {
            var (row, fighters) = await ReadCoachAsync(userId).WaitAsync(LongestRead);
            var known = fighters.Select(f => f.Read()).ToDictionary(f => f.Kind);
            _coach.SetFor(userId, row == null ? Coach.New with { Kind = FirstKind(userId), Fighters = known } : new Coach(row.Name, row.Language, row.IsMuted, Cast.Of(row.Kind).Kind, known));
        }
        catch (Exception e)
        {
            // The bout begins with a fighter who has forgotten everything, which is better than no bout. What it does is added to the stored career all the same
            Log.Instance.Error($"The fighters of user {userId} could not be read, so they begin with new ones: {e}");
        }

        return _coach.ValueFor(userId);
    }

    private async Task<(CoachRow? Coach, IReadOnlyList<FighterRow> Fighters)> ReadCoachAsync(string userId)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<CoachRow>("UPDATE cornerman_coach SET seen_at = now() WHERE user_id = @userId RETURNING name AS Name, language AS Language, is_muted AS IsMuted, kind AS Kind", new { userId });
        var fighters = await db.QueryAsync<FighterRow>($"UPDATE cornerman_fighter SET seen_at = now() WHERE user_id = @userId RETURNING {FighterColumns}", new { userId });
        return (row, [.. fighters]);
    }

    /// <summary>Two friends who have never been here should not both bring the same creature.</summary>
    private static string FirstKind(string userId) => Cast.All[SHA256.HashData(Encoding.UTF8.GetBytes(userId))[0] % Cast.All.Count].Kind;

    /// <summary>Saves one thing that a person has changed about themselves. The rest of the row may be newer than what this instance knows.</summary>
    /// <param name="column">The column of cornerman_coach that holds it.</param>
    private async Task SaveCoachAsync(string userId, string column)
    {
        if (column is not ("name" or "language" or "is_muted" or "kind"))
        {
            throw new ArgumentOutOfRangeException(nameof(column), column, "No such column");
        }

        var coach = _coach.ValueFor(userId);
        await _keeping.KeepAsync(userId, DateTimeOffset.UtcNow, async () =>
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync($"""
                INSERT INTO cornerman_coach (user_id, name, language, is_muted, kind) VALUES (@userId, @Name, @Language, @IsMuted, @Kind)
                ON CONFLICT (user_id) DO UPDATE SET {column} = EXCLUDED.{column}
                """, new { userId, coach.Name, coach.Language, coach.IsMuted, coach.Kind });
            return coach;
        });
    }

    /// <summary>Adds a bout to a career as it is stored now.</summary>
    /// <returns>The fighter as it is stored, with the id that its link needs.</returns>
    private async Task<Fighter> SaveDeedsAsync(string userId, Fighter fighter, Deeds deeds)
    {
        await using var db = await OpenAsync();
        await using var change = await db.BeginTransactionAsync();
        await db.ExecuteAsync("INSERT INTO cornerman_fighter (id, user_id, kind, name, career) VALUES (@id, @userId, @Kind, @Name, @career::jsonb) ON CONFLICT (user_id, kind) DO NOTHING",
            new { id = NewId(), userId, fighter.Kind, fighter.Name, career = JsonSerializer.Serialize(Career.New, Json) }, change);
        var row = await db.QueryFirstAsync<FighterRow>($"SELECT {FighterColumns} FROM cornerman_fighter WHERE user_id = @userId AND kind = @Kind FOR UPDATE", new { userId, fighter.Kind }, change);
        var stored = row.Read();
        stored = stored with { Career = Careers.After(stored.Career, deeds) };
        await db.ExecuteAsync("UPDATE cornerman_fighter SET career = @career::jsonb, seen_at = now() WHERE id = @Id", new { stored.Id, career = JsonSerializer.Serialize(stored.Career, Json) }, change);
        await change.CommitAsync();
        return stored;
    }

    private async Task<Fighter> SaveNameAsync(string userId, string kind, string name)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstAsync<FighterRow>($"""
            INSERT INTO cornerman_fighter (id, user_id, kind, name, career) VALUES (@id, @userId, @kind, @name, @career::jsonb)
            ON CONFLICT (user_id, kind) DO UPDATE SET name = EXCLUDED.name RETURNING {FighterColumns}
            """, new { id = NewId(), userId, kind, name, career = JsonSerializer.Serialize(Career.New, Json) });
        return row.Read();
    }

    private async Task<Fighter?> LoadChallengerAsync(int client, string id)
    {
        try
        {
            await using var db = await OpenAsync();
            var row = await db.QueryFirstOrDefaultAsync<FighterRow>($"UPDATE cornerman_fighter SET seen_at = now() WHERE id = @id RETURNING {FighterColumns}", new { id });

            if (row != null)
            {
                return row.Read();
            }

            _problem.SetFor(client, "That fighter has left the ring. Here is somebody else.");
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Fighter {id} could not be read for a challenge: {e}");
            _problem.SetFor(client, "That fighter couldn't be loaded. Here is somebody else.");
        }

        return null;
    }

    private async Task CountChallengeAsync(string id, bool isWon)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync($"UPDATE cornerman_fighter SET {(isWon ? "challenges_won = challenges_won + 1" : "challenges_lost = challenges_lost + 1")} WHERE id = @id", new { id });
    }

    private async Task<Challenges> ChallengesAsync(string userId, string kind)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<Challenges>("SELECT challenges_won AS Won, challenges_lost AS Lost FROM cornerman_fighter WHERE user_id = @userId AND kind = @kind", new { userId, kind }) ?? new Challenges(0, 0);
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        try
        {
            var used = await CountAsync(userId, what).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used. The buttons and the ready lines go on
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e}");
            return "That doesn't work right now. Try again later. The buttons still work.";
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO cornerman_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = cornerman_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
    }

    /// <summary>"Delete my data". Only today's count stays, or deleting would lift the limit.</summary>
    private async Task DeletePersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM cornerman_fighter WHERE user_id = @userId; DELETE FROM cornerman_coach WHERE user_id = @userId;", new { userId });
    }

    /// <summary>Deletes what is kept about people who have not been here for 90 days, and the counts of past days. A fighter whose link is still used stays.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM cornerman_used WHERE day < current_date - 1;
            DELETE FROM cornerman_coach WHERE seen_at < now() - interval '90 days';
            DELETE FROM cornerman_fighter WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }

    private async Task<LanguagePack?> FindPackAsync(string code)
    {
        await using var db = await OpenAsync();
        var json = await db.QueryFirstOrDefaultAsync<string>("SELECT pack::text FROM cornerman_language WHERE code = @code AND is_checked", new { code });
        return json == null ? null : JsonSerializer.Deserialize<LanguagePack>(json, Json);
    }

    private async Task SavePackAsync(string code, LanguagePack pack)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO cornerman_language (code, pack, is_checked) VALUES (@code, @json::jsonb, true) ON CONFLICT (code) DO UPDATE SET pack = EXCLUDED.pack, is_checked = true WHERE NOT cornerman_language.is_checked", new { code, json = JsonSerializer.Serialize(pack, Json) });
    }
}

// What the app keeps:
//   airhands_piece  a finished piece: where its glass is and its finish, under the id in its link. Whose: the one who kept it.
//                   Its name was checked before it became part of the finish, so every name in this table may be shown.
//   airhands_used   how much of what costs money a person has used today. Whose: that person's.
public partial class AirhandsApp
{
    private sealed record PieceRow(string Id, byte[] Shape, string Finish);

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
            CREATE TABLE IF NOT EXISTS airhands_piece (
                id text PRIMARY KEY, user_id text NOT NULL, shape bytea NOT NULL, finish jsonb NOT NULL,
                at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
            CREATE INDEX IF NOT EXISTS airhands_piece_owner ON airhands_piece (user_id, at);
            CREATE TABLE IF NOT EXISTS airhands_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            """);
    }

    private static Piece? Read(PieceRow? row)
    {
        var shape = row == null ? null : Shape.FromBytes(row.Shape, row.Shape.Length / Shape.BytesPerGrain);
        return shape == null ? null : new Piece(row!.Id, shape, FinishRules.FromJson(row.Finish, shape.Grains));
    }

    /// <returns>False when the shelf is full.</returns>
    private async Task<bool> KeepPieceAsync(Piece piece, string userId, int most)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("""
            INSERT INTO airhands_piece (id, user_id, shape, finish)
            SELECT @Id, @userId, @shape, @finish::jsonb WHERE (SELECT count(*) FROM airhands_piece WHERE user_id = @userId) < @most
            """, new { piece.Id, userId, shape = piece.Shape.ToBytes(withHeat: false), finish = FinishRules.ToJson(piece.Finish), most }) > 0;
    }

    /// <summary>A person's pieces, the newest first. Looking at them counts as using them.</summary>
    private async Task<IReadOnlyList<Piece>> ShelfAsync(string userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<PieceRow>("""
            WITH seen AS (UPDATE airhands_piece SET seen_at = now() WHERE user_id = @userId RETURNING id, shape, finish, at)
            SELECT id AS Id, shape AS Shape, finish::text AS Finish FROM seen ORDER BY at DESC
            """, new { userId });
        return [.. rows.Select(Read).OfType<Piece>()];
    }

    private async Task<Piece?> FindPieceAsync(string id)
    {
        await using var db = await OpenAsync();
        return Read(await db.QueryFirstOrDefaultAsync<PieceRow>("UPDATE airhands_piece SET seen_at = now() WHERE id = @id RETURNING id AS Id, shape AS Shape, finish::text AS Finish", new { id }));
    }

    private async Task DeletePieceAsync(string userId, string id)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM airhands_piece WHERE id = @id AND user_id = @userId", new { id, userId });
    }

    /// <summary>How many of something a person has used today.</summary>
    private async Task<int> UsedAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<int>("SELECT used FROM airhands_used WHERE user_id = @userId AND day = @day AND what = @what", new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstAsync<int>("""
            INSERT INTO airhands_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = airhands_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
        return Allowance.WhyNot(what, used);
    }

    /// <summary>Deletes what is kept about a person, except for what they have used today: deleting it would give them a new day.</summary>
    private async Task DeletePersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM airhands_piece WHERE user_id = @userId", new { userId });
    }

    /// <summary>Deletes the pieces nobody has looked at for 90 days, and the counts of earlier days.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM airhands_used WHERE day < current_date - 1;
            DELETE FROM airhands_piece WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }
}

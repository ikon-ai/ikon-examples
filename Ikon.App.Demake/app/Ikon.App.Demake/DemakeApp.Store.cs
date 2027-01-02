using Ikon.App.Demake;
using Npgsql;

// What the app keeps:
//   demake_room   when a room was last opened, and how many answers its games got today. Whose: nobody's.
//   demake_score  the best scores of each game in a room. Whose: the player's.
//   demake_use    how many answers and name checks one person caused on a day. Whose: that person's.
//   A player's saved games are per-user state that the platform keeps (PersistentUserReactive).
public partial class DemakeApp
{
    // The table the platform keeps persistent state in. Saves live there, and so does what earlier versions of the app left.
    private const string StateTable = "ikon_reactive_storage";

    private readonly Dictionary<string, IReadOnlyList<Score>> _boards = [];

    // Scores that are on a board and whose row is not written yet. Under the lock on _boards.
    private readonly List<(string Cart, Score Score)> _unsaved = [];
    private readonly SemaphoreSlim _savingScores = new(1, 1);
    private DateOnly _roomUsedOn;

    private string Room => app.SessionIdentity.Room ?? "";

    private async Task<DbConnection> OpenDatabaseAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task OpenAsync()
    {
        await using var db = await OpenDatabaseAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS demake_room (room text PRIMARY KEY, used timestamptz NOT NULL DEFAULT now(), day date NOT NULL DEFAULT current_date, asks int NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS demake_score (id bigserial PRIMARY KEY, room text NOT NULL, cart text NOT NULL, user_id text NOT NULL, name text NOT NULL, score int NOT NULL, at timestamptz NOT NULL DEFAULT now());
            CREATE INDEX IF NOT EXISTS demake_score_room ON demake_score (room, cart);
            CREATE INDEX IF NOT EXISTS demake_score_user ON demake_score (user_id);
            CREATE TABLE IF NOT EXISTS demake_use (user_id text NOT NULL, day date NOT NULL, kind text NOT NULL, count int NOT NULL, PRIMARY KEY (user_id, day, kind));
            """);
        await LoadScoresAsync(db);

        // Only now, because a signal that may have been missed is answered by reading the tables
        SomebodyForgotten.Subscribe(somebody =>
            {
                // This room took them out before it told the others, and its game has started again since
                if (somebody.By != _here)
                {
                    ForgetHereAsync(somebody.UserId).ObserveInBackground(ScoresNotRead);
                }
            }, onMissed: () => ReloadScoresAsync().ObserveInBackground(ScoresNotRead));
    }

    private async Task ReloadScoresAsync()
    {
        await using var db = await OpenDatabaseAsync();
        await LoadScoresAsync(db);
    }

    // The room goes on with the scores it has, which the next start reads again
    private void ScoresNotRead(Exception e) => Log.Instance.Warning($"Room {Faults.Short(Room)} could not bring its scores up to date: {Faults.Kind(e)}");

    private async Task LoadScoresAsync(DbConnection db)
    {
        // Not while a score is being written or a person's scores are being deleted, or the rows would be half of either
        await _savingScores.WaitAsync();

        try
        {
            var rows = await db.QueryAsync<(string Cart, string UserId, string Name, int Points)>(
                "SELECT cart, user_id, name, score FROM demake_score WHERE room = @Room ORDER BY score DESC, at, id", new { Room });

            lock (_boards)
            {
                var boards = ScoreBoard.Boards(rows.Select(r => (r.Cart, new Score(r.UserId, r.Name, r.Points))), _unsaved);
                _boards.Clear();

                foreach (var (cart, board) in boards)
                {
                    _boards[cart] = board;
                }
            }
        }
        finally
        {
            _savingScores.Release();
        }

        _catalogue = BuildCatalogue();
    }

    private IReadOnlyList<Score> Board(string cartId)
    {
        lock (_boards)
        {
            return _boards.GetValueOrDefault(cartId, []);
        }
    }

    /// <summary>Remembers that the room is in use, so that what it keeps is not deleted. Once a day is enough.</summary>
    private async Task TouchRoomAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (_roomUsedOn == today)
        {
            return;
        }

        _roomUsedOn = today;
        await using var db = await OpenDatabaseAsync();
        await db.ExecuteAsync("INSERT INTO demake_room (room) VALUES (@Room) ON CONFLICT (room) DO UPDATE SET used = now()", new { Room });
    }

    /// <summary>A game calls this from inside a frame, so the board changes at once and the row is written afterwards.</summary>
    private void PostScore(int pad, int points)
    {
        var (cartId, added) = (_cartId.Value, new Score(PlayerKey(pad), PlayerName(pad), points));

        lock (_boards)
        {
            var board = ScoreBoard.With(_boards.GetValueOrDefault(cartId, []), added);

            if (!board.Contains(added))
            {
                return;
            }

            _boards[cartId] = board;
            _unsaved.Add((cartId, added));
        }

        SaveScoreAsync(cartId, added).ObserveInBackground(e => Log.Instance.Warning($"A score of {cartId} was not saved and is gone when room {Faults.Short(Room)} restarts: {Faults.Kind(e)}"));
    }

    private async Task SaveScoreAsync(string cart, Score added)
    {
        // One at a time, and never while a person's scores are being deleted here
        await _savingScores.WaitAsync();

        try
        {
            // Its player may have deleted their data while this waited
            if (!Board(cart).Contains(added))
            {
                return;
            }

            await using var db = await OpenDatabaseAsync();
            await db.ExecuteAsync("""
                INSERT INTO demake_score (room, cart, user_id, name, score) VALUES (@Room, @cart, @UserId, @Name, @Points);
                DELETE FROM demake_score WHERE room = @Room AND cart = @cart AND id NOT IN (SELECT id FROM demake_score WHERE room = @Room AND cart = @cart ORDER BY score DESC, at, id LIMIT @Kept);
                """, new { Room, cart, added.UserId, added.Name, added.Points, ScoreBoard.Kept });
        }
        finally
        {
            lock (_boards)
            {
                _unsaved.Remove((cart, added));
            }

            _savingScores.Release();
        }
    }

    /// <summary>Counts one thing a person caused today, in the same statement that reads the count.</summary>
    /// <returns>How many it is with this one.</returns>
    private async Task<int> CountUseAsync(string userId, string kind)
    {
        await using var db = await OpenDatabaseAsync();
        return await db.ExecuteScalarAsync<int>(
            "INSERT INTO demake_use (user_id, day, kind, count) VALUES (@userId, current_date, @kind, 1) ON CONFLICT (user_id, day, kind) DO UPDATE SET count = demake_use.count + 1 RETURNING count",
            new { userId, kind });
    }

    /// <summary>Counts one answer for the person who plays and for the room, and says whether the game gets it.</summary>
    private async Task<bool> CountAskAsync(string userId)
    {
        await using var db = await OpenDatabaseAsync();
        var (person, room) = await db.QuerySingleAsync<(int Person, int Room)>("""
            WITH person AS (
                INSERT INTO demake_use (user_id, day, kind, count) VALUES (@userId, current_date, 'ask', 1)
                ON CONFLICT (user_id, day, kind) DO UPDATE SET count = demake_use.count + 1 RETURNING count),
            room AS (
                INSERT INTO demake_room (room, asks) VALUES (@Room, 1)
                ON CONFLICT (room) DO UPDATE SET asks = CASE WHEN demake_room.day = current_date THEN demake_room.asks + 1 ELSE 1 END, day = current_date RETURNING asks)
            SELECT (SELECT count FROM person), (SELECT asks FROM room)
            """, new { userId, Room });

        return Limits.MayAsk(person, room);
    }

    /// <summary>Deletes what rooms kept that nobody has opened for a long time, saves nobody has written for as long, and old counts.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenDatabaseAsync();
        var scores = await db.ExecuteAsync("""
            DELETE FROM demake_score WHERE room IN (SELECT room FROM demake_room WHERE used < now() - make_interval(days => @KeepDays));
            DELETE FROM demake_score s WHERE NOT EXISTS (SELECT 1 FROM demake_room r WHERE r.room = s.room) AND s.at < now() - make_interval(days => @KeepDays);
            DELETE FROM demake_room WHERE used < now() - make_interval(days => @KeepDays);
            """, new { Limits.KeepDays });

        // Yesterday's counts stay for a day that has not ended everywhere
        await db.ExecuteAsync("DELETE FROM demake_use WHERE day < current_date - 1");
        var state = 0;

        try
        {
            // Only what belongs to one room or one person: saves, and the scores and games that older versions kept there
            state = await db.ExecuteAsync(
                $"DELETE FROM {StateTable} WHERE updated_at < now() - make_interval(days => @KeepDays) AND (scope_key LIKE '%:session:%' OR scope_key LIKE '%:user:%')",
                new { Limits.KeepDays });
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            // Nothing was ever saved there, so there is nothing to delete
        }

        if (scores > 0 || state > 0)
        {
            Log.Instance.Info($"Deleted {scores} rows of rooms unused for {Limits.KeepDays} days and {state} saved values untouched for as long");
        }
    }
}

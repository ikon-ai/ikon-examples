/// <summary>
/// The one thing Gridlock keeps: gridlock_used, the seconds of AI switched on today, a row for each person and
/// one, with an empty name, for the whole city.
/// </summary>
public partial class GridlockApp
{
    private bool _hasTable;

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();

        if (!_hasTable)
        {
            await connection.ExecuteAsync("CREATE TABLE IF NOT EXISTS gridlock_used (who text NOT NULL, day date NOT NULL, seconds integer NOT NULL, PRIMARY KEY (who, day))");
            _hasTable = true;
        }

        return connection;
    }

    /// <summary>Adds seconds of AI to today's count of a person and of the city, in one statement.</summary>
    /// <returns>What both have used today, these seconds included.</returns>
    private async Task<(int Person, int City)> UseAsync(string userId, int seconds)
    {
        await using var db = await OpenAsync();
        var rows = (await db.QueryAsync<(string Who, int Seconds)>("""
            INSERT INTO gridlock_used (who, day, seconds) VALUES (@userId, @day, @seconds), ('', @day, @seconds)
            ON CONFLICT (who, day) DO UPDATE SET seconds = gridlock_used.seconds + excluded.seconds
            RETURNING who, seconds
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), seconds })).ToList();
        return (rows.Single(row => row.Who == userId).Seconds, rows.Single(row => row.Who.Length == 0).Seconds);
    }

    /// <summary>Deletes the counts of days gone by.</summary>
    [Scheduled(Daily = "03:55", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM gridlock_used WHERE day < current_date - 1");
    }
}

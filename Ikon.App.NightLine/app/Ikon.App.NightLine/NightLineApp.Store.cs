// What the app keeps:
//   nightline_used   how much a person has used today of what costs money: numbers only. Whose: that person's. A day's rows are deleted two nights later.
// Nothing that anybody said or typed is kept: the paper is in memory, and a caller's line stays on it for ten minutes at most. No sound is kept but the host's ready lines.
public partial class NightLineApp
{
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>Makes the table, and tries again for a while when the database does not answer.</summary>
    private async Task PrepareTablesAsync()
    {
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                await using var db = await OpenAsync();
                await db.ExecuteAsync("CREATE TABLE IF NOT EXISTS nightline_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what))");
                return;
            }
            catch (Exception e) when (attempt < 6)
            {
                // Until the table is there, every count fails, and nobody gets what costs money
                Log.Instance.Warning($"Attempt {attempt} to prepare the table failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 5), app.StoppingToken);
            }
        }
    }

    /// <summary>Counts one more of what costs money, in one statement whose result decides.</summary>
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
            // When the count can't be saved, the paid service isn't used. The music and the ready lines go on
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO nightline_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = nightline_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    /// <summary>Deletes the counts from before yesterday.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("DELETE FROM nightline_used WHERE day < current_date - 1");

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old counts");
        }
    }
}

using Npgsql;

public partial class Validation
{
    // Every validation run opens fresh ?id= instances and signs in new test users, and the platform keeps each one's
    // persistent state for good, so their rows would pile up. No check reads a row that its own run did not write or
    // rewrite, so a row untouched for two weeks belongs to an instance or user no run will come back to.
    private const string StatePruneSchedule = "15 3 * * *";
    private const int StateRowRetentionDays = 14;

    // The table the platform's Postgres state backend keeps PersistentReactive rows in
    private const string StateTable = "ikon_reactive_storage";

    [Cron(StatePruneSchedule, Name = "validation.prune-state")]
    internal async Task PruneStateRowsAsync(CancellationToken ct = default)
    {
        if (!DatabaseAvailable)
        {
            return;
        }

        try
        {
            await using var connection = new NpgsqlConnection(app.Databases.First(d => d.Name == DatabaseName).ConnectionString);
            await connection.OpenAsync(ct);

            // Only instance and user scopes: the app-wide rows are few and are not rewritten on every run
            await using var command = new NpgsqlCommand(
                $"DELETE FROM {StateTable} WHERE updated_at < now() - make_interval(days => @days) AND (scope_key LIKE '%:session:%' OR scope_key LIKE '%:user:%')",
                connection);
            command.Parameters.AddWithValue("days", StateRowRetentionDays);
            var deleted = await command.ExecuteNonQueryAsync(ct);

            if (deleted > 0)
            {
                Log.Instance.Info($"Validation pruned {deleted} state rows untouched for {StateRowRetentionDays} days from {DatabaseName}");
            }
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            // A database that has never held persistent state has no table, and nothing to prune
        }
        catch (Exception ex)
        {
            Log.Instance.Warning(ex, $"Validation could not prune state rows in {DatabaseName}; the next run tries again");
        }
    }
}

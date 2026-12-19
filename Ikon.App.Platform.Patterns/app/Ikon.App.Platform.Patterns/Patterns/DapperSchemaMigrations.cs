namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: dapper-schema-migrations — see docs/patterns/dapper-schema-migrations.md.
// `app` is the App's primary-constructor handle. The migrations run against a database at startup and
// draw nothing, so the gallery shows the pattern's note.
internal sealed class DapperSchemaMigrations(IAppBase app) : IPatternDemo
{
    public string Slug => "dapper-schema-migrations";
    public string Title => "Schema migrations for Dapper apps";
    public string Category => "Data";

    public void RenderDemo(IView view) => PatternDemoNote.RenderInfo(view, Title,
        "Numbered migrations that app.MigrateDatabaseAsync runs once per database at startup, each in its own transaction, " +
        "so an app on Dapper can rename, split and refill columns. There is nothing to show here, because the migrations run when the app starts.");

    #region example:pattern-dapper-schema-migrations
    // Add a migration at the end with the next number, and never edit one a database has applied:
    // that database would never run the edit.
    private static readonly DatabaseMigration[] Migrations =
    [
        // An app that already made its tables with startup DDL keeps IF NOT EXISTS in its first
        // migration, so migration 1 also succeeds on a database that already has the tables.
        new(1, "create chores", """
            CREATE TABLE IF NOT EXISTS chores (
                id bigserial PRIMARY KEY,
                title text NOT NULL)
            """),

        // Several statements run in one transaction: all of them apply, or none.
        new(2, "add due date and done", """
            ALTER TABLE chores ADD COLUMN due date;
            ALTER TABLE chores ADD COLUMN done boolean NOT NULL DEFAULT false
            """),

        // A change that needs C# code. Pass the transaction you are given to every query.
        new(3, "add slugs", async (connection, transaction, ct) =>
        {
            await connection.ExecuteAsync(new CommandDefinition("ALTER TABLE chores ADD COLUMN slug text", transaction: transaction, cancellationToken: ct));

            var rows = (await connection.QueryAsync<(long Id, string Title)>(
                new CommandDefinition("SELECT id, title FROM chores", transaction: transaction, cancellationToken: ct))).AsList();

            // One statement for every row, from two arrays
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE chores SET slug = s.slug
                FROM unnest(@ids, @slugs) AS s(id, slug)
                WHERE chores.id = s.id
                """,
                new { ids = rows.Select(row => row.Id).ToArray(), slugs = rows.Select(row => ToSlug(row.Title)).ToArray() },
                transaction, cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition("ALTER TABLE chores ALTER COLUMN slug SET NOT NULL", transaction: transaction, cancellationToken: ct));
        }),
    ];

    // Call from app.OnStarting, before anything reads the tables. A migration that fails throws here,
    // so the start fails with its number and the database's error, and the next start tries it again.
    // A stop cancels a migration that is still running, which rolls it back.
    private Task MigrateAsync() => app.MigrateDatabaseAsync(Migrations, cancellationToken: app.StoppingToken);

    private static string ToSlug(string title) =>
        Regex.Replace(title.Trim().ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
    #endregion
}

using System.Data.Common;
using System.Text.Json;
using Dapper;

namespace Ikon.App.Platform.Patterns.Patterns;

// An app has no namespace, so its Cells names the class; inside Ikon.App.* it would name the namespace
using Cells = Ikon.App.Cells.Cells;

// Pattern: undo-from-recorded-changes — see docs/patterns/undo-from-recorded-changes.md.
// The doc quotes the example region below, which uses the revision cell of database-list-live-refresh.
// A running gallery creates the tables at start and loads the notes. The render smoke test never
// starts the app and draws the empty list.
internal sealed class UndoFromRecordedChanges(IApp<SessionIdentity, ClientParameters> app) : IPatternDemo
{
    public string Slug => "undo-from-recorded-changes";
    public string Title => "Undo from recorded changes";
    public string Category => "Data";
    public void RenderDemo(IView view) => Render((UIView)view);

    public static UndoFromRecordedChanges Started(IApp<SessionIdentity, ClientParameters> app)
    {
        var demo = new UndoFromRecordedChanges(app);
        app.OnStarting(demo.StartAsync);
        return demo;
    }

    private async Task StartAsync()
    {
        if (SnapshotCapture.IsCaptureProcess)
        {
            return;
        }

        try
        {
            await using (var db = await app.DatabaseAsync())
            {
                await db.OpenAsync();
                await db.ExecuteAsync(Tables);
            }

            _reload = new ReactiveEffect(async cancellationToken =>
            {
                await using var db = await app.DatabaseAsync();
                await db.OpenAsync(cancellationToken);
                var rows = await db.QueryAsync<Note>("SELECT id AS Id, text AS Text, tags AS Tags FROM notes ORDER BY id");
                cancellationToken.ThrowIfCancellationRequested();
                _notes.ReplaceAll(rows);
            }, NotesRevision().Revision);
        }
        catch (Exception ex)
        {
            // The empty list still draws; only tagging needs the tables
            Log.Instance.Warning($"Creating the undo-from-recorded-changes demo's tables failed, so its list stays empty: {ex.Message}");
        }
    }

    private ReactiveEffect? _reload;

    private readonly ReactiveList<Note> _notes = new();

    // The change this client can undo, as the toast's Undo button names it
    private readonly ClientReactive<long?> _lastChange = new((long?)null);


    #region example:pattern-undo-from-recorded-changes
    // The revision every instance reloads the notes on (database-list-live-refresh)
    private static IListRevisionCell NotesRevision() =>
        Cells.Instance.Connect<IListRevisionCell>(new ListRevisionCell.SessionIdentity("undo-notes"));

    // The changes table beside the table it records: who changed which note, when, as part of which
    // AI turn, and the row before and after as JSON. A null before is an insert, a null after a delete
    private const string Tables = """
        CREATE TABLE IF NOT EXISTS notes (
          id bigserial PRIMARY KEY,
          text text NOT NULL,
          tags text[] NOT NULL DEFAULT '{}');
        CREATE TABLE IF NOT EXISTS note_changes (
          id bigserial PRIMARY KEY,
          user_id text NOT NULL,
          note_id bigint NOT NULL,
          what text NOT NULL,
          batch_id text,
          before jsonb,
          after jsonb,
          undone boolean NOT NULL DEFAULT false,
          at timestamptz NOT NULL DEFAULT now());
        """;

    public sealed record Note(long Id, string Text, string[] Tags);

    public sealed record NoteChange(string UserId, long NoteId, string What, string? Before, string? After, bool Undone);

    private static bool Same(Note? a, Note? b) =>
        a == null || b == null ? a == b : a.Text == b.Text && a.Tags.SequenceEqual(b.Tags);

    // Every change to a note goes through here, inside the caller's transaction: an insert (no noteId),
    // an update, or a delete (the change returns null). It writes the row and records it as it was
    // before and after. It returns the change's id, null when nothing would change (a tag that is
    // already there adds nothing, so there is nothing to undo), and the note's id. An AI turn passes one
    // batchId to every change it makes, so one Undo can take the whole turn back
    private static async Task<(long? ChangeId, long NoteId)> ChangeNoteAsync(DbConnection db, DbTransaction tx, string userId,
        long? noteId, string what, Func<Note?, Note?> change, string? batchId = null)
    {
        var before = noteId == null ? null : await db.QuerySingleOrDefaultAsync<Note>(
            "SELECT id AS Id, text AS Text, tags AS Tags FROM notes WHERE id = @noteId FOR UPDATE", new { noteId }, tx);
        var after = change(before);

        if (Same(before, after))
        {
            return (null, noteId ?? 0);
        }

        if (after == null)
        {
            await db.ExecuteAsync("DELETE FROM notes WHERE id = @Id", before, tx);
        }
        else if (before == null)
        {
            // An Undo of a delete puts the note back under its old id
            var id = await db.ExecuteScalarAsync<long>(noteId == null
                ? "INSERT INTO notes (text, tags) VALUES (@Text, @Tags) RETURNING id"
                : "INSERT INTO notes (id, text, tags) VALUES (@Id, @Text, @Tags) RETURNING id", after with { Id = noteId ?? 0 }, tx);
            after = after with { Id = id };
        }
        else
        {
            await db.ExecuteAsync("UPDATE notes SET text = @Text, tags = @Tags WHERE id = @Id", after with { Id = before.Id }, tx);
        }

        var recordedId = after?.Id ?? before!.Id;
        var changeId = await db.ExecuteScalarAsync<long>("""
            INSERT INTO note_changes (user_id, note_id, what, batch_id, before, after)
            VALUES (@userId, @recordedId, @what, @batchId, @before::jsonb, @after::jsonb) RETURNING id
            """, new { userId, recordedId, what, batchId,
                before = before == null ? null : JsonSerializer.Serialize(before),
                after = after == null ? null : JsonSerializer.Serialize(after) }, tx);
        return (changeId, recordedId);
    }

    // One transaction per action, and a bump so every instance reloads
    private async Task<T> InTransactionAsync<T>(Func<DbConnection, DbTransaction, Task<T>> work)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        var result = await work(db, tx);
        await tx.CommitAsync();
        await NotesRevision().BumpAsync();
        return result;
    }

    // Actions written once: each says what the note becomes, never how to take it back
    private Task<(long? ChangeId, long NoteId)> AddNoteAsync(string text, string userId) =>
        InTransactionAsync((db, tx) => ChangeNoteAsync(db, tx, userId, null, "Added a note", _ => new Note(0, text, [])));

    private Task<(long? ChangeId, long NoteId)> AddTagAsync(long noteId, string tag, string userId) =>
        InTransactionAsync((db, tx) => ChangeNoteAsync(db, tx, userId, noteId, $"Tagged {tag}",
            note => note == null ? throw new UserException("That note no longer exists")
                : note.Tags.Contains(tag) ? note : note with { Tags = [.. note.Tags, tag] }));

    private Task<(long? ChangeId, long NoteId)> DeleteNoteAsync(long noteId, string userId) =>
        InTransactionAsync((db, tx) => ChangeNoteAsync(db, tx, userId, noteId, "Deleted a note", _ => null));

    // Why this person may not undo the change, or null when they may. The Undo button shows it, and
    // the undo refuses with it. A row that changed since would lose that later change if the old row
    // were put back
    private static string? WhyNotUndo(NoteChange change, Note? current, string userId) =>
        change.UserId != userId ? "Only the person who made a change can undo it"
        : change.Undone ? "Already undone"
        : !Same(current, change.After == null ? null : JsonSerializer.Deserialize<Note>(change.After)) ? "The note has changed since"
        : null;

    // Undo puts the recorded "before" back through the same write path, so it is a change of its own:
    // the id it returns is what a Redo undoes. Undoing an insert deletes; undoing a delete inserts
    private static async Task<(string Said, long? ChangeId)> UndoChangeAsync(DbConnection db, DbTransaction tx, long changeId, string userId)
    {
        var change = await db.QuerySingleOrDefaultAsync<NoteChange>("""
            SELECT user_id AS UserId, note_id AS NoteId, what AS What, before::text AS Before, after::text AS After, undone AS Undone
            FROM note_changes WHERE id = @changeId FOR UPDATE
            """, new { changeId }, tx)
            ?? throw new UserException("Nothing to undo");
        var before = change.Before == null ? null : JsonSerializer.Deserialize<Note>(change.Before);
        var (undoId, _) = await ChangeNoteAsync(db, tx, userId, change.NoteId, $"Undid: {change.What}",
            current => WhyNotUndo(change, current, userId) is { } why ? throw new UserException(why) : before);
        await db.ExecuteAsync("UPDATE note_changes SET undone = true WHERE id = @changeId", new { changeId }, tx);
        return ($"Undid: {change.What}", undoId);
    }

    // The Undo button of one change
    private Task<(string Said, long? ChangeId)> UndoAsync(long changeId, string userId) =>
        InTransactionAsync((db, tx) => UndoChangeAsync(db, tx, changeId, userId));

    // The Undo of a whole AI turn: every change of its batch, newest first, in one transaction, so a
    // refusal of any one takes back none. The batch's changes are locked first, so a single Undo of one
    // of them waits rather than deadlocks
    private Task<int> UndoBatchAsync(string batchId, string userId) =>
        InTransactionAsync(async (db, tx) =>
        {
            var ids = await db.QueryAsync<long>(
                "SELECT id FROM note_changes WHERE batch_id = @batchId AND NOT undone ORDER BY id DESC FOR UPDATE", new { batchId }, tx);

            foreach (var id in ids)
            {
                await UndoChangeAsync(db, tx, id, userId);
            }

            return ids.Count();
        });
    #endregion

    // Keeps the batch undo referenced, as an AI helper's Undo button calls it
    internal Task<int> UndoTurnFor(string batchId, string userId) => UndoBatchAsync(batchId, userId);

    // Keep the note actions referenced, as a notes screen's Add and Delete buttons call them
    internal Task AddFor(string text, string userId) => AddNoteAsync(text, userId);

    internal Task DeleteFor(long noteId, string userId) => DeleteNoteAsync(noteId, userId);

    private void Render(UIView view)
    {
        var userId = app.CurrentClientContext?.UserId ?? "";

        view.Column([Card.Default, "p-5 gap-3 w-full max-w-md"], content: col =>
        {
            col.Text([Text.H3], "Notes");

            if (_notes.Count == 0)
            {
                col.EmptyState(title: "No notes yet", description: "Notes added to the notes table show here.");
                return;
            }

            foreach (var note in _notes)
            {
                col.Row(["items-center justify-between gap-3 flex-wrap"], key: note.Id.ToString(), content: row =>
                {
                    row.Text([Text.Body], $"{note.Text} {string.Join(" ", note.Tags.Select(tag => "#" + tag))}");
                    row.Button([Button.OutlineSm], "Tag urgent", onClick: async () => _lastChange.Value = (await AddTagAsync(note.Id, "urgent", userId)).ChangeId);
                });
            }

            if (_lastChange.Value is { } last)
            {
                col.Button([Button.GhostSm], "Undo", onClick: async () =>
                {
                    _lastChange.Value = (await UndoAsync(last, userId)).ChangeId;
                });
            }
        });
    }
}

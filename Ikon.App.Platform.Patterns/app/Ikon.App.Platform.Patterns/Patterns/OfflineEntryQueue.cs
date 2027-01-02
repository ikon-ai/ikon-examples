using Dapper;

namespace Ikon.App.Platform.Patterns.Patterns;

#region example:pattern-offline-entry-queue-extension
// What the browser sends, and the app's answer to it: Refusals is empty once the entry is stored. Field is
// "gate" or "text", the field the component shows the reason under
public sealed record QueuedEntry(string Id, DateTime WrittenAt, string Gate, string Text);
public sealed record EntryRefusal(string Field, string Reason);
public sealed record EntryReceipt(string Id, IReadOnlyList<EntryRefusal> Refusals);

public static class EntryQueueExtensions
{
    public static void EntryQueue(this UIView view, string userId, IReadOnlyList<string> gates,
        IReadOnlyList<EntryReceipt> receipts, Func<QueuedEntry, Task> onSend, string[]? style = null)
    {
        view.AddNode("custom.entry-queue", new Dictionary<string, object?>
        {
            ["userId"] = userId,
            ["gates"] = gates,
            ["receipts"] = receipts,
            // Unattended, because the component sends an entry again by itself until it is answered
            ["onSendId"] = view.CreateAction<QueuedEntry>(args => onSend(args.Value), unattended: true),
        }, style: style, key: userId);
    }
}
#endregion

// Pattern: offline-entry-queue — see docs/patterns/offline-entry-queue.md.
// The demo shows its note: the custom.entry-queue node needs a React component this gallery's
// frontend does not register.
internal sealed class OfflineEntryQueue(IAppBase app) : IPatternDemo
{
    public string Slug => "offline-entry-queue";
    public string Title => "Entries written without a connection";
    public string Category => "Forms & input";
    public void RenderDemo(IView view) => PatternDemoNote.RenderInfo(view, Title,
        "Notes written while the connection is down are kept in the browser, sent in order when it is back, stored once each, and shown as waiting, sent or refused. See docs/patterns/offline-entry-queue.md.");

    #region example:pattern-offline-entry-queue
    private sealed record GateNote(string Gate, string Text, DateTime WrittenAt);

    // The page gets the whole list while it is connected. An older entry can name a gate no longer on it
    private static readonly string[] Gates = ["Gate 1", "Gate 2", "Gate 3"];

    // The answers to what this page has sent. A page opened later starts with none, and gets an answer
    // for each entry its browser sends again
    private readonly ClientReactive<EntryReceipt[]> _receipts = new([]);
    private readonly ClientReactive<GateNote[]> _notes = new([]);

    // Run once from app.OnStarting. The user id is part of the key, so the id one person's browser sends
    // can never stand in the way of another person's entry
    private async Task CreateTableAsync()
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS gate_notes (
                user_id text NOT NULL,
                entry_id text NOT NULL,
                gate text NOT NULL,
                body text NOT NULL,
                written_at timestamptz NOT NULL,
                PRIMARY KEY (user_id, entry_id))
            """);
    }

    // Empty when the note can be stored, else what the person reads under each field. Check here too whether
    // the person may still write: the entry can arrive days after it was written
    private static List<EntryRefusal> WhyNotAddNote(QueuedEntry entry)
    {
        var refusals = new List<EntryRefusal>();

        if (!Gates.Contains(entry.Gate))
        {
            refusals.Add(new EntryRefusal("gate", "this gate is no longer on the list"));
        }

        if (string.IsNullOrWhiteSpace(entry.Text))
        {
            refusals.Add(new EntryRefusal("text", "the note is empty"));
        }
        else if (entry.Text.Length > 500)
        {
            refusals.Add(new EntryRefusal("text", "the note is longer than 500 characters"));
        }

        return refusals;
    }

    private async Task AddNoteAsync(string userId, QueuedEntry entry)
    {
        var refusals = WhyNotAddNote(entry);

        if (refusals.Count == 0)
        {
            // The device's clock may be wrong, but nothing was written later than now
            var writtenAt = entry.WrittenAt < DateTime.UtcNow ? entry.WrittenAt : DateTime.UtcNow;

            await using var db = await app.DatabaseAsync();
            await db.OpenAsync();

            // An entry whose answer was lost with the connection arrives again under the same id
            await db.ExecuteAsync("""
                INSERT INTO gate_notes (user_id, entry_id, gate, body, written_at)
                VALUES (@userId, @Id, @Gate, @Text, @writtenAt)
                ON CONFLICT (user_id, entry_id) DO NOTHING
                """, new { userId, entry.Id, entry.Gate, entry.Text, writtenAt });
        }

        // Answered only once the row is stored. When the insert throws there is no answer, and the browser
        // sends the entry again
        _receipts.Update(receipts => [.. receipts.TakeLast(19), new EntryReceipt(entry.Id, refusals)]);
        await LoadNotesAsync(userId);
    }

    // Also called from app.OnClientJoined
    private async Task LoadNotesAsync(string userId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        _notes.Value = (await db.QueryAsync<GateNote>("""
            SELECT gate AS Gate, body AS Text, written_at AS WrittenAt FROM gate_notes
            WHERE user_id = @userId ORDER BY written_at DESC LIMIT 50
            """, new { userId })).ToArray();
    }

    private void RenderNotes(UIView view)
    {
        var userId = ReactiveScope.UserId;

        view.Column([Card.Default, "p-5 gap-3 w-full max-w-md"], content: view =>
        {
            view.EntryQueue(userId, Gates, _receipts.Value, entry => AddNoteAsync(userId, entry), style: ["w-full"]);

            foreach (var note in _notes.Value)
            {
                view.Text([Text.Body], $"{note.Gate}: {note.Text}");
                view.Text([Text.Caption], view.ViewerTime(note.WrittenAt));
            }
        });
    }
    #endregion
}

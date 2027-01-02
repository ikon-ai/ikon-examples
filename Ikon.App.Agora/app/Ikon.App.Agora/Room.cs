// What the room keeps: one ordered log of what was said and done. Every reader (the pace, the floor,
// the work) reads it and acts only on what is in it.

public enum LineKind
{
    Person,
    Agent,
    Work,
}

/// <param name="ReplyState">The one word under a person's message that says it was taken in. Stored as "receipt".</param>
/// <param name="UserId">Whose message it is; null for the AI's lines.</param>
/// <param name="About">For the AI's lines: the person it answered, or the person who asked for the thing the line is about. When they delete their data, the line is deleted too.</param>
/// <param name="Checked">It passed the check before it was shown. Lines kept from before the check existed lack it and are not shown.</param>
/// <param name="Began">When the person sent it, or when the AI began the turn or the work it comes from: before its check, which takes a while. A deletion takes every line that began before it. Null for the app's own lines and lines from before this was kept.</param>
public sealed record RoomLine(
    string Id,
    long Seq,
    LineKind Kind,
    string Who,
    string Text,
    DateTimeOffset At,
    [property: JsonPropertyName("receipt")] ReplyState? ReplyState = null,
    MessageKind? Understood = null,
    string? Why = null,
    bool? ForWork = null,
    IReadOnlyList<string>? Files = null,
    IReadOnlyList<string>? Links = null,
    string? UserId = null,
    string? About = null,
    bool Checked = false,
    DateTimeOffset? Began = null)
{
    /// <summary>The time a deletion compares with its own.</summary>
    [JsonIgnore]
    public DateTimeOffset Since => Began ?? At;
}

/// <summary>A message between sending and the end of its check. Only its writer sees it, and it is never saved.</summary>
/// <param name="Held">Why the others don't get it, once the check said no or could not run; null while it is checked.</param>
public sealed record Waiting(string Id, string UserId, string Text, IReadOnlyList<string>? Files, DateTimeOffset At, string? Held = null);

/// <param name="lines">The list to keep the lines in; the app passes one that browsers cannot subscribe to.</param>
public sealed class RoomLog(TimeProvider time, ReactiveList<RoomLine>? lines = null)
{
    private readonly object _gate = new();

    // The highest number given so far. A number is not used again after its line was deleted, because ids name lines.
    private long _top;

    public ReactiveList<RoomLine> Lines { get; } = lines ?? new();

    public TimeProvider Time { get; } = time;

    /// <summary>Says whether a person deleted their data at or after a time. A line of theirs that began before that is not added.</summary>
    public Func<string, DateTimeOffset, bool>? IsGone { get; set; }

    public DateTimeOffset Now => Time.GetUtcNow();

    public long Head
    {
        get
        {
            lock (_gate)
            {
                return _top;
            }
        }
    }

    /// <param name="links">The ids of the made things the line is about. The line links to them.</param>
    /// <param name="about">For a line of the AI: whose data it goes with.</param>
    /// <param name="began">When what the line comes from began: see <see cref="RoomLine.Began"/>.</param>
    /// <returns>The line, or null when its person deleted their data after it began: a check that was running then must not bring their words back.</returns>
    /// <remarks>Everything added was checked, or is text of the app's own with a checked title in it.</remarks>
    public RoomLine? Add(LineKind kind, string who, string text, IReadOnlyList<string>? files = null, IReadOnlyList<string>? links = null, string? userId = null, string? about = null, DateTimeOffset? began = null)
    {
        lock (_gate)
        {
            var now = Now;

            if ((userId ?? about) is { } person && IsGone?.Invoke(person, began ?? now) == true)
            {
                return null;
            }

            var seq = ++_top;
            var line = new RoomLine($"l{seq}", seq, kind, who, text, now, Files: files, Links: links, UserId: userId, About: about, Checked: true, Began: began);
            Lines.Add(line);
            return line;
        }
    }

    // Puts back what the room said before it stopped, oldest first; new lines continue after them.
    /// <param name="top">The highest number the room ever stored, which can belong to a line that is not loaded. New lines are numbered after it, so none takes the place of a stored one.</param>
    public void Restore(IReadOnlyList<RoomLine> lines, long top = 0)
    {
        lock (_gate)
        {
            Lines.AddRange(lines);
            _top = Math.Max(Math.Max(_top, top), lines.Count == 0 ? 0 : lines.Max(l => l.Seq));
        }
    }

    /// <returns>The lines that were taken out.</returns>
    public IReadOnlyList<RoomLine> Remove(Func<RoomLine, bool> gone)
    {
        lock (_gate)
        {
            var taken = Lines.Where(gone).ToList();

            if (taken.Count > 0)
            {
                Lines.RemoveAll(l => gone(l));
            }

            return taken;
        }
    }

    public void Mark(string lineId, ReplyState state, MessageKind? understood = null) =>
        Lines.ReplaceWhere(l => l.Id == lineId, l => l with { ReplyState = state, Understood = understood ?? l.Understood });

    public void SetForWork(string lineId, bool forWork) =>
        Lines.ReplaceWhere(l => l.Id == lineId && l.ForWork != forWork, l => l with { ForWork = forWork });

    public void Explain(string lineId, string why) =>
        Lines.ReplaceWhere(l => l.Id == lineId && l.Why != why, l => l with { Why = why });

    public IReadOnlyList<RoomLine> Since(long seq) => [.. Lines.Where(l => l.Seq > seq)];

    // The tail a reader is shown, oldest first, with how long ago each line was.
    public string Transcript(int lines = 16)
    {
        var now = Now;
        return string.Join("\n", Lines.TakeLast(lines).Select(l =>
            $"[{l.Id}, {(now - l.At).TotalSeconds:0}s ago] {Speaker(l)}: {l.Text}{(l.Files is { Count: > 0 } files ? $" (attached: {string.Join(", ", files)})" : "")}"));
    }

    private static string Speaker(RoomLine line) => line.Kind switch
    {
        LineKind.Agent => "AI",
        LineKind.Work => "Work",
        _ => line.Who,
    };
}

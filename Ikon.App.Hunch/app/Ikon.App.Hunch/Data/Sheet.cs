/// <summary>A file with its board. A sample is here only once its board has been changed.</summary>
/// <param name="Before">The charts before the last change, for Undo.</param>
public sealed record Sheet(string Id, string Name, string Path, IReadOnlyList<Chart> Charts, IReadOnlyList<string> Questions, IReadOnlyList<Chart>? Before = null);

public static class Sheets
{
    /// <summary>
    /// A person's sheets with the new board of one of them, which becomes the newest. A sheet that isn't among them was deleted while
    /// its board was being changed, and stays deleted: only a file that has just arrived, or a sample that is changed for the first
    /// time, may be added.
    /// </summary>
    public static IReadOnlyList<Sheet> Keep(IReadOnlyList<Sheet> sheets, Sheet sheet, bool mayAdd) =>
        mayAdd || sheets.Any(s => s.Id == sheet.Id) ? [.. sheets.Where(s => s.Id != sheet.Id), sheet] : sheets;

    /// <summary>
    /// The boards from a person's stored state that are moved beside their files: those that have no board file yet and whose file is
    /// still there. A file that expired takes its old board with it.
    /// </summary>
    /// <param name="paths">The paths of the person's files.</param>
    public static IReadOnlyList<Sheet> ToMove(IReadOnlyList<Sheet> before, IReadOnlyList<Sheet> sheets, IReadOnlySet<string> paths, Func<string, bool> isSample) =>
        [.. before.Where(b => sheets.All(s => s.Id != b.Id) && (isSample(b.Id) || paths.Contains(b.Path)))];

    /// <summary>
    /// Whether the person's account was deleted after this instance read their files. The deletion runs in another instance, so this
    /// one learns of it from the time that the deletion left in the database.
    /// </summary>
    public static bool IsErasedSince(DateTimeOffset? erased, DateTimeOffset loaded) => erased is { } at && at >= loaded;
}

/// <summary>When what a person left is deleted because they no longer use it.</summary>
public static class Expiry
{
    public static readonly TimeSpan Kept = TimeSpan.FromDays(90);

    /// <summary>
    /// The files to delete. A file and its board have the same path up to the extension and go together, when neither has been written
    /// for as long as things are kept. Opening a file writes its board again, at most once a day.
    /// </summary>
    public static IReadOnlyList<string> Unused(IEnumerable<(string Path, DateTimeOffset At)> files, DateTimeOffset now) =>
        [.. files.GroupBy(f => f.Path[..^Path.GetExtension(f.Path).Length]).Where(g => g.Max(f => f.At) <= now - Kept).SelectMany(g => g.Select(f => f.Path))];}

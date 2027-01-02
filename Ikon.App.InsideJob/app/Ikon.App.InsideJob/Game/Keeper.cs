/// <summary>Where the keeper's files are. The app gives it its private files, and the tests a dictionary.</summary>
public interface IShelf
{
    /// <returns>The text, or null when there is no such file.</returns>
    Task<string?> ReadAsync(string path);

    Task WriteAsync(string path, string text);

    Task DeleteAsync(string path);

    Task DeleteFolderAsync(string folder);
}

/// <summary>
/// Keeps what belongs to a person in one folder of theirs: their keepsakes and the replays they share.
/// Everything is written through here, so that two pages of one person don't overwrite each other, and so that nothing from before a deletion is written after it.
/// </summary>
public sealed partial class Keeper(IShelf shelf)
{
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(90);

    private sealed class Line
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public DateTimeOffset ForgottenAt { get; set; } = DateTimeOffset.MinValue;
    }

    private readonly ConcurrentDictionary<string, Line> _folders = new();

    public static string FolderOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"inside-job:{userId}")))[..24];

    /// <summary>The folder a link to a replay is in, or null for something that is no such link.</summary>
    public static string? FolderIn(string link) => Shared().Match(link) is { Success: true } match ? match.Groups[1].Value : null;

    /// <param name="begunAt">When the thing began, such as a talk or a wish.</param>
    public bool IsForgotten(string userId, DateTimeOffset begunAt) => _folders.TryGetValue(FolderOf(userId), out var line) && begunAt <= line.ForgottenAt;

    public async Task<Keepsakes> ReadAsync(string userId) =>
        await shelf.ReadAsync(KeptPath(FolderOf(userId))) is { } text ? JsonSerializer.Deserialize<Keepsakes>(text) ?? Keepsakes.None : Keepsakes.None;

    /// <summary>Changes what is kept as it is in the file now, which another page or room of the person may have written since this one read it.</summary>
    /// <returns>What is kept now, or null when the person deleted their data after this began.</returns>
    public async Task<Keepsakes?> ChangeAsync(string userId, DateTimeOffset begunAt, Func<Keepsakes, Keepsakes> change)
    {
        var folder = FolderOf(userId);
        var line = LineOf(folder);
        await line.Gate.WaitAsync();

        try
        {
            if (begunAt <= line.ForgottenAt)
            {
                return null;
            }

            var after = change(await ReadAsync(userId));
            await shelf.WriteAsync(KeptPath(folder), JsonSerializer.Serialize(after));
            return after;
        }
        finally
        {
            line.Gate.Release();
        }
    }

    /// <summary>Writes a replay with nobody in it but the guards and the person who shares it.</summary>
    /// <returns>What a link to it ends with, or null when the person deleted their data after asking.</returns>
    public async Task<string?> ShareAsync(string userId, DateTimeOffset askedAt, Replay replay, int today)
    {
        var folder = FolderOf(userId);
        var line = LineOf(folder);
        await line.Gate.WaitAsync();

        try
        {
            if (askedAt <= line.ForgottenAt)
            {
                return null;
            }

            await shelf.WriteAsync(ReplayPath(folder, replay.Id), JsonSerializer.Serialize(replay.For(folder) with { OpenedOn = today }));
            return $"{folder}-{replay.Id}";
        }
        finally
        {
            line.Gate.Release();
        }
    }

    /// <summary>Reads a shared replay, and notes the day so that one that is still looked at doesn't grow old.</summary>
    public async Task<Replay?> OpenAsync(string link, int today)
    {
        if (Shared().Match(link) is not { Success: true } match)
        {
            return null;
        }

        var (folder, path) = (match.Groups[1].Value, ReplayPath(match.Groups[1].Value, match.Groups[2].Value));
        var line = LineOf(folder);
        await line.Gate.WaitAsync();

        try
        {
            if (await shelf.ReadAsync(path) is not { } text || JsonSerializer.Deserialize<Replay>(text) is not { } replay)
            {
                return null;
            }

            if (replay.OpenedOn != today)
            {
                await shelf.WriteAsync(path, JsonSerializer.Serialize(replay with { OpenedOn = today }));
            }

            return replay;
        }
        finally
        {
            line.Gate.Release();
        }
    }

    /// <summary>Takes a shared replay back. Only the person who shared it can.</summary>
    public async Task<bool> UnshareAsync(string userId, string link)
    {
        if (Shared().Match(link) is not { Success: true } match || match.Groups[1].Value != FolderOf(userId))
        {
            return false;
        }

        var line = LineOf(match.Groups[1].Value);
        await line.Gate.WaitAsync();

        try
        {
            await shelf.DeleteAsync(ReplayPath(match.Groups[1].Value, match.Groups[2].Value));
            return true;
        }
        finally
        {
            line.Gate.Release();
        }
    }

    /// <summary>Waits for what is being written and deletes it with the rest. What began earlier is refused from now on.</summary>
    public async Task ForgetAsync(string userId, DateTimeOffset now)
    {
        var folder = FolderOf(userId);
        var line = LineOf(folder);
        line.ForgottenAt = now > line.ForgottenAt ? now : line.ForgottenAt;
        await line.Gate.WaitAsync();

        try
        {
            await shelf.DeleteFolderAsync($"people/{folder}");
        }
        finally
        {
            line.Gate.Release();
        }
    }

    /// <summary>The files that nobody has used or opened for 90 days.</summary>
    /// <param name="files">Every file under people/, with the time it was last written.</param>
    public static IEnumerable<string> Old(IEnumerable<(string Path, DateTimeOffset WrittenAt)> files, DateTimeOffset now) =>
        files.Where(f => now - f.WrittenAt > KeptFor).Select(f => f.Path);

    private Line LineOf(string folder) => _folders.GetOrAdd(folder, _ => new Line());

    private static string KeptPath(string folder) => $"people/{folder}/kept.json";

    private static string ReplayPath(string folder, string id) => $"people/{folder}/replays/{id}.json";

    [GeneratedRegex("^([0-9a-f]{24})-([0-9a-f]{16})$")]
    private static partial Regex Shared();
}

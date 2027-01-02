using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Files that are deleted by themselves at a set time. The app's private files in the app, and a made-up store in the tests.</summary>
public interface IFiles
{
    /// <returns>Null when there is no such file.</returns>
    Task<string?> ReadAsync(string path);

    Task WriteAsync(string path, string text, DateTimeOffset expires);

    /// <summary>Deletes a file for good. A file that isn't there is no problem.</summary>
    Task DeleteAsync(string path);

    Task DeleteFolderAsync(string folder);

    /// <returns>The paths of the files in a folder.</returns>
    Task<IReadOnlyList<string>> ListAsync(string folder);
}

/// <summary>One errand in a person's own list. It is also the mark by which everything of that person is found and deleted.</summary>
/// <param name="IsLeaving">The errand is being deleted. The mark is the last thing to go, so a deletion that failed half way is found again.</param>
public sealed record Mark(string Room, string Title, long SentAt, bool IsLeaving = false);

/// <summary>Keeps errands in files: the errand in one file, the text of each page beside it, and a mark under its owner. It decides whose an errand is before anything is deleted.</summary>
/// <param name="log">Called with a message about each problem that didn't stop the work.</param>
public sealed class Shelf(IFiles files, TimeProvider clock, Action<string> log)
{
    public static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() } };

    // A room is named by whoever makes the link, so its name can't be trusted in a path
    public static string FolderOf(string room) => $"errands/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(room)))[..24]}";

    public static string FileOf(string room) => $"{FolderOf(room)}/errand.json";

    public static string ReplayFileOf(string id) => $"replays/{id}.json";

    public static string MarkOf(string owner, string room) => $"people/{owner}/{FolderOf(room)["errands/".Length..]}";

    public static bool IsId(string id) => id.Length == 24 && id.All(char.IsAsciiHexDigitLower);

    // Nobody has to remember to delete an errand
    public static DateTimeOffset KeptUntil(DateTimeOffset sentAt) => sentAt.AddDays(Limits.DaysKept);

    public Task<Errand?> ReadAsync(string room) => ReadErrandAsync(FileOf(room));

    public async Task<Errand?> ReadReplayAsync(string id) => IsId(id) ? await ReadErrandAsync(ReplayFileOf(id)) : null;

    private async Task<Errand?> ReadErrandAsync(string path)
    {
        try
        {
            return await files.ReadAsync(path) is { } text ? JsonSerializer.Deserialize<Errand>(text, Json) : null;
        }
        catch (JsonException e)
        {
            // A file that can't be reached now is another matter: the room must not start empty and write over it
            log($"The errand in {path} is damaged, so its page starts empty: {e.Message}");
            return null;
        }
    }

    /// <summary>Puts an errand into a room: in its owner's list, with the mark by which it is found again.</summary>
    /// <param name="before">The errand that the room had until now, if it had one.</param>
    public async Task ListAsync(Errand errand, string room, Errand? before = null)
    {
        await files.WriteAsync(MarkOf(errand.Owner, room), JsonSerializer.Serialize(new Mark(room, errand.Wish, errand.SentAt.ToUnixTimeMilliseconds()), Json), KeptUntil(errand.SentAt));

        // The room isn't theirs any more, and with their mark left there they could delete the new errand with their own
        if (before != null && before.Owner != errand.Owner)
        {
            await files.DeleteAsync(MarkOf(before.Owner, room));
        }
    }

    /// <summary>Writes the errand of a room.</summary>
    /// <returns>False when the errand was deleted from another page meanwhile. Then nothing is written, and what was left of it is deleted.</returns>
    public async Task<bool> KeepAsync(Errand errand, string room)
    {
        var path = MarkOf(errand.Owner, room);

        if (await ReadMarkAsync(path) is not { IsLeaving: false })
        {
            await LeaveAsync(path, FolderOf(room), errand.ShareId);
            return false;
        }

        await WriteAsync(errand, room);
        return true;
    }

    public Task WriteAsync(Errand errand, string room) => files.WriteAsync(FileOf(room), JsonSerializer.Serialize(errand, Json), KeptUntil(errand.SentAt));

    /// <summary>Writes the replay of a shared errand, without who sent it.</summary>
    public Task WriteReplayAsync(Errand errand) => files.WriteAsync(ReplayFileOf(errand.ShareId), JsonSerializer.Serialize(errand with { Owner = "" }, Json), KeptUntil(errand.SentAt));

    public Task WritePageAsync(string room, int page, PageText text) => files.WriteAsync($"{FolderOf(room)}/pages/{page}.json", JsonSerializer.Serialize(text, Json), KeptUntil(clock.GetUtcNow()));

    public async Task<PageText?> ReadPageAsync(string room, int page) =>
        await files.ReadAsync($"{FolderOf(room)}/pages/{page}.json") is { } text ? JsonSerializer.Deserialize<PageText>(text, Json) : null;

    /// <summary>The errands that a person sent and that are still kept, the newest first.</summary>
    public async Task<IReadOnlyList<Mark>> MineAsync(string owner)
    {
        var marks = new List<Mark>();

        foreach (var path in await files.ListAsync($"people/{owner}"))
        {
            if (await ReadMarkAsync(path) is { Room.Length: > 0 } mark && KeptUntil(DateTimeOffset.FromUnixTimeMilliseconds(mark.SentAt)) > clock.GetUtcNow())
            {
                marks.Add(mark);
            }
        }

        return [.. marks.OrderByDescending(m => m.SentAt).Take(Limits.MostKept)];
    }

    /// <summary>Deletes the errand of a room with its pages and its replay.</summary>
    public Task DeleteAsync(Errand errand, string room) => LeaveAsync(MarkOf(errand.Owner, room), FolderOf(room), errand.ShareId);

    /// <summary>Deletes every errand that a person sent from any room, and nothing that somebody else sent.</summary>
    public async Task DeleteAllOfAsync(string owner)
    {
        foreach (var path in await files.ListAsync($"people/{owner}"))
        {
            var folder = $"errands/{Path.GetFileName(path)}";
            var stored = await ReadErrandAsync($"{folder}/errand.json");

            // Somebody else has sent an errand from this room since, so only the mark is this person's
            if (stored != null && stored.Owner != owner)
            {
                await files.DeleteAsync(path);
                continue;
            }

            await LeaveAsync(path, folder, stored?.ShareId ?? "");
        }
    }

    private async Task LeaveAsync(string path, string folder, string shareId)
    {
        // Said first, so that a room which is open elsewhere stops writing its errand. The mark itself goes last: if a file can't be deleted, the next try still finds the errand by it
        if (await ReadMarkAsync(path) is { IsLeaving: false } mark)
        {
            await files.WriteAsync(path, JsonSerializer.Serialize(mark with { IsLeaving = true }, Json), mark.SentAt > 0 ? KeptUntil(DateTimeOffset.FromUnixTimeMilliseconds(mark.SentAt)) : KeptUntil(clock.GetUtcNow()));
        }

        await files.DeleteFolderAsync(folder);

        if (IsId(shareId))
        {
            await files.DeleteAsync(ReplayFileOf(shareId));
        }

        await files.DeleteAsync(path);
    }

    private async Task<Mark?> ReadMarkAsync(string path)
    {
        if (await files.ReadAsync(path) is not { } text)
        {
            return null;
        }

        // A mark with nothing in it still says whose the errand is, which is all that deleting needs
        if (text.Length == 0)
        {
            return new Mark("", "", 0);
        }

        try
        {
            return JsonSerializer.Deserialize<Mark>(text, Json);
        }
        catch (JsonException e)
        {
            log($"The mark {path} is damaged. Its errand is still deleted with it, but it is in nobody's list: {e.Message}");
            return new Mark("", "", 0);
        }
    }
}

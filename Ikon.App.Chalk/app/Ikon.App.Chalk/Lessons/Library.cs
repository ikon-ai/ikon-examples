/// <summary>The rows of kept lessons. Each person who keeps a lesson has a row of their own with all of it.</summary>
public interface IShelves
{
    Task<Lesson?> FindAsync(string id);

    /// <summary>Puts a lesson on a person's shelf, or to its front.</summary>
    Task PutAsync(string userId, Lesson lesson, DateTimeOffset at);

    Task TakeAsync(string userId, string id);

    /// <summary>Takes everything off one person's shelf.</summary>
    Task ClearAsync(string userId);

    /// <summary>Takes the lessons whose voices are in a folder, or in a folder inside it, off every shelf.</summary>
    Task TakeAllAsync(string folder);

    Task<bool> IsKeptAsync(string id);

    Task UseAsync(string id, DateTimeOffset at);

    /// <summary>Takes every lesson that hasn't been used since a moment off every shelf.</summary>
    /// <returns>How many went.</returns>
    Task<int> TakeUnusedAsync(DateTimeOffset since);

    /// <summary>The folders of all lessons that somebody has.</summary>
    Task<IReadOnlyList<string>> FoldersAsync();

    Task MarkGoneAsync(string folder, DateTimeOffset at);

    /// <summary>Whether a folder, or one that it is in, was marked at this moment or later.</summary>
    Task<bool> IsGoneAsync(string folder, DateTimeOffset since);

    Task DropMarksAsync(DateTimeOffset before);
}

/// <summary>The app's private files, as much of them as <see cref="Library"/> needs.</summary>
public interface IVoices
{
    Task WriteAsync(string path, byte[] bytes, string type);

    Task DeleteAsync(string path);

    Task DeleteFolderAsync(string folder);

    /// <returns>The files with the moment each was written.</returns>
    Task<IReadOnlyList<(string Path, DateTimeOffset At)>> ListAsync(string folder);
}

/// <summary>
/// Keeps the lessons and their voices, and forgets them. A lesson can still be on its way, or open on a board, while its author deletes it on another page. So every removal
/// leaves a mark, and whoever writes something looks for marks afterwards.
/// </summary>
/// <remarks>The voices of a lesson are in voices/{author}/{lesson}. Those of the lessons that come with the app are elsewhere, and nothing here touches them.</remarks>
public sealed class Library(IShelves shelves, IVoices voices, TimeProvider clock)
{
    private const string Root = "voices";

    /// <summary>What nobody has opened for this long is deleted. Longer than until the last time that the teacher asks about a lesson.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>Longer than a board stays open.</summary>
    private static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(7);

    public DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>Where the voices of all lessons are that a person has asked for. The path says who only by a hash.</summary>
    public static string FolderOf(string userId) => $"{Root}/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"chalk:{userId}")))[..24]}";

    public static bool IsAuthor(string userId, string folder) => folder.StartsWith($"{FolderOf(userId)}/", StringComparison.Ordinal);

    /// <summary>Finds a lesson that somebody opens, which keeps it from being forgotten.</summary>
    public async Task<Lesson?> OpenAsync(string id)
    {
        var lesson = await shelves.FindAsync(id);

        if (lesson != null)
        {
            await shelves.UseAsync(id, Now);
        }

        return lesson;
    }

    /// <param name="since">When this person got the lesson, or began to have it written.</param>
    /// <returns>Whether it was kept. It isn't when its author has deleted it since.</returns>
    public async Task<bool> KeepAsync(Lesson lesson, string userId, DateTimeOffset since)
    {
        await shelves.PutAsync(userId, lesson, Now);

        if (!await shelves.IsGoneAsync(lesson.Folder, since))
        {
            return true;
        }

        await shelves.TakeAsync(userId, lesson.Id);
        return false;
    }

    /// <summary>Keeps a voice, unless its lesson has been deleted since a moment.</summary>
    public async Task KeepVoiceAsync(string path, byte[] sound, string times, DateTimeOffset since)
    {
        await voices.WriteAsync($"{path}.wav", sound, "audio/wav");
        await voices.WriteAsync($"{path}.json", Encoding.UTF8.GetBytes(times), "application/json");

        if (await shelves.IsGoneAsync(path, since))
        {
            await voices.DeleteAsync($"{path}.wav");
            await voices.DeleteAsync($"{path}.json");
        }
    }

    /// <summary>Takes a lesson off a person's shelf. When it is their own question, it is deleted for everybody and its link stops working.</summary>
    public async Task ForgetAsync(string userId, string id)
    {
        if (await shelves.FindAsync(id) is not { } lesson)
        {
            return;
        }

        if (IsAuthor(userId, lesson.Folder))
        {
            await RemoveAsync(lesson.Folder);
            return;
        }

        await shelves.TakeAsync(userId, id);

        if (IsWritten(lesson.Folder) && !await shelves.IsKeptAsync(id))
        {
            await voices.DeleteFolderAsync(lesson.Folder);
        }
    }

    /// <summary>Deletes a person's shelf, and everywhere the lessons they asked for.</summary>
    public async Task EraseAsync(string userId)
    {
        await RemoveAsync(FolderOf(userId));
        await shelves.ClearAsync(userId);
    }

    /// <returns>How many lessons were deleted because nobody had opened them for <see cref="Lifetime"/>.</returns>
    public async Task<int> ForgetOldAsync()
    {
        var count = await shelves.TakeUnusedAsync(Now - Lifetime);
        var kept = (await shelves.FoldersAsync()).ToHashSet();

        // A lesson that is being written has voices before it is on a shelf
        foreach (var folder in (await voices.ListAsync(Root)).GroupBy(f => string.Join('/', f.Path.Split('/').Take(3))).Where(g => !kept.Contains(g.Key) && g.Max(f => f.At) < Now - TimeSpan.FromDays(1)))
        {
            await voices.DeleteFolderAsync(folder.Key);
        }

        await shelves.DropMarksAsync(Now - MarkLifetime);
        return count;
    }

    private static bool IsWritten(string folder) => folder.StartsWith($"{Root}/", StringComparison.Ordinal);

    private async Task RemoveAsync(string folder)
    {
        await shelves.MarkGoneAsync(folder, Now);
        await shelves.TakeAllAsync(folder);
        await voices.DeleteFolderAsync(folder);
    }
}

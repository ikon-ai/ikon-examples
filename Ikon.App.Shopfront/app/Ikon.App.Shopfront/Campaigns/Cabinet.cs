/// <summary>One of the app's two file trees, as much of it as <see cref="Cabinet"/> needs.</summary>
public interface ITree
{
    /// <returns>Null when there is no such file.</returns>
    Task<string?> ReadAsync(string path);

    Task WriteAsync(string path, string text);

    Task WriteAsync(string path, byte[] bytes, string type);

    /// <summary>Deletes for good. A file that isn't there is no problem.</summary>
    Task DeleteAsync(string path);

    Task DeleteFolderAsync(string folder);

    Task<IReadOnlyList<Entry>> ListAsync(string folder);
}

/// <param name="At">When it was last written.</param>
public sealed record Entry(string Path, DateTimeOffset At);

/// <summary>
/// Keeps the campaigns: the words in the app's private files, the pictures in the public ones. Deleting is the hard part, because a room can be open
/// while somebody deletes their data somewhere else, and a picture can still be on its way while its campaign goes.
/// </summary>
/// <remarks>
/// projects/{room}.json is a campaign, pages/{id}.json its shop page and campaigns/{project}/ its pictures. people/{who}/{room} says where a person has been,
/// used/{room or page} when it was last opened, and erased/{who}/{moment} that a person's data was deleted, for the rooms that are open then.
/// </remarks>
public sealed class Cabinet(ITree words, ITree pictures, TimeProvider clock)
{
    /// <summary>What nobody has opened or changed for this long is deleted.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>Longer than a room stays open.</summary>
    private static readonly TimeSpan ErasedLifetime = TimeSpan.FromDays(7);

    // One write at a time, or an older campaign could be written over a newer one
    private readonly SemaphoreSlim _pen = new(1);
    private readonly ConcurrentDictionary<string, bool> _gone = new();
    private readonly HashSet<string> _applied = [];

    private static string FileOf(string room) => $"projects/{room}.json";

    private static string PageFileOf(string id) => $"pages/{id}.json";

    private static string FolderOf(string projectId) => $"campaigns/{projectId}";

    public async Task<Project?> ReadAsync(string room) => await words.ReadAsync(FileOf(room)) is { } text ? JsonSerializer.Deserialize<Project>(text) : null;

    /// <returns>Null when the page was taken offline, or was put online before pages held only what they show.</returns>
    public async Task<ShopPage?> ReadPageAsync(string id) => await words.ReadAsync(PageFileOf(id)) is { } text && JsonSerializer.Deserialize<ShopPage>(text) is { Cutout: not null } page ? page : null;

    /// <summary>Notes that a room or a page was opened, so that it isn't deleted as forgotten.</summary>
    public Task UsedAsync(string id) => words.WriteAsync($"used/{id}", "");

    /// <summary>Writes down that a person has a part in a room, by which it is found when they delete their data.</summary>
    public Task MarkAsync(string who, string room) => words.WriteAsync($"people/{who}/{room}", "");

    /// <summary>Writes the campaign as it is now, without what people have deleted elsewhere in the meantime.</summary>
    /// <param name="update">Changes the open campaign, or closes it when the change gives null, and gives what is open after that.</param>
    public async Task SaveAsync(string room, Func<Func<Project, Project?>, Project?> update)
    {
        await _pen.WaitAsync();

        try
        {
            if (update(p => p) is not { } project)
            {
                return;
            }

            await words.WriteAsync(FileOf(room), JsonSerializer.Serialize(project));

            // Looked up after writing: who deletes writes this first and reads the campaign after it, so one of the two always sees the other
            var erased = (await words.ListAsync("erased")).Select(e => e.Path).Where(p => !_applied.Contains(p)).ToList();

            if (erased.Count == 0)
            {
                return;
            }

            var left = update(p => p.Id != project.Id ? p : erased.Aggregate((Project?)p, (now, path) => path.Split('/') is [_, var who, var moment] ? now?.Without(who, DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(moment, CultureInfo.InvariantCulture))) : now));
            _applied.UnionWith(erased);

            if (left == null)
            {
                await RemoveAsync(room, project);
            }
            else if (!ReferenceEquals(left, project))
            {
                await words.WriteAsync(FileOf(room), JsonSerializer.Serialize(left));
            }
        }
        finally
        {
            _pen.Release();
        }
    }

    public Task PublishAsync(ShopPage page) => words.WriteAsync(PageFileOf(page.Id), JsonSerializer.Serialize(page));

    public Task UnpublishAsync(string pageId) => words.DeleteAsync(PageFileOf(pageId));

    /// <returns>Where the picture is, or null when its campaign is gone and the picture with it.</returns>
    public async Task<string?> KeepPictureAsync(string projectId, string name, byte[] bytes, string type)
    {
        var path = $"{FolderOf(projectId)}/{name}";

        if (!_gone.ContainsKey(projectId))
        {
            await pictures.WriteAsync(path, bytes, type);
        }

        // The campaign may have gone while the picture was on its way
        if (!_gone.ContainsKey(projectId))
        {
            return path;
        }

        await pictures.DeleteAsync(path);
        return null;
    }

    /// <summary>Deletes the pictures of a campaign, and those that come later.</summary>
    public Task DropPicturesAsync(string projectId)
    {
        _gone[projectId] = true;
        return pictures.DeleteFolderAsync(FolderOf(projectId));
    }

    /// <summary>Deletes a campaign with its pictures and its shop page.</summary>
    public async Task DeleteAsync(string room, Project project)
    {
        await _pen.WaitAsync();

        try
        {
            await RemoveAsync(room, project);
        }
        finally
        {
            _pen.Release();
        }
    }

    private async Task RemoveAsync(string room, Project project)
    {
        await words.DeleteAsync(FileOf(room));

        if (project.PageId.Length > 0)
        {
            await UnpublishAsync(project.PageId);
        }

        await DropPicturesAsync(project.Id);
        await words.DeleteAsync($"people/{project.Owner}/{room}");
    }

    /// <summary>Deletes the campaigns a person made, and what they wrote in those of others.</summary>
    public async Task EraseAsync(string who)
    {
        var now = clock.GetUtcNow();
        await words.WriteAsync($"erased/{who}/{now.ToUnixTimeMilliseconds()}", "");

        foreach (var entry in await words.ListAsync($"people/{who}"))
        {
            var room = Path.GetFileName(entry.Path);

            if (await ReadAsync(room) is not { } project)
            {
                continue;
            }

            if (project.Without(who, now) is { } left)
            {
                await words.WriteAsync(FileOf(room), JsonSerializer.Serialize(left));
            }
            else
            {
                await DeleteAsync(room, project);
            }
        }

        await words.DeleteFolderAsync($"people/{who}");
    }

    /// <summary>Deletes what nobody has opened or changed for <see cref="Lifetime"/>.</summary>
    /// <returns>How many campaigns went.</returns>
    public async Task<int> ForgetOldAsync()
    {
        var now = clock.GetUtcNow();
        var used = (await words.ListAsync("used")).ToDictionary(e => Path.GetFileName(e.Path), e => e.At);
        var rooms = new HashSet<string>();
        var forgotten = 0;

        foreach (var entry in await words.ListAsync("projects"))
        {
            var room = Path.GetFileNameWithoutExtension(entry.Path);

            if (IsOld(entry.At) && IsOld(LastUse(room)) && await ReadAsync(room) is { } project && IsOld(LastUse(project.PageId)))
            {
                await DeleteAsync(room, project);
                await words.DeleteAsync($"used/{room}");
                await words.DeleteAsync($"used/{project.PageId}");
                forgotten++;
            }
            else
            {
                rooms.Add(room);
            }
        }

        foreach (var entry in (await words.ListAsync("people")).Where(e => IsOld(e.At) && !rooms.Contains(Path.GetFileName(e.Path))))
        {
            await words.DeleteAsync(entry.Path);
        }

        foreach (var entry in (await words.ListAsync("erased")).Where(e => e.At < now - ErasedLifetime))
        {
            await words.DeleteAsync(entry.Path);
        }

        return forgotten;

        bool IsOld(DateTimeOffset at) => at < now - Lifetime;

        DateTimeOffset LastUse(string id) => used.GetValueOrDefault(id, DateTimeOffset.MinValue);
    }
}

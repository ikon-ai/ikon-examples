/// <summary>One of the app's two file trees, as much of it as <see cref="Gallery"/> needs.</summary>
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

/// <summary>Somebody who won the game of an album.</summary>
public sealed record Winner(string Who, string Name);

/// <summary>A finished game that can be opened by its link. It says who made what only by a hash.</summary>
/// <param name="StartedAt">Before its host deleted their data, it goes with it.</param>
public sealed record Album(string Id, string Host, IReadOnlyList<Story> Stories, DateTimeOffset StartedAt = default)
{
    public IReadOnlyList<Winner> Winners { get; init; } = [];

    public static bool IsId(string id) => id.Length == 24 && id.All(char.IsAsciiHexDigitLower);

    /// <summary>The pictures and voices of one comic, in the app's public files.</summary>
    public static string FolderOf(string id, string part) => $"albums/{id}/{part}";

    public bool CanRemove(Story story, string who) => who == Host || who == story.Who;

    /// <summary>Takes comics out, and the names of winners who have none left.</summary>
    public Album Without(Func<Story, bool> isGone)
    {
        var left = Stories.Where(s => !isGone(s)).ToList();
        return left.Count == Stories.Count ? this : this with { Stories = left, Winners = [.. Winners.Where(w => left.Any(s => s.Who == w.Who))] };
    }

    /// <summary>The album without what a person did before they deleted their data. Null when it was theirs.</summary>
    public Album? Without(string who, DateTimeOffset at) => Host == who && StartedAt <= at ? null : Without(s => s.Who == who && s.At <= at);
}

/// <summary>
/// Keeps the albums: the words in the app's private files, the pictures and voices in the public ones. A game can be going on while somebody takes a comic
/// back or deletes their data on another page, so every removal leaves a mark, and whoever writes an album looks for marks afterwards.
/// </summary>
/// <remarks>
/// albums/{id}.json is an album and albums/{id}/ its pictures and voices, heroes/{who}/ the characters a person described and troubles/{who}/ the pictures
/// of the situations they wrote. people/{who}/{id} says in which
/// albums a person is, used/{album or person} when it was last opened. The marks are erased/{who}/{moment} and removed/{album}/{comic}.
/// </remarks>
public sealed class Gallery(ITree words, ITree pictures, TimeProvider clock)
{
    /// <summary>What nobody has opened for this long is deleted.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>The folder of the pictures of situations that people wrote, in the public files.</summary>
    public const string Troubles = "troubles";

    /// <summary>Longer than a game goes on.</summary>
    private static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(7);
    private const string Whole = "all";

    // One write at a time, or an older album could be written over a newer one
    private readonly SemaphoreSlim _pen = new(1);
    private readonly ConcurrentDictionary<string, bool> _gone = new();

    private static string FileOf(string id) => $"albums/{id}.json";

    private static string HeroesOf(string who) => $"heroes/{who}";

    public async Task<Album?> ReadAsync(string id) => Album.IsId(id) && await words.ReadAsync(FileOf(id)) is { } text ? JsonSerializer.Deserialize<Album>(text) : null;

    /// <summary>Notes that an album was opened, or that a person was here, so that nothing of it is deleted as forgotten.</summary>
    public Task UsedAsync(string id) => words.WriteAsync($"used/{id}", "");

    /// <summary>Writes an album without what people have taken back in the meantime.</summary>
    /// <returns>What is left of it, or null when the whole album was deleted.</returns>
    public Task<Album?> KeepAsync(Album album) => KeepAsync(() => album);

    /// <param name="now">Gives the album as it is when its turn to be written has come. Two writers that each brought their own copy could write the older one last.</param>
    public async Task<Album?> KeepAsync(Func<Album> now)
    {
        await _pen.WaitAsync();

        try
        {
            var album = now();
            await WriteAsync(album);
            var people = PeopleIn(album);
            await Task.WhenAll(people.Select(who => words.WriteAsync($"people/{who}/{album.Id}", "")));

            // Looked up after writing: who removes something marks it first and reads the album after that, so one of the two always sees the other
            var removed = (await words.ListAsync($"removed/{album.Id}")).Select(e => Path.GetFileName(e.Path)).ToHashSet();
            var left = removed.Contains(Whole) ? null : album.Without(s => removed.Contains(s.Id));

            foreach (var mark in await words.ListAsync("erased"))
            {
                if (mark.Path.Split('/') is [_, var who, var moment])
                {
                    left = left?.Without(who, DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(moment, CultureInfo.InvariantCulture)));
                }
            }

            await ReplaceAsync(album, left);
            await Task.WhenAll(people.Except(left == null ? [] : PeopleIn(left)).Select(who => words.DeleteAsync($"people/{who}/{album.Id}")));
            return left;
        }
        finally
        {
            _pen.Release();
        }
    }

    /// <summary>Takes one comic out of an album, for its host or the one who made the comic.</summary>
    /// <returns>What is left, or null when the album was gone already.</returns>
    public async Task<Album?> RemoveAsync(string id, string storyId, string who)
    {
        if (await ReadAsync(id) is not { } album || album.Stories.FirstOrDefault(s => s.Id == storyId) is { } story && !album.CanRemove(story, who))
        {
            return null;
        }

        await words.WriteAsync($"removed/{id}/{storyId}", "");
        album = await ReadAsync(id);
        var left = album?.Without(s => s.Id == storyId);

        if (album != null)
        {
            await ReplaceAsync(album, left);
        }

        return left;
    }

    public async Task DeleteAsync(string id)
    {
        await words.WriteAsync($"removed/{id}/{Whole}", "");
        await RemoveAsync(id);
    }

    /// <summary>Deletes the albums and characters of a person, and their comics in the albums of others.</summary>
    public async Task EraseAsync(string who)
    {
        var now = clock.GetUtcNow();
        await words.WriteAsync($"erased/{who}/{now.ToUnixTimeMilliseconds()}", "");

        foreach (var entry in await words.ListAsync($"people/{who}"))
        {
            if (await ReadAsync(Path.GetFileName(entry.Path)) is { } album)
            {
                await ReplaceAsync(album, album.Without(who, now));
            }
        }

        await words.DeleteFolderAsync($"people/{who}");
        await words.DeleteAsync($"used/{who}");
        await pictures.DeleteFolderAsync(HeroesOf(who));
        await pictures.DeleteFolderAsync($"{Troubles}/{who}");
    }

    /// <returns>Whether the picture or voice was kept. It isn't when its comic or album has been removed.</returns>
    public async Task<bool> KeepFileAsync(string path, byte[] bytes, string type)
    {
        if (!IsGone())
        {
            await pictures.WriteAsync(path, bytes, type);
        }

        // It may have been removed while the file was on its way
        if (!IsGone())
        {
            return true;
        }

        await pictures.DeleteAsync(path);
        return false;

        bool IsGone() => _gone.Keys.Any(folder => path.StartsWith($"{folder}/", StringComparison.Ordinal));
    }

    /// <summary>Deletes one picture that turned out not to be needed.</summary>
    public Task DiscardAsync(string path) => pictures.DeleteAsync(path);

    /// <summary>Deletes the pictures and voices of a comic, and those that come later.</summary>
    public Task DropAsync(string albumId, string storyId) => DropAsync(Album.FolderOf(albumId, storyId));

    /// <summary>Deletes what nobody has opened for <see cref="Lifetime"/>, and what is left of games that nobody finished.</summary>
    /// <returns>How many albums went.</returns>
    public async Task<int> ForgetOldAsync()
    {
        var now = clock.GetUtcNow();
        var used = (await words.ListAsync("used")).ToDictionary(e => Path.GetFileName(e.Path), e => e.At);
        var kept = new HashSet<string>();
        var forgotten = 0;

        foreach (var entry in await words.ListAsync("albums"))
        {
            var id = Path.GetFileNameWithoutExtension(entry.Path);

            if (IsOld(entry.At) && IsUnused(id))
            {
                await RemoveAsync(id);
                forgotten++;
            }
            else
            {
                kept.Add(id);
            }
        }

        // The first album of a game is written after its first round
        foreach (var folder in (await pictures.ListAsync("albums")).GroupBy(e => e.Path.Split('/')[1]).Where(g => !kept.Contains(g.Key) && g.Max(e => e.At) < now - TimeSpan.FromDays(1)))
        {
            await pictures.DeleteFolderAsync($"albums/{folder.Key}");
        }

        foreach (var folder in (await pictures.ListAsync("heroes")).GroupBy(e => e.Path.Split('/')[1]).Where(g => IsUnused(g.Key) && g.All(e => IsOld(e.At))))
        {
            await pictures.DeleteFolderAsync(HeroesOf(folder.Key));
        }

        // A situation waits for its turn no longer than a game goes on
        foreach (var entry in (await pictures.ListAsync(Troubles)).Where(e => e.At < now - MarkLifetime))
        {
            await pictures.DeleteAsync(entry.Path);
        }

        var traces = (await words.ListAsync("people")).Where(e => !kept.Contains(Path.GetFileName(e.Path)))
            .Concat((await words.ListAsync("used")).Where(e => IsOld(e.At)))
            .Concat((await words.ListAsync("erased")).Concat(await words.ListAsync("removed")).Where(e => e.At < now - MarkLifetime));

        foreach (var entry in traces.ToList())
        {
            await words.DeleteAsync(entry.Path);
        }

        return forgotten;

        bool IsOld(DateTimeOffset at) => at < now - Lifetime;

        bool IsUnused(string id) => IsOld(used.GetValueOrDefault(id, DateTimeOffset.MinValue));
    }

    private static IReadOnlyList<string> PeopleIn(Album album) => [.. album.Stories.Select(s => s.Who).Append(album.Host).Distinct()];

    private Task WriteAsync(Album album) => words.WriteAsync(FileOf(album.Id), JsonSerializer.Serialize(album));

    private async Task ReplaceAsync(Album album, Album? left)
    {
        if (left == null)
        {
            await RemoveAsync(album.Id);
            return;
        }

        if (ReferenceEquals(album, left) && left.Stories.Count > 0)
        {
            return;
        }

        // The game may go on and fill an album that is empty now, so only its file goes
        await (left.Stories.Count > 0 ? WriteAsync(left) : words.DeleteAsync(FileOf(left.Id)));
        await Task.WhenAll(album.Stories.Where(s => left.Stories.All(l => l.Id != s.Id)).Select(s => DropAsync(album.Id, s.Id)));
    }

    private async Task RemoveAsync(string id)
    {
        await words.DeleteAsync(FileOf(id));
        await DropAsync($"albums/{id}");
    }

    private Task DropAsync(string folder)
    {
        _gone[folder] = true;
        return pictures.DeleteFolderAsync(folder);
    }
}

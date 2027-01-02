/// <summary>One of the app's two file trees, as much of it as <see cref="Shelf"/> needs.</summary>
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
/// Keeps the creatures and the meadows. A creature is one file of words in the private files and one cut-out in the public ones, under an address
/// that can't be guessed, with the sheet of its puppet's pieces beside it. A meadow is only a list of the creatures in it, so nothing of a person is in it.
/// </summary>
/// <remarks>
/// beasts/{id}.json is a creature, beasts/{id}/cut.png its picture and beasts/{id}/parts.png the pieces of its puppet. meadows/{room}.json lists who lives in a meadow. people/{who}/{id} says whose
/// a creature is, used/{id} when a creature or a meadow was last opened, and gone/{id} that a creature was deleted, for the meadows that are open then.
/// erased/{who} says when a person deleted their data, for a creature that was being made then. The last two are deleted after <see cref="GoneLifetime"/>, by a cleaning that runs once a week.
/// </remarks>
public sealed class Shelf(ITree words, ITree pictures, TimeProvider clock)
{
    /// <summary>What nobody has opened for this long is deleted.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>Longer than a meadow stays open.</summary>
    public static readonly TimeSpan GoneLifetime = TimeSpan.FromDays(7);

    /// <summary>Longer than a creature takes to be made. Pictures that have no creature's file after this long are left over from one that failed.</summary>
    public static readonly TimeSpan LeftOverAfter = TimeSpan.FromDays(1);

    // One write at a time for each meadow, or an older list could be written over a newer one
    private readonly SemaphoreSlim _pen = new(1);
    private readonly ConcurrentDictionary<string, bool> _gone = new();

    public static string PictureOf(string id) => $"beasts/{id}/cut.png";

    public static string PartsOf(string id) => $"beasts/{id}/parts.png";

    private static string FileOf(string id) => $"beasts/{id}.json";

    private static string MeadowOf(string room) => $"meadows/{room}.json";

    public async Task<Beast?> ReadAsync(string id) => !_gone.ContainsKey(id) && await words.ReadAsync(FileOf(id)) is { } text ? JsonSerializer.Deserialize<Beast>(text) : null;

    /// <summary>Notes that a creature or a meadow was opened, so that it isn't deleted as forgotten.</summary>
    public Task UsedAsync(string id) => words.WriteAsync($"used/{id}", "");

    /// <summary>Keeps a new creature with its picture.</summary>
    /// <returns>False when the person deleted their data while the creature was being made. Nothing of it is kept then.</returns>
    /// <param name="parts">The sheet of the puppet's pieces, when it has limbs.</param>
    public async Task<bool> KeepAsync(Beast beast, byte[] png, byte[]? parts = null)
    {
        // The creature's own file last, so that whoever finds it finds its pictures and whose it is
        await Task.WhenAll(
            pictures.WriteAsync(beast.Picture, png, "image/png"),
            parts == null ? Task.CompletedTask : pictures.WriteAsync(beast.Parts, parts, "image/png"),
            words.WriteAsync($"people/{beast.Owner}/{beast.Id}", ""));
        await words.WriteAsync(FileOf(beast.Id), JsonSerializer.Serialize(beast));

        // Looked up after writing: who deletes writes the mark first and lists the creatures after it, so one of the two always sees the other
        if (await WasErasedAsync(beast.Owner, beast.MadeAt))
        {
            await RemoveAsync(beast.Id, beast.Owner);
            return false;
        }

        return true;
    }

    /// <summary>Gives a creature another name, which it has in the meadow where it was given.</summary>
    /// <param name="meadow">A hash of that meadow.</param>
    /// <returns>The creature as it is now, or null when it isn't this person's or is gone.</returns>
    public async Task<Beast?> RenameAsync(string id, string who, string name, string meadow)
    {
        if (await ReadAsync(id) is not { } beast || beast.Owner != who)
        {
            return null;
        }

        var renamed = beast.Named(name, meadow);
        await words.WriteAsync(FileOf(id), JsonSerializer.Serialize(renamed));

        // It may have been deleted while it was written
        if (_gone.ContainsKey(id) || await words.ReadAsync($"gone/{id}") != null)
        {
            await words.DeleteAsync(FileOf(id));
            return null;
        }

        return renamed;
    }

    /// <summary>Deletes a creature everywhere, if it is this person's.</summary>
    public async Task<bool> DeleteAsync(string id, string who)
    {
        if (await ReadAsync(id) is not { } beast || beast.Owner != who)
        {
            return false;
        }

        await RemoveAsync(id, who);
        return true;
    }

    /// <summary>Deletes whatever was written of a creature that could not be finished, also when its own file was never written.</summary>
    /// <param name="id">An id that this maker's creature was given, never one from a page.</param>
    public Task DiscardAsync(string id, string who) => RemoveAsync(id, who);

    private async Task RemoveAsync(string id, string who)
    {
        _gone[id] = true;
        await words.WriteAsync($"gone/{id}", "");
        await words.DeleteAsync(FileOf(id));
        await pictures.DeleteFolderAsync($"beasts/{id}");
        await words.DeleteAsync($"people/{who}/{id}");
        await words.DeleteAsync($"used/{id}");
    }

    /// <summary>The creatures a person made, the newest first.</summary>
    public async Task<IReadOnlyList<string>> MineAsync(string who) =>
        [.. (await words.ListAsync($"people/{who}")).OrderByDescending(e => e.At).ThenBy(e => e.Path, StringComparer.Ordinal).Select(e => Path.GetFileName(e.Path)).Where(id => !_gone.ContainsKey(id))];

    /// <summary>Deletes every creature a person made.</summary>
    /// <returns>The creatures that went.</returns>
    public async Task<IReadOnlyList<string>> EraseAsync(string who)
    {
        await words.WriteAsync($"erased/{who}", clock.GetUtcNow().ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));
        var ids = (await words.ListAsync($"people/{who}")).Select(e => Path.GetFileName(e.Path)).ToList();

        foreach (var id in ids)
        {
            await RemoveAsync(id, who);
        }

        await words.DeleteFolderAsync($"people/{who}");
        return ids;
    }

    private async Task<bool> WasErasedAsync(string who, DateTimeOffset since) =>
        await words.ReadAsync($"erased/{who}") is { } moment && long.TryParse(moment, NumberStyles.Integer, CultureInfo.InvariantCulture, out var at) && DateTimeOffset.FromUnixTimeMilliseconds(at) >= since;

    /// <summary>Which of these creatures were deleted, here or in another meadow.</summary>
    public async Task<IReadOnlyList<string>> GoneOfAsync(IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var gone = (await words.ListAsync("gone")).Select(e => Path.GetFileName(e.Path)).ToHashSet(StringComparer.Ordinal);
        return [.. ids.Where(id => _gone.ContainsKey(id) || gone.Contains(id))];
    }

    /// <summary>The creatures that live in a meadow and still exist.</summary>
    /// <param name="shipped">Creatures that come with the app, which are in no file.</param>
    /// <returns>Null for a meadow that was never written, which is another thing than one that everybody has left.</returns>
    public async Task<IReadOnlyList<Beast>?> ReadMeadowAsync(string room, IReadOnlyList<Beast>? shipped = null)
    {
        if (await words.ReadAsync(MeadowOf(room)) is not { } text)
        {
            return null;
        }

        var ids = (JsonSerializer.Deserialize<List<string>>(text) ?? []).Distinct().Take(Meadow.Most);
        return [.. (await Task.WhenAll(ids.Select(async id => shipped?.FirstOrDefault(b => b.Id == id) ?? await ReadAsync(id)))).OfType<Beast>()];
    }

    /// <summary>Writes who lives in a meadow now.</summary>
    /// <param name="living">Asked for after the turn to write has come, so that the newest list is written.</param>
    public async Task SaveMeadowAsync(string room, Func<IReadOnlyList<string>> living)
    {
        await _pen.WaitAsync();

        try
        {
            await words.WriteAsync(MeadowOf(room), JsonSerializer.Serialize(living()));
        }
        finally
        {
            _pen.Release();
        }
    }

    /// <summary>Deletes the creatures and meadows that nobody has opened for <see cref="Lifetime"/>, what is left of creatures that were never finished, and the marks nobody needs any more.</summary>
    /// <returns>How many creatures went, and how many could not be read or deleted this time. Those are tried again the next time, and the rest is cleaned all the same.</returns>
    public async Task<(int Forgotten, int Failed)> ForgetOldAsync()
    {
        var now = clock.GetUtcNow();
        var used = (await words.ListAsync("used")).ToDictionary(e => Path.GetFileName(e.Path), e => e.At);
        var (forgotten, failed) = (0, 0);

        foreach (var entry in (await words.ListAsync("beasts")).Where(e => IsOld(e.At)))
        {
            var id = Path.GetFileNameWithoutExtension(entry.Path);

            try
            {
                if (IsOld(used.GetValueOrDefault(id, DateTimeOffset.MinValue)) && await ReadAsync(id) is { } beast)
                {
                    await RemoveAsync(id, beast.Owner);
                    forgotten++;
                }
            }
            catch (Exception)
            {
                // One file that can't be read must not keep every other old creature. The caller logs how many were left
                failed++;
            }
        }

        foreach (var entry in (await words.ListAsync("meadows")).Where(e => IsOld(e.At)))
        {
            var room = Path.GetFileNameWithoutExtension(entry.Path);

            if (IsOld(used.GetValueOrDefault(room, DateTimeOffset.MinValue)))
            {
                await words.DeleteAsync(entry.Path);
                await words.DeleteAsync($"used/{room}");
            }
        }

        // A creature's own file is written last. When that failed and the rest couldn't be deleted either, pictures and a note of whose they are stay without it
        var kept = (await words.ListAsync("beasts")).Select(e => Path.GetFileNameWithoutExtension(e.Path)).ToHashSet(StringComparer.Ordinal);

        foreach (var id in (await pictures.ListAsync("beasts")).Where(e => e.At < now - LeftOverAfter).Select(e => e.Path.Split('/')).Where(p => p.Length > 2 && !kept.Contains(p[1])).Select(p => p[1]).Distinct().ToList())
        {
            await pictures.DeleteFolderAsync($"beasts/{id}");
        }

        foreach (var entry in (await words.ListAsync("people")).Where(e => e.At < now - LeftOverAfter && !kept.Contains(Path.GetFileName(e.Path))))
        {
            await words.DeleteAsync(entry.Path);
        }

        foreach (var entry in (await words.ListAsync("gone")).Concat(await words.ListAsync("erased")).Where(e => e.At < now - GoneLifetime))
        {
            await words.DeleteAsync(entry.Path);
        }

        return (forgotten, failed);

        bool IsOld(DateTimeOffset at) => at < now - Lifetime;
    }
}

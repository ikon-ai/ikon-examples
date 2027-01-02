/// <summary>A room as it is kept.</summary>
/// <param name="Authors">Whose room it is. The words are theirs, so when one of them deletes their data the room goes.</param>
public sealed record Kept(IReadOnlyList<Author> Authors, History History)
{
    /// <summary>
    /// A room that begins with a copy. The senders' words are in it, so it goes when their data goes: they keep the time they came with, and
    /// deleting even at this moment counts. It is also the opener's, who can delete it.
    /// </summary>
    public static Kept From(SentCopy copy, string opener, DateTimeOffset now) => new(Author.Join(copy.Authors, opener, now), History.Of(new Board(copy.Business, copy.WhatIf, [])));
}

/// <param name="Who">A person, hashed.</param>
/// <param name="Since">When they put something in. What they deleted before that is no reason to delete this.</param>
public sealed record Author(string Who, DateTimeOffset Since)
{
    /// <summary>The authors with one more. Who is there already stays as they are.</summary>
    public static IReadOnlyList<Author> Join(IReadOnlyList<Author> all, string who, DateTimeOffset now) => all.Any(a => a.Who == who) ? all : [.. all, new Author(who, now)];
}

/// <summary>A business that was sent as a copy.</summary>
/// <param name="Authors">Those of the room it was made in, and who sent it.</param>
public sealed record SentCopy(IReadOnlyList<Author> Authors, Business Business, WhatIf? WhatIf);

/// <summary>The app's private files, as much of them as <see cref="Cabinet"/> needs.</summary>
public interface ITree
{
    /// <returns>Null when there is no such file.</returns>
    Task<string?> ReadAsync(string path);

    Task WriteAsync(string path, string text);

    /// <summary>Deletes for good. A file that isn't there is no problem.</summary>
    Task DeleteAsync(string path);

    Task<IReadOnlyList<(string Path, DateTimeOffset At)>> ListAsync(string folder);
}

/// <summary>Keeps rooms and copies, and deletes what a person made wherever it is.</summary>
/// <remarks>
/// rooms/{room}.json and copies/{id}.json hold businesses. people/{who}/rooms.{room} and people/{who}/copies.{id} say whose they are,
/// and erased/{who} when a person deleted their data, for a room that is open at that moment and would write itself back.
/// </remarks>
public sealed class Cabinet(ITree files, TimeProvider clock)
{
    /// <summary>What nobody opened or changed for this long is deleted.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>How long the mark in erased/ is kept. It has to be longer than a room stays open.</summary>
    private static readonly TimeSpan ErasedLifetime = TimeSpan.FromDays(7);

    /// <summary>Whether a page made this room (frontend-node/src/lib/place/room.ts). Anything else could name another file.</summary>
    public static bool IsRoom(string? room) => room is { Length: 16 } && room.All(c => c is >= 'a' and <= 'z' and not ('i' or 'l' or 'o') or >= '2' and <= '9');

    // One write at a time, or an older state could be written over a newer one
    private readonly SemaphoreSlim _pen = new(1);

    private static string RoomFile(string room) => $"rooms/{room}.json";

    private static string CopyFile(string id) => $"copies/{id}.json";

    public async Task<Kept?> ReadRoomAsync(string room) => await files.ReadAsync(RoomFile(room)) is { } text ? JsonSerializer.Deserialize<Kept>(text) : null;

    /// <summary>Writes the room as it is when its turn comes.</summary>
    /// <returns>False when one of its authors deleted their data meanwhile. Then the room is gone.</returns>
    public async Task<bool> SaveRoomAsync(string room, Func<Kept?> now)
    {
        await _pen.WaitAsync();

        try
        {
            if (now() is not { } kept)
            {
                return true;
            }

            return await WriteAsync("rooms", room, kept.Authors, JsonSerializer.Serialize(kept));
        }
        finally
        {
            _pen.Release();
        }
    }

    public async Task DeleteRoomAsync(string room, IReadOnlyList<Author> authors)
    {
        await _pen.WaitAsync();

        try
        {
            await files.DeleteAsync(RoomFile(room));

            foreach (var author in authors)
            {
                await files.DeleteAsync($"people/{author.Who}/rooms.{room}");
            }
        }
        finally
        {
            _pen.Release();
        }
    }

    /// <returns>False when one of its authors deleted their data meanwhile. Then there is no copy.</returns>
    public Task<bool> SendCopyAsync(string id, SentCopy copy) => WriteAsync("copies", id, copy.Authors, JsonSerializer.Serialize(copy));

    /// <summary>Opens a copy, which also keeps it for longer.</summary>
    public async Task<SentCopy?> ReadCopyAsync(string id) =>
        await files.ReadAsync(CopyFile(id)) is { } text && JsonSerializer.Deserialize<SentCopy>(text) is { } copy && await WriteAsync("copies", id, copy.Authors, text) ? copy : null;

    /// <summary>Writes a file and whose it is, unless one of them deleted their data since.</summary>
    private async Task<bool> WriteAsync(string folder, string id, IReadOnlyList<Author> authors, string text)
    {
        foreach (var author in authors)
        {
            await files.WriteAsync($"people/{author.Who}/{folder}.{id}", "");
        }

        await files.WriteAsync($"{folder}/{id}.json", text);

        // Looked up after writing: who deletes writes this mark first and lists the files after it, so one of the two always sees the other
        foreach (var author in authors)
        {
            if (await files.ReadAsync($"erased/{author.Who}") is { } moment && DateTimeOffset.Parse(moment, CultureInfo.InvariantCulture) > author.Since)
            {
                await files.DeleteAsync($"{folder}/{id}.json");

                foreach (var one in authors)
                {
                    await files.DeleteAsync($"people/{one.Who}/{folder}.{id}");
                }

                return false;
            }
        }

        return true;
    }

    /// <summary>Deletes every room and copy a person made. It can be run again when it was cut short.</summary>
    public async Task EraseAsync(string who)
    {
        await files.WriteAsync($"erased/{who}", clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));

        foreach (var (path, _) in await files.ListAsync($"people/{who}"))
        {
            var name = path[(path.LastIndexOf('/') + 1)..];
            var at = name.IndexOf('.', StringComparison.Ordinal);

            if (at > 0)
            {
                await files.DeleteAsync($"{name[..at]}/{name[(at + 1)..]}.json");
            }

            await files.DeleteAsync(path);
        }
    }

    /// <summary>Deletes what nobody has used for <see cref="Lifetime"/>.</summary>
    /// <returns>How many rooms and copies.</returns>
    public async Task<int> ForgetOldAsync()
    {
        var now = clock.GetUtcNow();
        var old = (await files.ListAsync("rooms")).Concat(await files.ListAsync("copies")).Where(f => now - f.At > Lifetime).ToList();

        foreach (var (path, _) in old)
        {
            await files.DeleteAsync(path);
        }

        foreach (var (path, _) in (await files.ListAsync("erased")).Where(f => now - f.At > ErasedLifetime).Concat((await files.ListAsync("people")).Where(f => now - f.At > Lifetime * 2)))
        {
            await files.DeleteAsync(path);
        }

        return old.Count;
    }
}

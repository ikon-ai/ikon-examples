using Strokes = System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<int>>;

/// <summary>What a person takes along from a game, by their own press: a riddle about themselves that anybody with the link can try.</summary>
/// <param name="Owner">Whose card it is, as a hash of the user id.</param>
/// <param name="Tell">What gave them away. Empty when nothing did.</param>
public sealed record Card(string Id, string Owner, string Name, int Color, Strokes Face, Duel Duel, int Fooled, int Judged, string Tell)
{
    public static bool IsId(string id) => id.Length == 24 && id.All(char.IsAsciiHexDigitLower);
}

/// <summary>The app's private files, as much of them as <see cref="Cards"/> needs.</summary>
public interface ITree
{
    /// <returns>Null when there is no such file.</returns>
    Task<string?> ReadAsync(string path);

    Task WriteAsync(string path, string text);

    /// <summary>Deletes for good. A file that isn't there is no problem.</summary>
    Task DeleteAsync(string path);

    Task DeleteFolderAsync(string folder);

    Task<IReadOnlyList<Entry>> ListAsync(string folder);
}

/// <param name="At">When it was last written.</param>
public sealed record Entry(string Path, DateTimeOffset At);

/// <summary>
/// Keeps the cards, which are all that outlives a room. Somebody can delete their data on one page while a game with their lines is still open on another,
/// so that leaves a mark, and whoever writes a card looks for marks afterwards.
/// </summary>
/// <remarks>cards/{id}.json is a card, people/{owner}/{id} says whose, used/{id} when it was last opened, and erased/{owner}/{moment} is a mark.</remarks>
public sealed class Cards(ITree files, TimeProvider clock)
{
    /// <summary>What nobody has opened for this long is deleted.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>Longer than a room stays open.</summary>
    private static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(7);

    private static string FileOf(string id) => $"cards/{id}.json";

    /// <param name="since">When the person sat down. Everything on the card is from after that.</param>
    /// <returns>Whether it was kept. It isn't when the person has deleted their data since.</returns>
    public async Task<bool> KeepAsync(Card card, DateTimeOffset since)
    {
        await files.WriteAsync($"people/{card.Owner}/{card.Id}", "");
        await files.WriteAsync(FileOf(card.Id), JsonSerializer.Serialize(card));

        // Looked up after writing: deleting leaves the mark first and lists the cards after that, so one of the two always sees the other
        if ((await files.ListAsync($"erased/{card.Owner}")).All(e => long.Parse(Path.GetFileName(e.Path), CultureInfo.InvariantCulture) < since.ToUnixTimeMilliseconds()))
        {
            return true;
        }

        await DeleteAsync(card);
        return false;
    }

    /// <summary>Finds a card that somebody opens, which keeps it from being forgotten.</summary>
    public async Task<Card?> OpenAsync(string id)
    {
        if (!Card.IsId(id) || await files.ReadAsync(FileOf(id)) is not { } text)
        {
            return null;
        }

        await files.WriteAsync($"used/{id}", "");
        return JsonSerializer.Deserialize<Card>(text);
    }

    public Task DeleteAsync(Card card) => DeleteAsync(card.Owner, card.Id);

    /// <summary>Deletes everything that is kept about a person.</summary>
    public async Task EraseAsync(string owner)
    {
        await files.WriteAsync($"erased/{owner}/{clock.GetUtcNow().ToUnixTimeMilliseconds()}", "");

        foreach (var entry in await files.ListAsync($"people/{owner}"))
        {
            await DeleteAsync(owner, Path.GetFileName(entry.Path));
        }

        await files.DeleteFolderAsync($"people/{owner}");
    }

    /// <returns>How many cards were deleted because nobody had opened them for <see cref="Lifetime"/>.</returns>
    public async Task<int> ForgetOldAsync()
    {
        var now = clock.GetUtcNow();
        var used = (await files.ListAsync("used")).ToDictionary(e => Path.GetFileName(e.Path), e => e.At);
        var kept = new HashSet<string>();
        var forgotten = 0;

        foreach (var entry in await files.ListAsync("cards"))
        {
            var id = Path.GetFileNameWithoutExtension(entry.Path);

            if (entry.At < now - Lifetime && used.GetValueOrDefault(id, DateTimeOffset.MinValue) < now - Lifetime)
            {
                await files.DeleteAsync(entry.Path);
                forgotten++;
            }
            else
            {
                kept.Add(id);
            }
        }

        // A card that is being written has its trace a moment before itself
        var traces = (await files.ListAsync("people")).Concat(await files.ListAsync("used")).Where(e => !kept.Contains(Path.GetFileName(e.Path)) && e.At < now - TimeSpan.FromDays(1))
            .Concat((await files.ListAsync("erased")).Where(e => e.At < now - MarkLifetime));

        foreach (var entry in traces.ToList())
        {
            await files.DeleteAsync(entry.Path);
        }

        return forgotten;
    }

    private async Task DeleteAsync(string owner, string id)
    {
        await files.DeleteAsync(FileOf(id));
        await files.DeleteAsync($"used/{id}");
        await files.DeleteAsync($"people/{owner}/{id}");
    }
}

// What the app keeps:
//   signed_card       a card, its three keys and its song as text. Whose: the maker.
//   signed_signature  what one person put on a card. Whose: the signer.
//   signed_use        how many cards and songs one person made on a day, and how much of theirs was checked. Whose: that person.
//   cards/<card>/     private files: the pictures of the front, the photos and the songs.
public partial class SignedApp
{
    private const string Folder = "cards";
    private const int MostCardsADay = 10;
    private const int MostSongsADay = 12;

    // Enough for a table where many people sign on one phone
    private const int MostChecksADay = 1500;
    private const int ChecksAtOnce = 25;

    private readonly ClientReactive<IReadOnlyList<Kept>> _shelf = new([]);
    private readonly ConcurrentDictionary<string, bool> _unsaved = new();
    private static readonly TimeSpan[] SaveAgainAfter = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(1)];
    private readonly SemaphoreSlim _saving = new(1, 1);

    /// <summary>The secret halves of the three links.</summary>
    /// <param name="Make">For the maker, who may do everything.</param>
    /// <param name="Sign">For those who sign. It can't open the card.</param>
    /// <param name="Gift">For whom the card is for. It shows nothing before the card is given.</param>
    private sealed record Keys(string Make, string Sign, string Gift);

    /// <summary>A card of somebody who comes back to the first page.</summary>
    private sealed record Kept(string Id, string Key, string Name);

    private sealed record CardRow(string UserId, string Make, string Sign, string Gift, string Card);

    private sealed record SignatureRow(string Body, byte[] Ink);

    private async Task<DbConnection> OpenDatabaseAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenDatabaseAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS signed_card (id text PRIMARY KEY, user_id text NOT NULL, make_key text NOT NULL, sign_key text NOT NULL, gift_key text NOT NULL, card jsonb NOT NULL, name text NOT NULL DEFAULT '', given timestamptz, at timestamptz NOT NULL DEFAULT now(), changed timestamptz NOT NULL DEFAULT now());
            CREATE INDEX IF NOT EXISTS signed_card_user ON signed_card (user_id, at DESC);
            CREATE TABLE IF NOT EXISTS signed_signature (card text NOT NULL, id text NOT NULL, user_id text NOT NULL, body jsonb NOT NULL, ink bytea NOT NULL, PRIMARY KEY (card, id));
            CREATE INDEX IF NOT EXISTS signed_signature_user ON signed_signature (user_id);
            CREATE TABLE IF NOT EXISTS signed_use (user_id text NOT NULL, day date NOT NULL, kind text NOT NULL, count int NOT NULL, PRIMARY KEY (user_id, day, kind));
            """);
    }

    /// <summary>Makes an empty card and opens it with the maker's link.</summary>
    private async Task CreateAsync()
    {
        var (id, keys, userId) = (NewId(), new Keys(NewId(24), NewId(24), NewId(24)), ReactiveScope.UserId);
        await CountUseAsync(userId, "card", MostCardsADay, "That's enough cards for one day. Come back tomorrow.");
        await using var db = await OpenDatabaseAsync();
        await db.ExecuteAsync("INSERT INTO signed_card (id, user_id, make_key, sign_key, gift_key, card) VALUES (@id, @userId, @Make, @Sign, @Gift, @card::jsonb)",
            new { id, userId, keys.Make, keys.Sign, keys.Gift, card = JsonSerializer.Serialize(new Card(id, userId)) });
        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { card = id, key = keys.Make }));
    }

    /// <summary>Counts what a person makes in a day. The count is kept with the person and not with the card, so that deleting a card doesn't give another one.</summary>
    /// <exception cref="UserException">It is enough for today.</exception>
    private async Task CountUseAsync(string userId, string kind, int most, string enough, int by = 1)
    {
        await using var db = await OpenDatabaseAsync();
        var count = await db.ExecuteScalarAsync<int>("INSERT INTO signed_use (user_id, day, kind, count) VALUES (@userId, current_date, @kind, @by) ON CONFLICT (user_id, day, kind) DO UPDATE SET count = signed_use.count + @by RETURNING count", new { userId, kind, by });

        if (count > most)
        {
            throw new UserException(enough);
        }
    }

    /// <summary>Counts something that a model has to check for a person.</summary>
    /// <exception cref="UserException">It is enough for today.</exception>
    private Task UseCheckAsync(string userId) =>
        _checks.UseAsync(userId, id => CountUseAsync(id, "check", MostChecksADay, "That's as much as one person can put on cards in a day. Come back tomorrow.", by: ChecksAtOnce));

    private async Task LoadShelfAsync(int client, string userId)
    {
        try
        {
            await using var db = await OpenDatabaseAsync();
            var rows = await db.QueryAsync<Kept>("SELECT id AS Id, make_key AS Key, name AS Name FROM signed_card WHERE user_id = @userId AND name <> '' ORDER BY changed DESC LIMIT 50", new { userId });
            _shelf.SetFor(client, [.. rows]);
        }
        catch (Exception e)
        {
            // The first page works without them
            Log.Instance.Warning($"The cards of user {userId} could not be read: {e.Message}");
        }
    }

    private async Task<(Card, Keys)?> LoadAsync(string id)
    {
        await using var db = await OpenDatabaseAsync();
        var row = await db.QueryFirstOrDefaultAsync<CardRow>("SELECT user_id AS UserId, make_key AS Make, sign_key AS Sign, gift_key AS Gift, card::text AS Card FROM signed_card WHERE id = @id", new { id });

        if (row == null || JsonSerializer.Deserialize<Card>(row.Card) is not { } card)
        {
            return null;
        }

        var signatures = await db.QueryAsync<SignatureRow>("SELECT body::text AS Body, ink AS Ink FROM signed_signature WHERE card = @id", new { id });
        return (card with { Signatures = [.. signatures.Select(s => JsonSerializer.Deserialize<Signature>(s.Body)! with { Ink = s.Ink }).OrderBy(s => s.Number)] }, new Keys(row.Make, row.Sign, row.Gift));
    }

    /// <summary>Saves the card without its signatures.</summary>
    private Task SaveCardAsync() => SaveUntilDoneAsync("The front or the song", SaveCardOnceAsync);

    private Task SaveCardOnceAsync() => SaveAsync((db, card) => db.ExecuteAsync("UPDATE signed_card SET card = @json::jsonb, name = @name, given = @GiveAt, changed = now() WHERE id = @Id",
        new { json = JsonSerializer.Serialize(card with { Signatures = [] }), name = card.Front?.Name ?? "", card.GiveAt, card.Id }));

    private Task AddSignatureAsync(string id) => SaveAsync(async (db, card) =>
    {
        if (card.Find(id) is { } s)
        {
            await db.ExecuteAsync("INSERT INTO signed_signature (card, id, user_id, body, ink) VALUES (@card, @id, @UserId, @body::jsonb, @Ink)", new { card = card.Id, id, s.UserId, body = JsonSerializer.Serialize(s with { Ink = [] }), s.Ink });
        }
    });

    /// <summary>
    /// Saves a signature that has changed. A hundred people write at once, so whoever comes first saves what all of them changed meanwhile.
    /// It only updates, so that a signature that was erased meanwhile doesn't come back.
    /// </summary>
    private Task SaveSignatureAsync(string id)
    {
        _unsaved[id] = true;
        return SaveUntilDoneAsync("A signature", SaveChangedAsync);
    }

    /// <summary>Saves now. When the database doesn't take it, nobody waits, and it is tried again for a while. Each try saves what is on the card by then.</summary>
    /// <param name="what">What is saved, for the log.</param>
    private async Task SaveUntilDoneAsync(string what, Func<Task> save)
    {
        try
        {
            await save();
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"{what} of card {CardId} was not saved, and is saved again: {e.Message}");
            SaveAgainAsync(what, save).ObserveInBackground();
        }
    }

    private async Task SaveAgainAsync(string what, Func<Task> save)
    {
        await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(5), "saving a card again");

        if (await Again.TryAsync(save, SaveAgainAfter) is { } failure)
        {
            Log.Instance.Error($"{what} of card {CardId} was not saved: {failure}");
        }
    }

    private Task SaveChangedAsync()
    {
        return SaveAsync(async (db, card) =>
        {
            var ids = _unsaved.Keys.Where(k => _unsaved.TryRemove(k, out _)).ToList();

            if (ids.Count == 0)
            {
                return;
            }

            var sql = new StringBuilder("UPDATE signed_card SET changed = now() WHERE id = @card;");
            var values = new DynamicParameters(new { card = card.Id });

            foreach (var (i, one) in ids.Index())
            {
                values.Add($"id{i}", one);

                if (card.Find(one) is not { } s)
                {
                    sql.Append(CultureInfo.InvariantCulture, $"DELETE FROM signed_signature WHERE card = @card AND id = @id{i};");
                    continue;
                }

                sql.Append(CultureInfo.InvariantCulture, $"UPDATE signed_signature SET body = @body{i}::jsonb, ink = @ink{i} WHERE card = @card AND id = @id{i};");
                values.Add($"body{i}", JsonSerializer.Serialize(s with { Ink = [] }));
                values.Add($"ink{i}", s.Ink);
            }

            try
            {
                await db.ExecuteAsync(sql.ToString(), values);
            }
            catch
            {
                ids.ForEach(one => _unsaved[one] = true);
                throw;
            }
        });
    }

    /// <summary>Saves one thing after the other, each time as it is by then.</summary>
    private async Task SaveAsync(Func<DbConnection, Card, Task> save)
    {
        await _saving.WaitAsync();

        try
        {
            if (_card is { } card)
            {
                await using var db = await OpenDatabaseAsync();
                await save(db, card);
            }
        }
        finally
        {
            _saving.Release();
        }
    }

    private string FileOf(string name) => $"{Folder}/{CardId}/{name}";

    /// <summary>Forgets a file that nothing on the card needs any more.</summary>
    private async Task ForgetFileAsync(string name)
    {
        if (name.Length == 0)
        {
            return;
        }

        try
        {
            await app.Files.Private.DeleteAsync(FileOf(name), permanently: true);
        }
        catch (Exception e)
        {
            // The daily clean-up finds files that nothing needs
            Log.Instance.Warning($"File {name} of card {CardId} was not deleted: {e.Message}");
        }
    }
}

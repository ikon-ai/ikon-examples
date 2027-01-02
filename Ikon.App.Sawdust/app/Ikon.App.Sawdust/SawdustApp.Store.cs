// What the app keeps:
//   sawdust_workshop  a workshop as one row, written whole: it is small, and a floor whose pieces and stock were saved at
//                     different moments would be wrong. Whose: the person who first changed something in it.
//   sawdust_used      how much of what costs money a person has used today. Whose: that person's.
public partial class SawdustApp
{
    private const int SecondsBetweenSaves = 20;
    private static readonly JsonSerializerOptions StoreJson = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly SemaphoreSlim _saving = new(1, 1);

    private sealed record WorkshopRow(string Factory, string? OwnerId);

    // A workshop gets a row only once a person has changed something in it, so a page that is only opened leaves nothing
    private bool _isKept;
    private bool _isStored;

    // Who started the workshop, and so who may delete it
    [ServerOnly]
    private readonly Reactive<string?> _owner = new(null);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS sawdust_workshop (room text PRIMARY KEY, factory jsonb NOT NULL, saved_at timestamptz NOT NULL);
            ALTER TABLE sawdust_workshop ADD COLUMN IF NOT EXISTS owner_id text;
            CREATE TABLE IF NOT EXISTS sawdust_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            """);
    }

    /// <returns>False for a workshop that nobody has changed yet.</returns>
    private async Task<bool> LoadAsync()
    {
        await using var db = await OpenAsync();

        if (await db.QueryFirstOrDefaultAsync<WorkshopRow>("SELECT factory::text AS Factory, owner_id AS OwnerId FROM sawdust_workshop WHERE room = @Room", new { Room }) is not { } saved)
        {
            return false;
        }

        // A workshop from before workshops had an owner holds names that nothing checked, and nobody could delete it
        if (saved.OwnerId == null)
        {
            await db.ExecuteAsync("DELETE FROM sawdust_workshop WHERE room = @Room AND owner_id IS NULL", new { Room });
            return false;
        }

        _factory.Value = JsonSerializer.Deserialize<Factory>(saved.Factory, StoreJson)!;
        _owner.Value = saved.OwnerId;
        _isKept = _isStored = true;
        return true;
    }

    private async Task SaveAsync()
    {
        if (Room.Length == 0 || !_isKept)
        {
            return;
        }

        await _saving.WaitAsync();

        try
        {
            // Looked at again now: the workshop may have been deleted while this save waited, and a row written then would have no owner
            if (!_isKept || _owner.Value is not { } owner)
            {
                return;
            }

            // Read while holding _saving, so that the last save writes the newest workshop
            var factory = JsonSerializer.Serialize(_factory.Value, StoreJson);
            await using var db = await OpenAsync();

            if (!_isStored)
            {
                await db.ExecuteAsync("INSERT INTO sawdust_workshop (room, factory, saved_at, owner_id) VALUES (@Room, @factory::jsonb, now(), @owner) ON CONFLICT (room) DO NOTHING", new { Room, factory, owner });
                _isStored = true;
            }
            else if (await db.ExecuteAsync("UPDATE sawdust_workshop SET factory = @factory::jsonb, saved_at = now() WHERE room = @Room", new { Room, factory }) == 0)
            {
                // Its owner deleted it from another page, or it was left for too long. A save must not bring it back
                Forget();
            }
        }
        catch (Exception e)
        {
            // The next save writes everything again
            Log.Instance.Warning($"Workshop {RoomTag} was not saved: {e.GetType().Name}");
        }
        finally
        {
            _saving.Release();
        }
    }

    private async Task DeleteRoomAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM sawdust_workshop WHERE room = @Room", new { Room });
    }

    /// <summary>Puts a new workshop in the place of one that was deleted.</summary>
    private void Forget()
    {
        lock (_gate)
        {
            Interlocked.Increment(ref _deletions);
            _plan.Cancel();
            _isKept = _isStored = false;
            _owner.Value = null;
            _factory.Value = Rules.Opening;
            _latest.Value = null;
            _purchase.Value = null;
            _proposal.Value = OpeningProposal();
            _planning.Value = false;
            _ready.Value = Simulation.Forecast(_factory.Value);
        }
    }

    /// <summary>Counts one more of what costs money, in one statement.</summary>
    /// <returns>How many the person has used today, this one included.</returns>
    private async Task<int> UseAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO sawdust_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = sawdust_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what) => Limits.WhyNot(what, await UseAsync(userId, what));

    /// <returns>Why the desk does not listen to the person today, or null. Counts nothing.</returns>
    private async Task<string?> WhyNoDeskAsync(string userId)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstOrDefaultAsync<int>("SELECT used FROM sawdust_used WHERE user_id = @userId AND day = @day AND what = @what",
            new { userId, day = Today, what = nameof(Costly.Desk) });
        return Limits.WhyNot(Costly.Desk, used + 1);
    }

    /// <summary>Deletes the workshops that a person started. Workshops that others started stay, with what the person did in them.</summary>
    /// <param name="withCounts">False keeps today's counts, so that deleting does not begin the day again.</param>
    private async Task EraseAsync(string userId, bool withCounts)
    {
        await CreateTablesAsync();
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM sawdust_workshop WHERE owner_id = @userId", new { userId });

        if (withCounts)
        {
            await db.ExecuteAsync("DELETE FROM sawdust_used WHERE user_id = @userId", new { userId });
        }
    }

    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => EraseAsync(args.UserId, withCounts: true);

    /// <summary>Deletes the workshops that nobody has opened for 90 days.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await CreateTablesAsync();
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM sawdust_used WHERE day < current_date - 1");
        var count = await db.ExecuteAsync("DELETE FROM sawdust_workshop WHERE saved_at < @before", new { before = Limits.LeftBefore(DateTime.UtcNow) });

        // Workshops from before workshops had an owner hold names that nothing checked, and nobody could delete them. A workshop gets
        // its owner with its first row now, so this finds something only once
        var ownerless = await db.ExecuteAsync("DELETE FROM sawdust_workshop WHERE owner_id IS NULL");

        if (ownerless > 0)
        {
            Log.Instance.Info($"{ownerless} workshops from before workshops had an owner were deleted");
        }

        if (count > 0)
        {
            Log.Instance.Info($"{count} workshops that nobody opened for {Limits.DaysKept} days were deleted");
        }
    }
}

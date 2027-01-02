// What the app keeps:
//   contrail_pilot    what somebody is called, how they want to hear the radio, and how many landings and jobs they have done. Whose: that person's.
//   contrail_drawing  a drawing with its strokes, its title, how good the check found it and whether strangers may see it. Whose: the one who kept it.
//                     drawn_by says who drew each stroke, so that the strokes of somebody who is deleted leave the drawings of others.
//   contrail_used     how often somebody has used today what costs money. It names nobody: the count is kept under Use.KeyOf, which can't be turned back
//                     into a user id, and is deleted after a day. Deleting one's data leaves it, because a new day's worth for every deletion would make the limits useless.
// What nobody has used for 90 days is deleted.
public partial class ContrailApp
{
    private sealed record Habits(string Name, bool IsMuted, string Language, int Landings, int Jobs);

    private sealed record DrawingRow(string Id, string UserId, string Name, string Title, byte[] Strokes);

    private static readonly Habits NewPilot = new("", false, "", 0, 0);

    private const int NamesPerDay = 30;

    private readonly ClientReactive<bool> _isMuted = new(false);
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string?> _nameTrouble = new(null);
    private readonly ClientReactive<bool> _isErased = new(false);
    private readonly ClientReactive<string?> _checkedName = new(null);
    private readonly ConcurrentDictionary<string, double> _erasedAt = new();
    private readonly Allowance _names = new(10, TimeSpan.FromHours(1));

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();

        // contrail_use held the same counts under the user id. Nothing reads it, and what names a person is not kept without a use
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS contrail_pilot (
                user_id text PRIMARY KEY, name text NOT NULL DEFAULT '', is_muted boolean NOT NULL DEFAULT false, language text NOT NULL DEFAULT '',
                landings integer NOT NULL DEFAULT 0, jobs integer NOT NULL DEFAULT 0, used_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS contrail_drawing (
                id text PRIMARY KEY, user_id text NOT NULL, name text NOT NULL, title text NOT NULL, strokes bytea NOT NULL,
                drawn_by text[] NOT NULL, score integer NOT NULL, may_hang boolean NOT NULL DEFAULT false, at timestamptz NOT NULL DEFAULT now(),
                opened_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS contrail_used (
                who text NOT NULL, what text NOT NULL, day date NOT NULL, count integer NOT NULL, PRIMARY KEY (who, what, day));
            DROP TABLE IF EXISTS contrail_use;
            CREATE INDEX IF NOT EXISTS contrail_drawing_at ON contrail_drawing (at);
            """);
    }

    private async Task<Habits> LoadHabitsAsync(string userId)
    {
        try
        {
            await using var db = await OpenAsync();
            return await db.QueryFirstOrDefaultAsync<Habits>("UPDATE contrail_pilot SET used_at = now() WHERE user_id = @userId RETURNING name AS Name, is_muted AS IsMuted, language AS Language, landings AS Landings, jobs AS Jobs", new { userId }) ?? NewPilot;
        }
        catch (Exception e)
        {
            // The flight goes on under a callsign
            Log.Instance.Warning($"The habits of user {userId} could not be read: {e.Message}");
            return NewPilot;
        }
    }

    /// <summary>Counts one more use of something that costs money, unless the person has had enough of it today in all skies together.</summary>
    private async Task<bool> MayUseAsync(string userId, string what, int mostADay)
    {
        try
        {
            var day = Today;
            await using var db = await OpenAsync();
            return await db.ExecuteAsync("""
                INSERT INTO contrail_used (who, what, day, count) VALUES (@who, @what, @day, 1)
                ON CONFLICT (who, what, day) DO UPDATE SET count = contrail_used.count + 1 WHERE contrail_used.count < @mostADay
                """, new { who = Use.KeyOf(userId, day), what, day, mostADay }) > 0;
        }
        catch (Exception e)
        {
            // The limits in memory still hold
            Log.Instance.Warning($"The use of {what} by user {userId} was not counted: {e.Message}");
            return true;
        }
    }

    /// <summary>Changes one thing about a pilot and leaves the rest as it was.</summary>
    private async Task SaveHabitsAsync(string userId, string? name = null, bool? isMuted = null, string? language = null, int landings = 0, int jobs = 0)
    {
        try
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync("""
                INSERT INTO contrail_pilot (user_id, name, is_muted, language, landings, jobs)
                VALUES (@userId, COALESCE(@name::text, ''), COALESCE(@isMuted::boolean, false), COALESCE(@language::text, ''), @landings, @jobs)
                ON CONFLICT (user_id) DO UPDATE SET name = COALESCE(@name::text, contrail_pilot.name), is_muted = COALESCE(@isMuted::boolean, contrail_pilot.is_muted),
                    language = COALESCE(@language::text, contrail_pilot.language), landings = contrail_pilot.landings + @landings, jobs = contrail_pilot.jobs + @jobs, used_at = now()
                """, new { userId, name, isMuted, language, landings, jobs });
        }
        catch (Exception e)
        {
            // It holds for this flight all the same
            Log.Instance.Warning($"A habit of user {userId} was not kept: {e.Message}");
        }
    }

    private void CountLanding(Pilot pilot, Touchdown touchdown)
    {
        Log.Instance.Info($"Pilot {pilot.Id} landed at {touchdown.Airfield?.Name ?? "no airfield"}: {touchdown.Grade}, {touchdown.Sink:0.0} m/s down, {touchdown.Bounces} bounces");
        SaveHabitsAsync(pilot.UserId, landings: 1).ObserveInBackground();
    }

    private void CountJob(Pilot pilot, JobKind kind)
    {
        Log.Instance.Info($"Pilot {pilot.Id} finished the job {kind}");
        SaveHabitsAsync(pilot.UserId, jobs: 1).ObserveInBackground();
    }

    /// <summary>Gives the pilot a name of their own. Strangers see it only after it was checked.</summary>
    private async Task RenameAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var (name, askedAt) = (Callsign.Clean(_nameDraft.Value), Now);

        // Enter and leaving the field both come here
        if (name == _checkedName.Value)
        {
            return;
        }

        _nameTrouble.Value = null;

        if (name.Length < 2 || name == _flight.Value?.Name)
        {
            return;
        }

        if (!_names.Take(userId, DateTimeOffset.UtcNow))
        {
            _nameTrouble.Value = "You can't change your name again this hour. Try again later.";
            return;
        }

        if (!await MayUseAsync(userId, "names", NamesPerDay))
        {
            _nameTrouble.Value = "You can't change your name again today. Try again tomorrow.";
            return;
        }

        bool isFit;
        _checkedName.Value = name;

        try
        {
            isFit = await IsFitAsync("The name", name);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The name of user {userId} could not be checked: {e.Message}");
            _nameTrouble.Value = "The name could not be checked. Try again.";
            return;
        }
        finally
        {
            if (_checkedName.Value == name)
            {
                _checkedName.Value = null;
            }
        }

        // A newer name is being checked, or nothing of this person may be kept any more
        if (_checkedName.Value != null || IsErasedSince(userId, askedAt))
        {
            return;
        }

        if (!isFit)
        {
            _nameTrouble.Value = "Choose another name, please.";
            return;
        }

        lock (_gate)
        {
            // Two pilots with one name would mix up the radio
            if (_sky.Pilots.Any(p => p.Id != client && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) || ComputerRounds.All.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                _nameTrouble.Value = "Somebody up here has that name already.";
                return;
            }

            if (_sky.Find(client) is { } pilot)
            {
                pilot.Name = name;
                Show(pilot);
                ShowPeople();
            }
        }

        await SaveHabitsAsync(userId, name: name);
    }

    private async Task MuteAsync(bool isMuted)
    {
        _isMuted.Value = isMuted;

        if (_receivers.TryGetValue(ReactiveScope.ClientId, out var receiver))
        {
            receiver.IsMuted = isMuted;

            if (isMuted)
            {
                receiver.Voice?.Stop();
            }
        }

        await SaveHabitsAsync(ReactiveScope.UserId, isMuted: isMuted);
    }

    private async Task SaveDrawingAsync(string id, string userId, string name, string title, IReadOnlyList<Stroke> drawn, int score)
    {
        var (strokes, drawnBy) = (Drawing.ToBytes([.. drawn.Select(s => s.Dots)]), drawn.Select(s => s.By).ToArray());
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO contrail_drawing (id, user_id, name, title, strokes, drawn_by, score) VALUES (@id, @userId, @name, @title, @strokes, @drawnBy, @score)", new { id, userId, name, title, strokes, drawnBy, score });
    }

    private async Task SaveMayHangAsync(string id, string userId, bool mayHang)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("UPDATE contrail_drawing SET may_hang = @mayHang WHERE id = @id AND user_id = @userId", new { id, userId, mayHang });
    }

    private async Task<DrawingRow?> FindDrawingAsync(string id)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<DrawingRow>("UPDATE contrail_drawing SET opened_at = now() WHERE id = @id RETURNING id AS Id, user_id AS UserId, name AS Name, title AS Title, strokes AS Strokes", new { id });
    }

    /// <summary>The drawings of the day before that the check liked best, one from each pilot who lets theirs hang.</summary>
    private async Task<IEnumerable<DrawingRow>> BestOfYesterdayAsync(int count)
    {
        await using var db = await OpenAsync();
        return await db.QueryAsync<DrawingRow>("""
            SELECT Id, UserId, Name, Title, Strokes FROM (
                SELECT DISTINCT ON (user_id) id AS Id, user_id AS UserId, name AS Name, title AS Title, strokes AS Strokes, score AS Score
                FROM contrail_drawing WHERE at >= @from AND at < @to AND score >= 4 AND may_hang ORDER BY user_id, score DESC) best
            ORDER BY Score DESC LIMIT @count
            """, new { from = DateTime.UtcNow.Date.AddDays(-1), to = DateTime.UtcNow.Date, count });
    }

    // ---------- deleting ----------

    /// <summary>Deletes everything the app keeps about the one who pressed, at once. It works for guests too, whom the platform's own deletion of accounts does not know.</summary>
    private async Task DeleteMyDataAsync()
    {
        OnlyHumansAct.Require("delete data");
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        _erasedAt[userId] = Now;
        await EraseAsync(userId);
        await app.EraseUserStateAsync(userId);

        lock (_gate)
        {
            foreach (var pilot in _sky.Pilots.Where(p => p.UserId == userId))
            {
                pilot.Name = Callsign.For(pilot.Color, pilot.Id);
                pilot.Trail.Clear();
                Show(pilot);
            }

            ShowPeople();
            _nameDraft.Value = _sky.NameOf(client);
        }

        if (_receivers.TryGetValue(client, out var receiver))
        {
            receiver.IsMuted = false;

            lock (receiver.Gate)
            {
                receiver.Talk.Clear();
            }
        }

        _isMuted.Value = false;
        _nameTrouble.Value = null;
        _isErased.Value = true;
    }

    private bool IsErasedSince(string userId, double moment) => _erasedAt.TryGetValue(userId, out var at) && at >= moment;

    /// <summary>Deletes the rows of a person, and their strokes from the drawings of others. Safe to repeat.</summary>
    private async Task EraseAsync(string userId)
    {
        await using var db = await OpenAsync();
        await using var all = await db.BeginTransactionAsync();
        var pages = (await db.QueryAsync<Album.Page>("SELECT id AS Id, user_id AS UserId, strokes AS Strokes, drawn_by AS DrawnBy FROM contrail_drawing WHERE user_id = @userId OR @userId = ANY(drawn_by) FOR UPDATE", new { userId }, all)).ToList();

        foreach (var page in pages)
        {
            if (Album.Without(page, userId) is { } left)
            {
                // Nobody has checked what is left, so it hangs for strangers no more
                await db.ExecuteAsync("UPDATE contrail_drawing SET strokes = @Strokes, drawn_by = @DrawnBy, may_hang = false WHERE id = @Id", left, all);
            }
            else
            {
                await db.ExecuteAsync("DELETE FROM contrail_drawing WHERE id = @Id", page, all);
            }
        }

        // The day's counts in contrail_used stay. They are not kept under the user id, and deleting them would give the person the day again
        await db.ExecuteAsync("DELETE FROM contrail_pilot WHERE user_id = @userId", new { userId }, all);
        await all.CommitAsync();
    }

    [Scheduled(Daily = "04:10", TimeZone = "UTC")]
    public async Task DeleteUnusedAsync()
    {
        await using var db = await OpenAsync();
        var before = DateTime.UtcNow - Album.KeepsUnused;
        var drawings = await db.ExecuteAsync("DELETE FROM contrail_drawing WHERE opened_at < @before", new { before });
        var pilots = await db.ExecuteAsync("DELETE FROM contrail_pilot WHERE used_at < @before", new { before });

        await db.ExecuteAsync("DELETE FROM contrail_used WHERE day < @today", new { today = Today });

        if (drawings + pilots > 0)
        {
            Log.Instance.Info($"Deleted {drawings} drawings and {pilots} pilots that nobody had used for {Album.KeepsUnused.Days} days");
        }
    }
}

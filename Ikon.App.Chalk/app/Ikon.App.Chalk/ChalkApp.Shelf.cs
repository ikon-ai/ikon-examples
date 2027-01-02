/// <summary>A lesson on somebody's shelf.</summary>
/// <param name="IsDue">Whether it is time to ask about it again.</param>
/// <param name="IsMine">Whether this person asked for it. Deleting it then deletes it for everybody.</param>
public sealed record Kept(string Id, string Title, bool IsDue, bool IsMine);

// A lesson is kept for the person who asked for it. Its link opens it for anybody, who can keep it too.
public partial class ChalkApp
{
    private const int MostShown = 24;

    /// <summary>The lessons that come with the app, in private/ready, in the order they are shown.</summary>
    private static readonly string[] ReadyLessons = ["sky", "moon", "seesaw"];

    // How many days after a lesson, and after each time it was remembered, the teacher asks about it
    private static readonly int[] DaysUntilAsked = [2, 7, 30];

    private sealed record LessonRow(string Lesson);

    private sealed record KeptRow(string Id, string Title, string Level, string Folder, bool IsDue);

    private readonly Library _library = new(new Shelves(app), new Voices(app.Files.Private), TimeProvider.System);

    private sealed class Shelves(IApp<SessionIdentity, ClientParameters> app) : IShelves
    {
        // A folder is itself or inside another one
        private const string IsInside = "(lesson->>'Folder' = @folder OR starts_with(lesson->>'Folder', @folder || '/'))";

        public async Task<Lesson?> FindAsync(string id)
        {
            await using var db = await OpenAsync();
            var row = await db.QueryFirstOrDefaultAsync<LessonRow>("SELECT lesson::text AS Lesson FROM chalk_lesson WHERE id = @id LIMIT 1", new { id });
            return row == null ? null : JsonSerializer.Deserialize<Lesson>(row.Lesson);
        }

        public Task PutAsync(string userId, Lesson lesson, DateTimeOffset at) => RunAsync("""
            INSERT INTO chalk_lesson (user_id, id, title, level, lesson, at, used_at, ask_at) VALUES (@userId, @Id, @Title, @Level, @json::jsonb, @at, @at, @at + @days * interval '1 day')
            ON CONFLICT (user_id, id) DO UPDATE SET at = @at, used_at = @at
            """, new { userId, lesson.Id, lesson.Title, lesson.Level, json = JsonSerializer.Serialize(lesson), at, days = lesson.ToRemember == null ? (int?)null : DaysUntilAsked[0] });

        public Task TakeAsync(string userId, string id) => RunAsync("DELETE FROM chalk_lesson WHERE user_id = @userId AND id = @id", new { userId, id });

        public Task ClearAsync(string userId) => RunAsync("DELETE FROM chalk_lesson WHERE user_id = @userId", new { userId });

        public Task TakeAllAsync(string folder) => RunAsync($"DELETE FROM chalk_lesson WHERE {IsInside}", new { folder });

        public async Task<bool> IsKeptAsync(string id)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM chalk_lesson WHERE id = @id)", new { id });
        }

        public Task UseAsync(string id, DateTimeOffset at) => RunAsync("UPDATE chalk_lesson SET used_at = @at WHERE id = @id", new { id, at });

        public async Task<int> TakeUnusedAsync(DateTimeOffset since)
        {
            await using var db = await OpenAsync();
            return (await db.QueryAsync<string>("DELETE FROM chalk_lesson WHERE used_at < @since RETURNING id", new { since })).Distinct().Count();
        }

        public async Task<IReadOnlyList<string>> FoldersAsync()
        {
            await using var db = await OpenAsync();
            return [.. await db.QueryAsync<string>("SELECT DISTINCT lesson->>'Folder' FROM chalk_lesson")];
        }

        public Task MarkGoneAsync(string folder, DateTimeOffset at) => RunAsync("INSERT INTO chalk_gone (folder, at) VALUES (@folder, @at) ON CONFLICT (folder) DO UPDATE SET at = @at", new { folder, at });

        public async Task<bool> IsGoneAsync(string folder, DateTimeOffset since)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM chalk_gone WHERE at >= @since AND (folder = @folder OR starts_with(@folder, folder || '/')))", new { folder, since });
        }

        public Task DropMarksAsync(DateTimeOffset before) => RunAsync("DELETE FROM chalk_gone WHERE at < @before", new { before });

        private Task<DbConnection> OpenAsync() => ConnectAsync(app);

        private async Task RunAsync(string sql, object values)
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync(sql, values);
        }
    }

    private sealed class Voices(AppFileTree files) : IVoices
    {
        public Task WriteAsync(string path, byte[] bytes, string type) => files.WriteBytesAsync(path, bytes, type);

        public Task DeleteAsync(string path) => files.DeleteAsync(path, permanently: true);

        public Task DeleteFolderAsync(string folder) => files.DeleteFolderAsync(folder, permanently: true);

        public async Task<IReadOnlyList<(string Path, DateTimeOffset At)>> ListAsync(string folder) => [.. (await files.ListAsync(folder)).Where(f => !f.IsShipped).Select(f => (f.Path, f.LastModified ?? DateTimeOffset.UtcNow))];
    }

    private static async Task<DbConnection> ConnectAsync(IApp<SessionIdentity, ClientParameters> app)
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTableAsync()
    {
        await using var db = await ConnectAsync(app);
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS chalk_lesson (
                user_id text NOT NULL, id text NOT NULL, title text NOT NULL, level text NOT NULL, lesson jsonb NOT NULL, at timestamptz NOT NULL DEFAULT now(),
                remembered integer NOT NULL DEFAULT 0, ask_at timestamptz, PRIMARY KEY (user_id, id));
            CREATE INDEX IF NOT EXISTS chalk_lesson_id ON chalk_lesson (id);
            ALTER TABLE chalk_lesson ADD COLUMN IF NOT EXISTS used_at timestamptz NOT NULL DEFAULT now();
            CREATE TABLE IF NOT EXISTS chalk_gone (folder text PRIMARY KEY, at timestamptz NOT NULL);
            """);
    }

    private async Task LoadShelfAsync(Context context)
    {
        await using var db = await ConnectAsync(app);
        var rows = (await db.QueryAsync<KeptRow>("""
            SELECT id AS Id, title AS Title, level AS Level, lesson->>'Folder' AS Folder, coalesce(ask_at < now(), false) AS IsDue FROM chalk_lesson WHERE user_id = @UserId ORDER BY coalesce(ask_at < now(), false) DESC, at DESC LIMIT @MostShown
            """, new { context.UserId, MostShown })).ToList();
        _shelf.SetFor(context.ClientSessionId, [.. rows.Select(r => new Kept(r.Id, r.Title, r.IsDue, Library.IsAuthor(context.UserId, r.Folder)))]);

        if (rows.Count > 0 && _phase.Value == Phase.Home && Steps.Levels.Contains(rows[0].Level))
        {
            _level.Value = rows[0].Level;
        }
    }

    private Task LoadShelfAsync(string userId) => Task.WhenAll(app.Clients.Where(c => c.UserId == userId).Select(c => LoadShelfAsync(c.Context)));

    private async Task<Lesson?> FindAsync(string id) => _ready.FirstOrDefault(l => l.Id == id) ?? await _library.OpenAsync(id);

    /// <param name="since">When this person got the lesson, or began to have it written.</param>
    /// <returns>Whether it is on their shelf now.</returns>
    private async Task<bool> KeepAsync(Lesson lesson, string userId, DateTimeOffset since)
    {
        try
        {
            var isKept = await _library.KeepAsync(lesson, userId, since);
            await LoadShelfAsync(userId);
            return isKept;
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Lesson {lesson.Id} of user {userId} was not kept: {e}");
            _problem.Value = "This lesson could not be saved to your lessons.";
            return false;
        }
    }

    /// <summary>Keeps the lesson on the board for somebody who got it from a link or from a friend.</summary>
    private async Task KeepThisAsync(string id)
    {
        var lesson = await FindAsync(id);

        if (lesson == null || !await KeepAsync(lesson, ReactiveScope.UserId, _library.Now))
        {
            throw new UserException("That lesson isn't here any more.");
        }
    }

    /// <summary>Opens a lesson that somebody has had, from the shelf or the ones that come with the app.</summary>
    private async Task OpenAsync(string id, bool isReminder = false)
    {
        var userId = ReactiveScope.UserId;
        var lesson = await FindAsync(id) ?? throw new UserException("That lesson isn't here any more.");

        if (isReminder)
        {
            Remind(lesson, userId);
            return;
        }

        Teach(lesson);
        KeepAsync(lesson, userId, _library.Now).ObserveInBackground();
    }

    /// <summary>A link opens a lesson with its first drawing, and it begins when somebody presses. A browser plays no sound before that. Whoever wants to keep it says so.</summary>
    private async Task InviteToAsync(string id)
    {
        if (await FindAsync(id) is not { } lesson)
        {
            _problem.Value = "That lesson isn't here any more.";
            return;
        }

        var steps = Prepare(lesson);
        Open(lesson, steps, lesson.Simplified);
        Put(steps[0].Scene, steps[0].Scene.Parts);
        _phase.Value = Phase.Paused;
    }

    private async Task RememberedAsync(string id, string userId)
    {
        await using var db = await ConnectAsync(app);
        await db.ExecuteAsync("""
            UPDATE chalk_lesson SET remembered = remembered + 1, ask_at = CASE WHEN remembered + 1 < @most THEN now() + (@days::int[])[remembered + 2] * interval '1 day' END WHERE user_id = @userId AND id = @id
            """, new { id, userId, most = DaysUntilAsked.Length, days = DaysUntilAsked });
        await LoadShelfAsync(userId);
    }

    private async Task ForgetAsync(string id)
    {
        var userId = ReactiveScope.UserId;
        await _library.ForgetAsync(userId, id);
        await LoadShelfAsync(userId);
    }

    /// <summary>Deletes everything the app knows about the person who presses. Only today's count of questions stays, or deleting would lift the limit.</summary>
    private async Task DeleteMineAsync()
    {
        var userId = ReactiveScope.UserId;
        await _library.EraseAsync(userId);
        await LoadShelfAsync(userId);
    }

    /// <summary>The count of questions is a person's own state, which IKON deletes itself.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _library.EraseAsync(args.UserId);

    [Scheduled(Weekly = "Monday 04:30", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        if (await _library.ForgetOldAsync() is > 0 and var count)
        {
            Log.Instance.Info($"{count} lessons that nobody opened for {Library.Lifetime.Days} days were deleted");
        }
    }
}

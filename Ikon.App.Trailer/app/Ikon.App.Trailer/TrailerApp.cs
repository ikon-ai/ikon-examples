return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a studio of their own
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Film">The film a shared link opens.</param>
public record ClientParameters(string? Film = null);

/// <summary>What is being made: the script as far as it is written, and then the film as far as it is made.</summary>
public sealed record Work(string Step, Film? Film, Telling? Telling = null);

[PersonalData("trailer_use", "user_id")]
[App]
public partial class TrailerApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#0D0B0C",
        ["foreground"] = "#F6EFE6",
        ["card"] = "#1A1618",
        ["muted"] = "#1A1618",
        ["muted-foreground"] = "#A79C95",
        ["border"] = "#352E31",
        ["primary"] = "#FF4B33",
        ["primary-foreground"] = "#160504",
        ["destructive"] = "#FF8A78",
        ["font-sans"] = "Instrument Sans",
        ["font-body"] = "Instrument Sans",
        ["font-heading"] = "Instrument Sans",
        ["text-primary"] = "#F6EFE6",
        ["text-secondary"] = "#F6EFE6",
        ["text-tertiary"] = "#A79C95",
        ["text-quaternary"] = "#A79C95",
    });

    private const string FilmFile = "film.json";
    private const int MostFilms = 24;
    private const string Gone = "That trailer isn't here any more.";

    // Made with this app, and shipped with it so that there is something to watch before you have made anything
    private static readonly string[] Samples = ["dishwasher", "last-cup", "houseplant"];

    // A page is drawn from these on the server, and gets only what is drawn. A film holds more than its screen shows
    [ServerOnly]
    private readonly PersistentUserReactive<IReadOnlyList<Poster>> _posters = new([]);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Film>> _samples = new([]);

    [ServerOnly]
    private readonly ClientReactive<Film?> _film = new(null);

    [ServerOnly]
    private readonly Reactive<Work?> _work = new(null);

    private readonly ClientReactive<string?> _play = new(null);
    private readonly ClientReactive<string> _words = new("");
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<string?> _notice = new(null);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly SemaphoreSlim _opening = new(1, 1);
    private readonly Lock _listing = new();

    private string UserId => app.SessionIdentity.UserId ?? "";
    private IReadOnlyList<Poster> Mine => _posters.ValueFor(UserId);

    // The folder of a person's older films. Their links contain it, and newer links say nothing about the maker
    private static string OldHomeOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"trailer:{userId}")))[..24];

    private bool IsMine(Film film) => Mine.Any(p => p.Id == film.Id);

    // A film can be finished while another window is tidying the list, so every change is made to the list as it is now
    private void ChangeList(string userId, Func<IReadOnlyList<Poster>, IReadOnlyList<Poster>> change)
    {
        lock (_listing)
        {
            var before = _posters.ValueFor(userId);
            var after = change(before);

            if (!ReferenceEquals(before, after))
            {
                _posters.SetFor(userId, after);
            }
        }
    }

    /// <summary>For the log, where the id itself would open the film.</summary>
    private static string Short(string id) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8];

    /// <summary>For the log, without the message, which can hold what somebody typed or what a model wrote.</summary>
    private static string Told(Exception e) => $"{e.GetType().Name}{(e.InnerException is { } inner ? $" ({inner.GetType().Name})" : "")}\n{e.StackTrace}";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A UI action failed for user {UserId}: {Told(args.Exception)}");
            _problem.Value = "That didn't work. Try again.";
        };

        await CreateTablesAsync();
        app.OnClientJoined(async (context, parameters) => await OpenAsync(context.ClientSessionId, parameters.Film));

        UI.Root([Page.Default], content: Render);
    }

    private async Task OpenAsync(int client, string? shared)
    {
        await _opening.WaitAsync();

        try
        {
            if (_samples.Value.Count == 0)
            {
                _samples.Value = [.. await Task.WhenAll(Samples.Select(ReadSampleAsync))];
            }

            await TidyListAsync();

            if (shared != null)
            {
                if (await ReadForAsync(shared) is { } film)
                {
                    Show(client, film, play: false);
                    return;
                }

                _problem.SetFor(client, Gone);
            }

            Show(client, await NewestAsync(), play: false);
        }
        finally
        {
            _opening.Release();
        }
    }

    /// <summary>
    /// Takes the films off the list that are gone, such as one that nobody opened for 90 days. A film from before the table gets its row here,
    /// so that it is found when its maker deletes their data and when its time is over.
    /// </summary>
    private async Task TidyListAsync()
    {
        var listed = Mine;

        if (listed.Count == 0)
        {
            return;
        }

        var kept = await FilmsOfAsync(UserId);
        var gone = new HashSet<string>();

        foreach (var poster in listed.Where(p => !kept.Contains(p.Id)))
        {
            if (poster.Id.StartsWith($"{OldHomeOf(UserId)}-", StringComparison.Ordinal) && await app.Files.Private.ExistsAsync($"{Film.FolderOf(poster.Id)}/{FilmFile}"))
            {
                await RegisterAsync(poster.Id, UserId, isMade: true);
                // Reading it takes the typed sentence out of its file
                await ReadAsync(poster.Id);
            }
            else
            {
                gone.Add(poster.Id);
            }
        }

        ChangeList(UserId, list => Posters.Without(list, gone));
    }

    // Showing the maker their newest film opens it like any other, or a film watched only this way would be deleted as unused
    private async Task<Film?> NewestAsync() => (Mine.Count > 0 ? await ReadForAsync(Mine[0].Id) : null) ?? _samples.Value.FirstOrDefault();

    // Each window has a film of its own, so that a phone and a computer never play over each other
    private void Show(int client, Film? film, bool play)
    {
        _film.SetFor(client, film);
        _play.SetFor(client, play ? Guid.NewGuid().ToString("N") : null);
    }

    private IEnumerable<int> Watching(string id) => app.Clients.Ids.Where(client => _film.ValueFor(client)?.Id == id);

    private async Task PickAsync(string id)
    {
        var film = _samples.Value.FirstOrDefault(s => s.Id == id) ?? await ReadForAsync(id);
        Show(ReactiveScope.ClientId, film ?? throw new UserException(Gone), play: true);
    }

    private async Task<Film> ReadSampleAsync(string name) =>
        JsonSerializer.Deserialize<Film>(await app.Files.Public.ReadTextAsync($"samples/{name}/{FilmFile}"))!;

    private async Task<Film?> ReadAsync(string id)
    {
        var path = $"{Film.FolderOf(id)}/{FilmFile}";

        if (Film.FolderOf(id) == null || !await app.Files.Private.ExistsAsync(path))
        {
            return null;
        }

        var saved = await app.Files.Private.ReadTextAsync(path);

        // A film from before the typed sentence stopped being kept is saved again without it. Only its maker's instance writes the file, and
        // not while it is making something, or this could put back what a save of that moment replaced
        if (_work.Value == null && Mine.Any(p => p.Id == id) && Film.WithoutIdea(saved) is { } without)
        {
            await app.Files.Private.WriteTextAsync(path, without, "application/json");
            saved = without;
        }

        return JsonSerializer.Deserialize<Film>(saved);
    }

    /// <summary>A film for the person of this instance to watch: one of their own, or somebody else's that passed the check.</summary>
    private Task<Film?> ReadForAsync(string id) => Filming.OpenAsync(() => ReadAsync(id), IsMine, () => OpenedAsync(id));

    /// <param name="began">When the work began that made this version of the film.</param>
    /// <returns>False when the person deleted their data meanwhile. Nothing of the film is kept then.</returns>
    private async Task<bool> KeepAsync(Film film, DateTimeOffset began)
    {
        var userId = UserId;

        if (await IsErasedSinceAsync())
        {
            return false;
        }

        await app.Files.Private.WriteTextAsync($"{Film.FolderOf(film.Id)}/{FilmFile}", JsonSerializer.Serialize(film), "application/json");
        await RegisterAsync(film.Id, userId, isMade: true);

        // The deletion may have looked for this person's films a moment before the row was there
        if (await IsErasedSinceAsync())
        {
            return false;
        }

        IReadOnlyList<Poster> gone = [];
        ChangeList(userId, list =>
        {
            (list, gone) = Posters.With(list, new Poster(film.Id, film.Script.Title, film.Script.Letters, film.Shots[0].Picture!.Url), MostFilms);
            return list;
        });

        foreach (var old in gone)
        {
            await DeleteFilmAsync(old.Id);
        }

        return true;

        async Task<bool> IsErasedSinceAsync()
        {
            if (Film.MayBeKept(began, await ErasedAtAsync(userId)))
            {
                return false;
            }

            await DeleteFilmAsync(film.Id);
            return true;
        }
    }

    private async Task DeleteAsync(Film film)
    {
        if (!IsMine(film) || _work.Value != null)
        {
            return;
        }

        ChangeList(UserId, list => Posters.Without(list, new HashSet<string> { film.Id }));
        var next = await NewestAsync();

        foreach (var client in Watching(film.Id).ToList())
        {
            Show(client, next, play: false);
        }

        await DeleteFilmAsync(film.Id);
    }

    private async Task DeleteFilmAsync(string id)
    {
        await DeleteFilesAsync(id);
        await UnregisterAsync(id);
    }

    // Permanently, or anybody who can edit the app could bring the files back for 30 days
    private async Task DeleteFilesAsync(string id)
    {
        await app.Files.Private.DeleteFolderAsync(Film.FolderOf(id)!, permanently: true);
        await app.Files.Public.DeleteFolderAsync(Film.FolderOf(id)!, permanently: true);
    }

    /// <summary>"Delete my data": every film of the person who presses, with its files and its link. Today's count stays, or deleting would lift the limit.</summary>
    private async Task DeleteMineAsync()
    {
        var userId = UserId;
        var mine = Mine.Select(p => p.Id).ToHashSet();
        await EraseAsync(userId);
        ChangeList(userId, _ => []);
        var sample = _samples.Value.FirstOrDefault();

        foreach (var client in app.Clients.Ids.ToList())
        {
            if (_film.ValueFor(client) is { } film && mine.Contains(film.Id))
            {
                Show(client, sample, play: false);
            }
        }

        _isAbout.Value = false;
        _notice.Value = "Your trailers are deleted.";
    }

    /// <summary>The list of films and today's count are the person's own state, which IKON deletes itself. The films' files and rows are not.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => EraseAsync(args.UserId);
}

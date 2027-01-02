using System.Collections.Immutable;

return await App.Run(args);

// One instance per person: their videos are theirs alone
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

public enum VideoState
{
    Reading,
    FindingSubject,
    Ready,
    Failed,
}

/// <summary>
/// One video and its crop. Zoom is the window's size as a share of the largest that fits, and Cross is
/// where it sits on the axis it does not slide on, 0 to 1. Exported says the stored export matches the crop.
/// </summary>
public sealed record Film(
    string Id,
    string Title,
    string SourcePath,
    VideoState State = VideoState.Reading,
    int Width = 0,
    int Height = 0,
    double Duration = 0,
    bool HasAudio = false,
    string Shape = "9:16",
    IReadOnlyList<CropKey>? Keys = null,
    IReadOnlyList<double>? Cuts = null,
    double Zoom = 1,
    double Cross = 0.5,
    bool Exported = false)
{
    public bool IsSample => Id == SampleFilm.Id;
}

[App]
[PersonalData("reframe_video", "user_id")]
[PersonalData("reframe_used", "user_id")]
public partial class ReframeApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#141210",
        ["foreground"] = "#F6F0E8",
        ["card"] = "#1E1B18",
        ["muted"] = "#2A2622",
        ["muted-foreground"] = "#A89F94",
        ["border"] = "#332E29",
        ["primary"] = "#F1E6D8",
        ["primary-foreground"] = "#171412",
        ["font-sans"] = "Poppins",
        ["font-body"] = "Poppins",
        ["font-heading"] = "Poppins",
    });

    // The list is kept in reframe_video, where the daily clean-up can reach it when its owner stays away
    private readonly Reactive<IReadOnlyList<Film>> _films = new([SampleFilm.Film]);

    // Where the list was kept before. What is there moves to the table when its owner next comes
    private readonly PersistentUserReactive<IReadOnlyList<Film>> _filmsBefore = new([], key: "videos");
    private readonly Lock _changing = new();
    private readonly SemaphoreSlim _adding = new(1, 1);

    // How often "Delete my data" was pressed. Work that began before a press does not keep what it made
    private int _erasures;
    private readonly PersistentReactive<string> _openId = new(SampleFilm.Id, key: "open-film");
    private readonly Reactive<ImmutableDictionary<string, string>> _urls = new(ImmutableDictionary<string, string>.Empty);
    private readonly Reactive<bool> _exporting = new(false);
    private readonly Reactive<string> _error = new("");

    // The crops before each change, newest last, for Undo
    private readonly Reactive<ImmutableList<Film>> _history = new([]);

    // Decoding takes most of the instance's memory, so one video is worked on at a time
    private readonly SemaphoreSlim _decoding = new(1, 1);

    private string UserId => app.SessionIdentity.UserId ?? "";
    private IReadOnlyList<Film> Films => _films.Value;
    private string UserFolder => $"users/{UserId}";
    private string ExportPath(Film film) => ExportPathOf(UserId, film.Id);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            Log.Instance.Warning($"Reframe control failed: {args.Exception.GetType().Name}");
            _error.Value = "That did not work. Try again.";
        };

        app.OnStarting(async () =>
        {
            await CreateTablesAsync();

            // Scheduled work runs in an instance that belongs to nobody
            if (UserId.Length == 0)
            {
                return;
            }

            await MoveFilmsToTableAsync();
            var films = await LoadFilmsAsync(UserId);
            _films.Value = films.Any(film => film.IsSample) ? films : [.. films, SampleFilm.Film];

            // A restart in the middle of the work starts that work again
            foreach (var film in Films.Where(film => film.State is VideoState.Reading or VideoState.FindingSubject).ToList())
            {
                StartPreparing(film.Id);
            }

            await LoadUrlsAsync(OpenFilm);
        });

        // Links to private files expire, so a page that opens later needs new ones
        app.OnClientJoined(async _ => await LoadUrlsAsync(OpenFilm));

        // A crop whose save failed is written once more before the instance goes
        app.OnStopping(async () => await SaveUnsavedNowAsync());

        UI.Root([Page.Default], content: Render);
    }

    private Film OpenFilm => FilmOf(_openId.Value) ?? SampleFilm.Film;

    private Film? FilmOf(string id) => Films.FirstOrDefault(film => film.Id == id);

    private void Update(string id, Func<Film, Film> change)
    {
        ChangeFilms(films => [.. films.Select(film => film.Id == id ? change(film) : film)]);
        SaveSoon(id);
    }

    // The work on a video and the person change the list at the same time
    private void ChangeFilms(Func<IReadOnlyList<Film>, IReadOnlyList<Film>> change)
    {
        lock (_changing)
        {
            _films.Value = change(Films);
        }
    }

    private async Task MoveFilmsToTableAsync()
    {
        // Waited for: a list that loads late would be read as empty, and the person's videos would be missing
        await _filmsBefore.LoadForAsync(UserId);
        var before = _filmsBefore.ValueFor(UserId).Where(film => !film.IsSample).ToList();

        if (before.Count == 0)
        {
            return;
        }

        await using var db = await ConnectAsync();

        foreach (var film in before)
        {
            await db.ExecuteAsync("INSERT INTO reframe_video (user_id, id, source_path) VALUES (@UserId, @Id, @SourcePath) ON CONFLICT DO NOTHING", new { UserId, film.Id, film.SourcePath });
            await SaveAsync(db, UserId, film);
        }

        _filmsBefore.SetFor(UserId, []);
    }

    private async Task OpenAsync(string id)
    {
        _openId.Value = id;
        _error.Value = "";
        await LoadUrlsAsync(OpenFilm);
    }

    private async Task LoadUrlsAsync(Film film)
    {
        if (film.IsSample)
        {
            SetUrl(film.SourcePath, "/" + film.SourcePath);
        }
        else
        {
            SetUrl(film.SourcePath, await app.Files.Private.GetUrlAsync(film.SourcePath));
        }

        if (film.Exported)
        {
            await LoadExportUrlAsync(film);
        }
    }

    private async Task LoadExportUrlAsync(Film film) => SetUrl(ExportPath(film),
        await app.Files.Private.GetDownloadUrlAsync(ExportPath(film), $"{film.Title} {film.Shape.Replace(':', 'x')}.mp4"));

    private void SetUrl(string path, string url) => _urls.Value = _urls.Value.SetItem(path, url);

    private async Task<FileUploadResult> UploadStartAsync(FileUploadStartArgs args)
    {
        string extension = Path.GetExtension(args.FileName).ToLowerInvariant();

        if (extension is not (".mp4" or ".mov" or ".m4v" or ".webm" or ".mkv"))
        {
            _error.Value = "Choose an MP4, MOV or WebM video.";
            return false;
        }

        string id = Guid.NewGuid().ToString("n");
        string path = $"{UserFolder}/sources/{id}{extension}";

        if (await WhyNotUploadAsync(id, path) is { } reason)
        {
            _error.Value = reason;
            return false;
        }

        return new FileUploadResult { AssetUri = app.Files.Private.GetAssetUri(path) };
    }

    /// <summary>Counts and notes one upload, in one step for each person.</summary>
    /// <returns>Why the person can't add a video now, or null.</returns>
    private async Task<string?> WhyNotUploadAsync(string id, string path)
    {
        await _adding.WaitAsync();

        try
        {
            if (Limits.WhyNotAnother(await CountKeptAsync()) is { } full)
            {
                return full;
            }

            if (await WhyNotAsync(Costly.Upload) is { } enough)
            {
                return enough;
            }

            await AddUploadAsync(id, path);
            return null;
        }
        finally
        {
            _adding.Release();
        }
    }

    private async Task UploadRefusedAsync(FileUploadValidationErrorArgs args) =>
        _error.Value = $"Videos can be up to {Limits.MaxUploadBytes / 1024 / 1024} MB.";

    private async Task UploadCompleteAsync(FileUploadCompleteArgs args)
    {
        if (args.AssetUri is not { } uri)
        {
            return;
        }

        string path = app.Files.Private.GetPath(uri);

        // Deleted while it was on its way
        if (await FindUploadAsync(path) is not { } id)
        {
            await DeleteStrayAsync(path);
            return;
        }

        string title = Path.GetFileNameWithoutExtension(args.FileName);
        var film = new Film(id, title.Length > 0 ? title : "Video", path);

        // Counted and written in one step for each person, so that two videos that arrive together can't both be the eighth
        await _adding.WaitAsync();

        try
        {
            if (Limits.WhyNotAnother(await CountKeptAsync()) is { } full)
            {
                await DeleteStoredAsync(UserId, id, path);
                _error.Value = full;
                return;
            }

            await using var db = await ConnectAsync();
            await SaveAsync(db, UserId, film);
        }
        finally
        {
            _adding.Release();
        }

        ChangeFilms(films => [film, .. films]);
        await OpenAsync(film.Id);
        StartPreparing(film.Id);
    }

    private void Edit(Film film, Func<Film, Film> change)
    {
        _history.Value = _history.Value.Add(film);
        Update(film.Id, live => change(live) with { Exported = false });
    }

    private async Task ChangeShapeAsync(Film film, string shape)
    {
        // Positions found along one axis say nothing about the other
        if (SlidesX(film with { Shape = shape }) != SlidesX(film))
        {
            await FindSubjectAgainAsync(film, shape);
            return;
        }

        Edit(film, live => live with { Shape = shape });
    }

    private static bool SlidesX(Film film) => Crop.WindowFor(film.Width, film.Height, Shape.Of(film.Shape), 1, 0.5).SlidesX;

    private void ApplyWindowChange(Film film, WindowChanged change) => Edit(film, live => live with
    {
        Zoom = Math.Clamp(change.Zoom ?? live.Zoom, Crop.MinZoom, 1),
        Cross = Math.Clamp(change.Cross ?? live.Cross, 0, 1),
        Keys = change.Centre is { } centre ? Crop.WithKey(live.Keys ?? [], live.Cuts ?? [], change.At, centre) : live.Keys,
    });

    private Film? UndoStep(Film film) => _history.Value.FindLast(before => before.Id == film.Id);

    private void Undo(Film film)
    {
        var step = _history.Value.FindLastIndex(before => before.Id == film.Id);

        if (step < 0)
        {
            return;
        }

        var before = _history.Value[step];
        _history.Value = _history.Value.RemoveAt(step);

        Update(film.Id, live => live with
        {
            Shape = before.Shape,
            Keys = before.Keys,
            Zoom = before.Zoom,
            Cross = before.Cross,
            Exported = false,
        });
    }

    private async Task DeleteAsync(Film film)
    {
        OnlyHumansAct.Require("delete a video");
        await RemoveAsync(film);
    }

    private async Task RemoveAsync(Film film)
    {
        // The files go first: if one can't be deleted, the video stays on the list and can be deleted again
        await DeleteStoredAsync(UserId, film.Id, film.SourcePath);
        ChangeFilms(films => [.. films.Where(live => live.Id != film.Id)]);
        _history.Value = _history.Value.RemoveAll(before => before.Id == film.Id);
        await OpenAsync(Films[0].Id);
    }

    /// <summary>Deletes every video, export and crop of the person who presses. Today's counts stay.</summary>
    private async Task DeleteMineAsync()
    {
        OnlyHumansAct.Require("delete data");
        Interlocked.Increment(ref _erasures);

        // No crop is written while the rows are deleted, and the crops that waited to be written are dropped
        await _writing.WaitAsync();

        try
        {
            lock (_unsaved)
            {
                _unsaved.Clear();
            }

            await EraseAsync(UserId, withCounts: false);
            ChangeFilms(_ => [SampleFilm.Film]);
        }
        finally
        {
            _writing.Release();
        }

        _history.Value = [];
        _urls.Value = ImmutableDictionary<string, string>.Empty;
        await OpenAsync(SampleFilm.Id);
        _error.Value = "Your videos, exports and crops are deleted.";
    }

    private async Task ExportAsync(Film film)
    {
        if (_exporting.Value)
        {
            return;
        }

        _exporting.Value = true;
        _error.Value = "";
        int erasures = _erasures;

        if (await WhyNotExportAsync() is { } reason)
        {
            _exporting.Value = false;
            _error.Value = reason;
            return;
        }

        await using var work = await app.BackgroundWork.StartAsync();
        await _decoding.WaitAsync();
        string folder = Directory.CreateTempSubdirectory("reframe-").FullName;

        try
        {
            string output = Path.Combine(folder, "export.mp4");
            var shape = Shape.Of(film.Shape);

            await Ffmpeg.ExportAsync(
                await SourceForToolsAsync(film, folder),
                new VideoInfo(film.Width, film.Height, film.Duration, film.HasAudio),
                Crop.WindowFor(film.Width, film.Height, shape, film.Zoom, film.Cross),
                film.Keys ?? [], shape, output);

            await using (var stream = File.OpenRead(output))
            {
                // An export can be made again, so the one it replaces is not kept for restoring
                await app.Files.Private.WriteStreamAsync(ExportPath(film), stream, new AppFileWriteOptions { MimeType = "video/mp4", IsTemporary = true });
            }

            // Deleted while it was exported, here or with the account in another instance, so this file would stay for good
            if (FilmOf(film.Id) == null || erasures != _erasures || (!film.IsSample && !await HasRowAsync(film.Id)))
            {
                await app.Files.Private.DeleteAsync(ExportPath(film), permanently: true);
                return;
            }

            await LoadExportUrlAsync(film);

            // An edit made while the export ran is not in the file
            Update(film.Id, live => live with { Exported = live with { Exported = false } == film with { Exported = false } });
        }
        catch (Exception ex)
        {
            Log.Instance.Warning($"Reframe could not export film {film.Id}: {ex.GetType().Name}");
            _error.Value = "The export did not finish. Try again.";
        }
        finally
        {
            _exporting.Value = false;
            _decoding.Release();
            Directory.Delete(folder, recursive: true);
        }
    }

    private async Task<string?> WhyNotExportAsync()
    {
        try
        {
            return await WhyNotAsync(Costly.Export);
        }
        catch (Exception ex)
        {
            // Without a count there is no limit, so nothing is exported
            Log.Instance.Warning($"Reframe could not count an export: {ex.GetType().Name}");
            return "The export could not start. Try again.";
        }
    }
}

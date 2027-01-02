return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an island of their own
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

[PersonalData("islet_island", "user_id")]
[PersonalData("islet_used", "user_id")]
[App]
public partial class IsletApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#3F93BD",
        ["foreground"] = "#26263D",
        ["card"] = "#FFFDF4",
        ["muted"] = "#ECE6D6",
        ["muted-foreground"] = "#656675",
        ["border"] = "#D9D2C2",
        ["primary"] = "#B84A40",
        ["primary-foreground"] = "#FFFDF4",
        ["font-sans"] = "Poppins",
        ["font-body"] = "Poppins",
        ["font-heading"] = "Poppins",
        ["text-primary"] = "#26263D",
        ["text-secondary"] = "#26263D",
        ["text-tertiary"] = "#26263D",
        ["text-quaternary"] = "#26263D",
    });

    // Where islands were kept before they moved to the database (IsletApp.Keep.cs). Read once more for a person who comes back
    [ServerOnly]
    private readonly PersistentUserReactive<IslandSave> _save = new(new IslandSave());

    // The pictures of the programs, painted when the app starts and kept only while it runs
    [ServerOnly]
    private readonly ReactiveDictionary<string, Painting> _paintings = new();
    private readonly Reactive<Island?> _island = new(null);

    // The island before the last change that someone may want back
    [ServerOnly]
    private readonly Reactive<IslandSave?> _before = new(null);

    private readonly ClientReactive<string?> _chosen = new(null);
    private readonly ClientReactive<bool> _night = new(false);
    private readonly ClientReactive<bool> _showsProgram = new(false);
    private readonly ClientReactive<int> _downloads = new(0);
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isDeleting = new(false);

    private readonly Studio _studio = new();
    private readonly SemaphoreSlim _opening = new(1, 1);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            // Only the kind of failure: its text can quote what the person typed
            Log.Instance.Error($"A press failed for user {UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnClientJoined(async _ => await OpenIslandAsync());
        app.OnStopping(async () => _studio.Dispose());

        UI.Root([Page.Default], content: Render);
    }

    private async Task OpenIslandAsync()
    {
        await _opening.WaitAsync();

        try
        {
            if (_island.Value != null)
            {
                return;
            }

            var things = await LoadAsync(UserId);
            var ground = await _studio.PaintAsync(Studio.Read("island.js"), frames: 1, largest: 256);
            await Task.WhenAll(things.Select(async thing => await PictureAsync(thing.Program)));
            _things.Value = things;
            _island.Value = new Island(ground.Painting ?? throw new InvalidOperationException(ground.Problem));
        }
        finally
        {
            _opening.Release();
        }
    }

    private async Task PictureAsync(string program)
    {
        if (_paintings.ContainsKey(program))
        {
            return;
        }

        var attempt = await _studio.PaintAsync(program);

        if (attempt.Painting == null)
        {
            Log.Instance.Error($"A thing on the island of user {UserId} can no longer be painted: {attempt.Kind}");
            return;
        }

        _paintings[program] = attempt.Painting;
    }

    private Painting? PaintingOf(Thing thing) => _paintings.TryGetValue(thing.Program, out var painting) ? painting : null;

    private async Task UndoAsync()
    {
        // An Undo that waits while the person deletes their data must not write the old island back
        var deletions = _deletions;

        if (_before.Value is { } before)
        {
            await ChangeAsync(_ => before.Things, canUndo: false, deletions: deletions);
        }
    }

    private async Task MoveAsync(string id, int x, int y)
    {
        if (Things.FirstOrDefault(t => t.Id == id) is { } thing && PaintingOf(thing) is { } painting && _island.Value?.Fits(painting, x, y) == true)
        {
            await ChangeAsync(things => [.. things.Select(t => t.Id == id ? t with { X = x, Y = y } : t)]);
        }
    }

    private async Task RemoveAsync(string id)
    {
        await ChangeAsync(things => [.. things.Where(t => t.Id != id)]);
        _chosen.Value = null;
    }
}

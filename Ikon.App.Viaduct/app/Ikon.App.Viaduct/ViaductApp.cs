return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person plans a line of their own
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

[App]
[PersonalData("viaduct_kept", "user_id")]
[PersonalData("viaduct_used", "user_id")]
public partial class ViaductApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#EFE9DF",
        ["foreground"] = "#33302C",
        ["card"] = "#FFFAF2",
        ["muted"] = "#F1E9DC",
        ["muted-foreground"] = "#6B635A",
        ["border"] = "#E0D6C6",
        ["primary"] = "#33302C",
        ["primary-foreground"] = "#FFFAF2",
        ["destructive"] = "#B8432E",
        ["font-sans"] = "Hanken Grotesk",
        ["font-body"] = "Hanken Grotesk",
        ["font-heading"] = "Hanken Grotesk",
        ["text-primary"] = "#33302C",
        ["text-secondary"] = "#33302C",
        ["text-tertiary"] = "#6B635A",
        ["text-quaternary"] = "#6B635A",
    });

    private const int MostUndo = 40;

    // Where lines were kept before they had a table. A line found here moves to the table when its person comes
    private readonly PersistentUserReactive<Plan> _plan = new(Plan.First);

    // The instance is one person's, so the line is theirs
    private readonly Reactive<Plan> _mine = new(Plan.First);
    private readonly ReactiveList<Plan> _before = new();

    // What is on screen: the saved plan, or a bend being dragged, or a line the engineer is trying
    private readonly Reactive<Viaduct?> _shown = new(null);
    private readonly Reactive<string> _picture = new("");

    private readonly ClientReactive<int?> _chosen = new(null);
    private readonly ClientReactive<bool> _riding = new(false);
    private readonly ClientReactive<string?> _look = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    private readonly Keeper _keeper = new(new Store(app), TimeProvider.System);
    private readonly SemaphoreSlim _opening = new(1, 1);

    // Held while the saved line is read, replaced and shown, so that two changes can't overwrite each other
    private readonly SemaphoreSlim _keeping = new(1, 1);
    private Site _site = null!;
    private int _dragging;
    private int _looks;

    private string UserId => app.SessionIdentity.UserId ?? "";
    private Plan Saved => _mine.Value;

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            // Only the kind of failure: the text of one from an AI service could hold what the person typed
            Log.Instance.Error($"A UI action failed for user {UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        await new Store(app).CreateTablesAsync();

        app.OnClientJoined(async _ => await OpenAsync());

        UI.Root([Page.Default], content: Render);
    }

    private async Task OpenAsync()
    {
        await _opening.WaitAsync();

        try
        {
            var kept = await _keeper.ArriveAsync(UserId);
            _enoughOn.Value = await _keeper.IsEnoughAsync(UserId) ? _keeper.Today : null;

            // The site is a plain field, which a restart for an edit empties while the picture stays
            if (_shown.Value == null || _site == null)
            {
                if (kept == null)
                {
                    await _plan.LoadForAsync(UserId);

                    if (_plan.ValueFor(UserId) is { IsFirst: false } old && await _keeper.KeepAsync(UserId, old, _keeper.Now))
                    {
                        kept = old;
                        _plan.SetFor(UserId, Plan.First);
                    }
                }

                _mine.Value = kept ?? Plan.First;
                var site = app.Files.Public.ReadBytesAsync("site/site.json");
                var terrain = app.Files.Public.ReadBytesAsync("site/terrain.bin");
                var bedrock = app.Files.Private.ReadBytesAsync("ground.bin");
                _site = new Site(await site, await terrain, await bedrock);
                Show(new Viaduct(_site, Saved));
            }
        }
        finally
        {
            _opening.Release();
        }
    }

    private void Show(Viaduct viaduct)
    {
        _shown.Value = viaduct;
        _picture.Value = ViaductNodes.ToPicture(viaduct);
    }

    // Every change that a person makes except Undo goes through here
    private Task ChangeAsync(Func<Plan, Plan> change)
    {
        if (_work.Value != null)
        {
            throw new UserException("The engineer is working on the line. Stop them first.");
        }

        return KeepAsync(change, _keeper.Now);
    }

    /// <summary>Saves a line and shows it. Every change except Undo goes through here, so every one of them can be taken back. Undo saves on its own and can't be undone.</summary>
    /// <param name="change">Gets the line as it is saved now and returns what it becomes.</param>
    /// <param name="begun">When the person did what led to this. Nothing begun before they deleted their data is kept.</param>
    /// <returns>False when it was not kept. The picture then shows the line that is still saved.</returns>
    private async Task<bool> KeepAsync(Func<Plan, Plan> change, DateTimeOffset begun)
    {
        await _keeping.WaitAsync();

        try
        {
            var (before, plan) = (Saved, change(Saved));
            var isKept = await _keeper.KeepAsync(UserId, plan, begun);

            if (isKept)
            {
                _before.Add(before);

                if (_before.Count > MostUndo)
                {
                    _before.RemoveAt(0);
                }

                _mine.Value = plan;
                _said.Value = null;
            }

            Show(new Viaduct(_site, Saved));
            return isKept;
        }
        finally
        {
            _keeping.Release();
        }
    }

    private async Task UndoAsync()
    {
        if (_work.Value != null)
        {
            return;
        }

        await _keeping.WaitAsync();

        try
        {
            if (_before.Count == 0 || !await _keeper.KeepAsync(UserId, _before[^1], _keeper.Now))
            {
                return;
            }

            _mine.Value = _before[^1];
            _before.RemoveAt(_before.Count - 1);
            _said.Value = null;
            _chosen.Value = null;
            Show(new Viaduct(_site, Saved));
        }
        finally
        {
            _keeping.Release();
        }
    }

    private async Task BendAsync(BendData data)
    {
        if (data.Bends.Count > Plan.MostBends || data.Bends.Any(b => b.Length != 2 || !double.IsFinite(b[0]) || !double.IsFinite(b[1])))
        {
            throw new UserException("The line can't bend there.");
        }

        IReadOnlyList<Spot> bends = [.. data.Bends.Select(b => new Spot(Math.Clamp(b[0], 0, _site.Data.Size.W), Math.Clamp(b[1], 0, _site.Data.Size.H)))];

        if (data.Done)
        {
            _chosen.Value = null;
            await ChangeAsync(saved => saved with { Bends = bends });
            return;
        }

        // While a finger moves, a place that arrives before the last one is worked out is skipped
        if (_work.Value != null || Interlocked.Exchange(ref _dragging, 1) == 1)
        {
            return;
        }

        try
        {
            Show(new Viaduct(_site, Saved with { Bends = bends }));
        }
        finally
        {
            Volatile.Write(ref _dragging, 0);
        }
    }

    private async Task RemoveBendAsync(int index)
    {
        _chosen.Value = null;

        if (index < Saved.Bends.Count)
        {
            await ChangeAsync(saved => saved with { Bends = [.. saved.Bends.Where((_, i) => i != index)] });
        }
    }

    private void LookAt(Spot spot) => _look.Value = string.Create(CultureInfo.InvariantCulture, $"{spot.X:0},{spot.Y:0},{++_looks}");
}

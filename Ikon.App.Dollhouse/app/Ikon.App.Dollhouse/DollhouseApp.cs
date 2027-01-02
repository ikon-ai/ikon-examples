return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a house of their own
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

[App]
[PersonalData("dollhouse_person", "user_id")]
public partial class DollhouseApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F3E7DF",
        ["foreground"] = "#3A2E2B",
        ["card"] = "#FFFBF7",
        ["muted"] = "#F5EBE4",
        ["muted-foreground"] = "#75625B",
        ["border"] = "#E8D9CF",
        ["primary"] = "#A8483A",
        ["primary-foreground"] = "#FFFBF7",
        ["destructive"] = "#B3261E",
        ["font-sans"] = "Figtree",
        ["font-body"] = "Figtree",
        ["font-heading"] = "Figtree",
        ["text-primary"] = "#3A2E2B",
        ["text-secondary"] = "#3A2E2B",
        ["text-tertiary"] = "#75625B",
        ["text-quaternary"] = "#75625B",
    });

    private const int MostUndo = 40;
    private const int MostPieces = 60;

    private readonly PersistentUserReactive<House?> _saved = new(null);
    private readonly ReactiveList<House> _before = new();

    // What is on screen: the saved house, or one the decorators are working on
    private readonly Reactive<House?> _shown = new(null);
    private readonly Reactive<string> _picture = new("");

    private readonly ClientReactive<int?> _room = new(null);
    private readonly ClientReactive<string?> _chosen = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    // How many pieces the person has moved with a finger
    private readonly ClientReactive<int> _moves = new(0);

    private readonly SemaphoreSlim _opening = new(1, 1);
    private IReadOnlyList<Layout> _layouts = [];
    private House _first = null!;

    private string UserId => app.SessionIdentity.UserId ?? "";
    private House Saved => _saved.ValueFor(UserId) ?? _first;

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed for user {Faults.Short(UserId)}: {Faults.Kind(args.Exception)}");
            _problem.Value = "That didn't work. Try again.";
        };

        await CreateTableAsync();
        app.OnClientJoined(async _ => await OpenAsync());

        UI.Root([Page.Default], content: Render);
    }

    private async Task OpenAsync()
    {
        await _opening.WaitAsync();

        try
        {
            // After a hot reload _shown is still set but _first is null, so the first house is read again
            if (_shown.Value == null || _first == null)
            {
                _first = JsonSerializer.Deserialize<House>(await app.Files.Private.ReadTextAsync("first-house.json"), JsonSerializerOptions.Web)!;
                Show(Saved);
            }

            if (UserId.Length > 0)
            {
                await using var db = await ConnectAsync();
                await SeenAsync(db, UserId);
            }
        }
        finally
        {
            _opening.Release();
        }
    }

    private void Show(House house)
    {
        _layouts = [.. house.Rooms.Select((room, i) => new Layout(room, i))];
        _shown.Value = house;
        _picture.Value = DollhouseNodes.ToPicture(house, _layouts);
    }

    // Every change that is kept goes through here, so every one can be taken back
    private void Change(House house)
    {
        if (_work.Value != null)
        {
            throw new UserException("The decorators are working. Stop them first.");
        }

        Keep(house);
        Show(house);
    }

    private void Keep(House house)
    {
        _before.Add(Saved);

        if (_before.Count > MostUndo)
        {
            _before.RemoveAt(0);
        }

        _saved.SetFor(UserId, house);
    }

    private void Undo()
    {
        if (_before.Count == 0 || _work.Value != null)
        {
            return;
        }

        var house = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        _saved.SetFor(UserId, house);
        _chosen.Value = null;
        Show(house);
    }

    private void ChangePieces(int room, IReadOnlyList<Piece> pieces) => Change(Saved.With(room, Saved.Rooms[room] with { Pieces = pieces }));

    private void Move(string id, double x, double y, double? turn = null)
    {
        if (_room.Value is not { } room || !double.IsFinite(x) || !double.IsFinite(y) || Saved.Rooms[room].Pieces.FirstOrDefault(p => p.Id == id) is not { } piece)
        {
            return;
        }

        ChangePieces(room, new Layout(Saved.Rooms[room], room).Moved(id, x, y, turn ?? piece.Turn));
    }

    private void Paint(string id, string? color)
    {
        if (_room.Value is { } room)
        {
            ChangePieces(room, [.. Saved.Rooms[room].Pieces.Select(p => p.Id == id ? p with { Color = color } : p)]);
        }
    }

    private void Remove(string id)
    {
        _chosen.Value = null;

        if (_room.Value is { } room)
        {
            ChangePieces(room, [.. Saved.Rooms[room].Pieces.Where(p => p.Id != id)]);
        }
    }

    private void Add(string kind)
    {
        if (_room.Value is not { } room)
        {
            return;
        }

        if (Saved.Rooms[room].Pieces.Count >= MostPieces)
        {
            throw new UserException("The room is full. Remove something first.");
        }

        var piece = new Layout(Saved.Rooms[room], room).Fit(new Piece(Briefing.NewId(), kind, 0, 0, 0));
        ChangePieces(room, [.. Saved.Rooms[room].Pieces, piece]);
        _chosen.Value = piece.Id;
    }

    private void Tidy(int room) => ChangePieces(room, new Layout(Saved.Rooms[room], room).Tidied());

    private void Go(int? room)
    {
        _room.Value = room;
        _chosen.Value = null;
        StopShooting(ReactiveScope.ClientId);
    }
}

return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a city of their own to change
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

/// <summary>How many people live within reach, in the real city and with the changes.</summary>
public sealed record Answer(Trip Trip, string Near, int Today, int? Now, string Picture);

[App]
[PersonalData("reach_kept", "user_id")]
[PersonalData("reach_used", "user_id")]
public partial class ReachApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#E9E8F1",
        ["foreground"] = "#1B1340",
        ["card"] = "#FFFFFF",
        ["muted"] = "#F1F0F8",
        ["muted-foreground"] = "#625C80",
        ["border"] = "#DEDCEB",
        ["primary"] = "#4B2BD6",
        ["primary-foreground"] = "#FFFFFF",
        ["destructive"] = "#C93A22",
        ["font-sans"] = "Schibsted Grotesk",
        ["font-body"] = "Schibsted Grotesk",
        ["font-heading"] = "Schibsted Grotesk",
        ["text-primary"] = "#1B1340",
        ["text-secondary"] = "#1B1340",
        ["text-tertiary"] = "#625C80",
        ["text-quaternary"] = "#625C80",
    });

    // The names nearest to the start are only said when it is close enough to walk to
    private const double NearMetres = 700;

    // Where trips were kept before they had a table. A trip found here moves to the table when its person comes
    private readonly PersistentUserReactive<Kept> _kept = new(Kept.First);

    // The instance is one person's, so the trip and the changes are theirs
    private readonly Reactive<Kept> _mine = new(Kept.First);
    private readonly Reactive<Answer?> _answer = new(null);
    private readonly Reactive<string> _network = new("");
    private readonly ClientReactive<string?> _problem = new(null);

    private readonly Keeper _keeper = new(new Store(app), TimeProvider.System);
    private readonly SemaphoreSlim _opening = new(1, 1);

    // Held while the trip and the changes are read, saved and shown, so that the planner and the person's own presses can't overwrite each other
    private readonly SemaphoreSlim _keeping = new(1, 1);
    private readonly Lock _showing = new();
    private City _city = null!;
    private Timetable _today = null!;
    private Timetable? _changed;
    private int _moving;

    private string UserId => app.SessionIdentity.UserId ?? "";
    private Kept Mine => _mine.Value;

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

            // The city is a plain field, which a restart for an edit empties while the answer stays
            if (_answer.Value == null || _city == null)
            {
                if (kept == null)
                {
                    await _kept.LoadForAsync(UserId);

                    if (_kept.ValueFor(UserId) is { IsFirst: false } old && await _keeper.KeepAsync(UserId, old, _keeper.Now))
                    {
                        kept = old;
                        _kept.SetFor(UserId, Kept.First);
                    }
                }

                _mine.Value = kept ?? Kept.First;
                var network = app.Files.Public.ReadBytesAsync("city/network.json");
                var trips = app.Files.Public.ReadBytesAsync("city/trips.bin.gz");
                var people = app.Files.Private.ReadBytesAsync("people.json");
                _city = City.Read(await network, await trips, await people);
                _today = new Timetable(_city, []);
                Run(Mine.Changes);
                Show(Mine.Trip);
            }
        }
        finally
        {
            _opening.Release();
        }
    }

    // Applies the changes without saving them, so the planner can try them
    private void Run(IReadOnlyList<Change> changes)
    {
        lock (_showing)
        {
            _changed = changes.Count == 0 ? null : new Timetable(_city, changes);
            _network.Value = ReachNodes.ToNetwork(_changed ?? _today);
        }
    }

    private Answer Show(Trip trip, bool moving = false)
    {
        lock (_showing)
        {
            var (x, y) = Geo.ToGrid(trip.Lat, trip.Lon);
            var limit = trip.Minutes * 60;
            var today = _today.From(x, y, trip.Start, limit);
            var now = _changed?.From(x, y, trip.Start, limit);
            var near = _city.StopsWithin(x, y, NearMetres).OrderBy(s => s.Metres).Select(s => _city.Stops[s.Stop].Name).FirstOrDefault() ?? "here";

            return _answer.Value = new Answer(
                trip, near,
                _today.People(x, y, today, limit).Residents,
                now == null ? null : _changed!.People(x, y, now, limit).Residents,
                ReachNodes.ToAnswer(trip, today, now, moving));
        }
    }

    // The start moves many times a second under the finger. One that arrives while another is worked out is skipped,
    // and the last one always counts
    private async Task MoveAsync(Trip trip, bool done)
    {
        if (done)
        {
            // What the planner said was about the trip before this one
            _said.Value = null;
            await StartAsync(_ => trip, _keeper.Now);
            return;
        }

        if (Interlocked.Exchange(ref _moving, 1) == 0)
        {
            try
            {
                Show(trip, moving: true);
            }
            finally
            {
                Volatile.Write(ref _moving, 0);
            }
        }
    }

    /// <param name="begun">When the person did what led to this. Nothing begun before they deleted their data is kept.</param>
    /// <returns>False when it was not kept. The map then shows the trip that is still kept.</returns>
    private async Task<bool> StartAsync(Func<Trip, Trip> change, DateTimeOffset begun)
    {
        await _keeping.WaitAsync();

        try
        {
            var kept = Mine with { Trip = change(Mine.Trip) };
            var isKept = await _keeper.KeepAsync(UserId, kept, begun);
            _mine.Value = isKept ? kept : Mine;
            Show(Mine.Trip);
            return isKept;
        }
        finally
        {
            _keeping.Release();
        }
    }

    private Task PlaceAsync(PlaceData data)
    {
        if (data.Lat is < 59 or > 62 || data.Lon is < 22 or > 28)
        {
            throw new UserException("That place is outside the Helsinki region.");
        }

        return MoveAsync((_answer.Value?.Trip ?? Mine.Trip) with { Lat = data.Lat, Lon = data.Lon }, data.Done);
    }

    /// <param name="change">Gets the changes as they are kept now and returns what they become.</param>
    /// <param name="begun">When the person did what led to this. Nothing begun before they deleted their data is kept.</param>
    private async Task KeepAsync(Func<IReadOnlyList<Change>, IReadOnlyList<Change>> change, DateTimeOffset begun)
    {
        await _keeping.WaitAsync();

        try
        {
            var kept = Mine with { Changes = change(Mine.Changes) };

            if (await _keeper.KeepAsync(UserId, kept, begun))
            {
                _mine.Value = kept;
            }

            Run(Mine.Changes);
            Show(Mine.Trip);
        }
        finally
        {
            _keeping.Release();
        }
    }
}

return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Everybody without a ?sky= shares one sky. A link with one opens a sky of its own for friends.
public record SessionIdentity(string? Sky);

/// <param name="With">The pilot to start beside.</param>
/// <param name="Drawing">A kept drawing to hang in the sky.</param>
public record ClientParameters(string? With = null, string? Drawing = null);

[App]
[PersonalData("contrail_pilot", "user_id")]
[PersonalData("contrail_drawing", "user_id")]
public partial class ContrailApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFFFFF",
        ["foreground"] = "#1E2A5E",
        ["card"] = "#FFFFFF",
        ["muted"] = "#EDF0F8",
        ["muted-foreground"] = "#5A6590",
        ["border"] = "#D5DBEC",
        ["primary"] = "#2B3C8C",
        ["primary-foreground"] = "#FFFFFF",
        ["destructive"] = "#D93A3F",
        ["font-sans"] = "Jost",
        ["font-body"] = "Jost",
        ["font-heading"] = "Jost",
        ["text-primary"] = "#1E2A5E",
        ["text-secondary"] = "#1E2A5E",
        ["text-tertiary"] = "#5A6590",
        ["text-quaternary"] = "#5A6590",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>What one page shows as text about its own flight.</summary>
    private sealed record Flight(string Name, int Placing, Fix Start, JobKind? Offer, JobKind? Job, IReadOnlyList<string> Left, IReadOnlyList<string> Crew, bool IsLanding, string? Waits);

    private sealed record Person(int Id, string Name, int Color, bool IsComputer);

    // The sky is changed by messages, by presses and by its own clock, so every use of it holds this lock
    private readonly Lock _gate = new();
    private Sky _sky = null!;

    private readonly Reactive<ImmutableArray<Person>> _people = new([]);
    private readonly ClientReactive<Flight?> _flight = new(null);
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<ImmutableArray<int>> _hidden = new([]);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in sky {app.SessionIdentity.Sky}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            _sky = new Sky(new World(Encoding.UTF8.GetString(Embedded("world.json")), Embedded("land.bin")), InOwnSky);
            await CreateTablesAsync();
            await StartRadioAsync();
            Task.Run(RunSkyAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        ListenToPages();
        ListenToRadio();
        UI.Root([Page.Default], content: Render);
    }

    /// <summary>A file of public/world, which is built into the app.</summary>
    private static byte[] Embedded(string name)
    {
        using var file = typeof(ContrailApp).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        Pilot pilot;

        lock (_gate)
        {
            var color = Callsign.FreeColor(_sky.Pilots.Select(p => p.Color));
            var friend = int.TryParse(parameters.With, NumberStyles.None, CultureInfo.InvariantCulture, out var with) ? _sky.Find(with) : null;

            // In a sky of their own, friends share one day
            var dawn = InOwnSky && _sky.Pilots.FirstOrDefault() is { } first ? first.Dawn : DateTimeOffset.UtcNow;
            pilot = _sky.Join(client, context.UserId, Callsign.For(color, client), color, dawn, Now, friend);
            Show(pilot);
            ShowPeople();
            _hides.SetFor(client, pilot.Standing.Hides.Count > 0);
        }

        // The flight starts without waiting for the database
        TuneInAsync(pilot, context.Locale).ObserveInBackground();
        Task.Run(() => HangDrawingsAsync(client, parameters.Drawing)).ObserveInBackground();
        await KeepAwakeAsync(client);
    }

    private bool InOwnSky => app.SessionIdentity.Sky is { Length: > 0 };

    private static async Task KeepAwakeAsync(int client)
    {
        try
        {
            await ClientFunctions.KeepScreenAwakeAsync(true, client);
        }
        catch (Exception e)
        {
            // No harm done, because a pilot touches the screen often enough to keep it awake
            Log.Instance.Debug($"The screen of client {client} may go to sleep: {e.Message}");
        }
    }

    private void Depart(int client)
    {
        lock (_gate)
        {
            _sky.Leave(client);
            ShowPeople();
        }

        TuneOut(client);
    }

    /// <summary>Uses the pilot who pressed something, under the lock.</summary>
    private void WithMe(Action<Pilot> act)
    {
        lock (_gate)
        {
            var pilot = _sky.Find(ReactiveScope.ClientId) ?? throw new UserException("You are not in the sky. Reload the page.");
            act(pilot);
            Show(pilot);
        }
    }

    /// <summary>Shows a page the text about its flight. Under the lock.</summary>
    private void Show(Pilot pilot)
    {
        var crew = pilot.Job?.Crew.Where(c => c != pilot.Id).Select(c => _sky.NameFor(pilot, c)).Order().ToArray() ?? [];
        var flight = new Flight(pilot.Name, pilot.Placing, _placedAt.GetValueOrDefault(pilot.Id, pilot.Fix), pilot.Offer, pilot.Job?.Kind, [.. pilot.Job?.Left ?? []], crew, pilot.Coach != null, _sky.Tower.WaitsFor(pilot.Id));

        // Records with lists are never equal, so an unchanged page would be drawn again
        if (_flight.ValueFor(pilot.Id) is not { } before || JsonSerializer.Serialize(before) != JsonSerializer.Serialize(flight))
        {
            _flight.SetFor(pilot.Id, flight);
        }
    }

    private void ShowHidden(Pilot pilot)
    {
        ImmutableArray<int> hidden = [.. _sky.HiddenFrom(pilot)];

        if (!hidden.SequenceEqual(_hidden.ValueFor(pilot.Id)))
        {
            _hidden.SetFor(pilot.Id, hidden);
        }
    }

    /// <summary>Takes a pilot's trail and name out of the sky of the one who pressed.</summary>
    private void Hide(int id)
    {
        _picked.Value = null;
        WithMe(me =>
        {
            if (_sky.Hide(me, id) is { } reason)
            {
                throw new UserException(reason);
            }

            ShowHidden(me);
        });
        _hides.Value = true;
    }

    /// <summary>Brings back everybody whom the one who pressed had hidden.</summary>
    private async Task ShowAllAsync()
    {
        _hides.Value = false;
        WithMe(me =>
        {
            me.Standing.Hides.Clear();
            ShowHidden(me);
        });
        await PageOpenAsync();
    }

    /// <summary>Tells the pages who is in the sky. Under the lock.</summary>
    private void ShowPeople()
    {
        ImmutableArray<Person> people = [.. _sky.Pilots.Select(p => new Person(p.Id, p.Name, p.Color, false)), .. _sky.Computers.Select(c => new Person(c.Id, c.Who.Name, ColorOfComputer(c.Id), true))];

        if (!people.SequenceEqual(_people.Value))
        {
            _people.Value = people;
        }

        foreach (var pilot in _sky.Pilots)
        {
            ShowHidden(pilot);
        }
    }
}

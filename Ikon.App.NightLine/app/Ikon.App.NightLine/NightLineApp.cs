return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One station for everybody: all who open the page share an instance, and hear the same show at the same moment.
// A full instance sends the next visitor to another, which has a show and six phone lines of its own (MaxShards in ikon-config).
public record SessionIdentity();
public record ClientParameters();

[App]
[PersonalData("nightline_used", "user_id")]
public partial class NightLineApp(IApp<SessionIdentity, ClientParameters> app)
{
    // The colours of branding/brand.md, and of nightline.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#0D1220",
        ["foreground"] = "#F3E6C8",
        ["card"] = "#1A2236",
        ["card-foreground"] = "#F3E6C8",
        ["popover"] = "#1A2236",
        ["popover-foreground"] = "#F3E6C8",
        ["muted"] = "#232C44",
        ["muted-foreground"] = "#B9AE94",
        ["border"] = "#3A4563",
        ["primary"] = "#FFB347",
        ["primary-foreground"] = "#1B1206",
        ["font-sans"] = "Josefin Sans",
        ["font-body"] = "Josefin Sans",
        ["font-heading"] = "Righteous",
        ["font-mono"] = "Special Elite",
        ["text-primary"] = "#F3E6C8",
        ["text-secondary"] = "#F3E6C8",
        ["text-tertiary"] = "#B9AE94",
        ["text-quaternary"] = "#B9AE94",
        ["radius"] = "rounded-2xl",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>A line on the paper that every page shows. Its words have passed the check, or are the station's own.</summary>
    /// <param name="Line">The phone line it came from, or 0 for the host.</param>
    private sealed record PaperLine(long Id, int Line, string Words);

    /// <summary>What goes out, as every page gets it. Nothing in it belongs to one person.</summary>
    /// <param name="Phase">0 music, 1 the host over music, 2 a call.</param>
    /// <param name="TrackBegan">When the music began, in milliseconds of the server's clock.</param>
    /// <param name="Lamps">For each phone line: 0 free, 1 somebody waits, 2 on the air.</param>
    /// <param name="CallStep">While a call is on: 0 the host greets, 1 the caller may talk, 2 the host listens and thinks, 3 the host answers, 4 the host says goodbye.</param>
    /// <param name="Sent">The server's clock when this was written, so a page knows how far its own clock is off.</param>
    private sealed record Air(int Phase, bool IsSpeaking, string Track, int Seed, int Bpm, int Key, int Mood, long TrackBegan, string Lamps, int CallStep, bool IsHeld, int Listeners, IReadOnlyList<PaperLine> Paper, int Minute, long Sent);

    /// <summary>What a page knows about its own person.</summary>
    /// <param name="Line">Their phone line, or 0.</param>
    /// <param name="Ahead">How many callers go on the air before them.</param>
    /// <param name="IsWrittenDown">What they said into the button is being written down, and nothing more is listened to until that is done.</param>
    private sealed record Mine(int Line, int Ahead, bool IsOnAir, bool MayTalk, bool IsWrittenDown);

    private readonly Reactive<Air?> _air = new(null);

    [ServerOnly]
    private readonly ClientReactive<Mine> _mine = new(new Mine(0, 0, false, false, false));
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<bool> _isTuned = new(false);

    // The pages that have drawn the set. The show runs while there is one: a program that is connected without a page keeps nothing on the air
    private readonly ConcurrentDictionary<int, bool> _pages = new();

    // The server's clock when this page last asked, in milliseconds
    private readonly ClientReactive<long> _clock = new(0);

    // Everything the station decides happens under this lock: the show's loop, the phone lines, and each answer on its way back from an AI
    private readonly Lock _gate = new();
    private readonly Station _station = new(RandomNumberGenerator.GetInt32(1, int.MaxValue));
    private readonly int _seed = RandomNumberGenerator.GetInt32(1, 1_000_000);

    private static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The station plays without the database. Then nobody gets what has a daily limit: no calls, and only the host's ready lines
            PrepareTablesAsync().ObserveInBackground();
            // An instance that misses a deletion keeps the person's last words on its paper for at most ten minutes, which is how long a line stays there
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            Task.Run(RunShowAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, _) =>
        {
            _clock.SetFor(context.ClientSessionId, NowMs);
            Show();
        });
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        ListenToCallers();
        UI.Root([Page.Default], content: Render);
    }

    private void Depart(int client)
    {
        _pages.TryRemove(client, out _);
        DropPresses(client);
        Handle(Change(station => station.Leave(client)));
    }

    /// <summary>The pages that hear the station: those whose person has tuned in.</summary>
    private int[] Ears() => [.. app.Clients.Where(c => _isTuned.ValueFor(c.SessionId)).Select(c => c.SessionId)];

    /// <summary>Shows every page what is going out now, and each page what is its own.</summary>
    private void Show()
    {
        var listeners = Ears().Length;
        Air air;
        Dictionary<int, Mine> mine = [];

        lock (_gate)
        {
            var track = _station.Track;
            var paper = _paper.Select(t => new PaperLine(t.Id, t.Line, t.Words)).ToList();
            air = new Air((int)_station.Phase, _station.IsSpeaking, track.Name, track.Seed, track.Bpm, track.Key, track.Mood, _trackBegan, string.Join(' ', _station.Lamps()),
                _station.Phase == Phase.Call ? (int)_station.Step : -1, _station.IsHeld, listeners, paper, Night.Clock(DateTimeOffset.UtcNow).Minute, NowMs);

            foreach (var client in app.Clients)
            {
                var caller = _station.CallerOf(client.SessionId);
                var isOnAir = caller != null && caller == _station.OnAir;
                mine[client.SessionId] = caller == null ? new Mine(0, 0, false, false, false) : new Mine(caller.Line, _station.Ahead(caller), isOnAir, isOnAir && _station.Step == CallStep.Open && !_station.IsHeld, isOnAir && _writingDown.ContainsKey(client.SessionId));
            }
        }

        // Sent changes every time, so the pages only get a new Air when something else in it has changed
        if (_air.Value is not { } before || before with { Sent = air.Sent, Paper = air.Paper } != air with { Paper = air.Paper } || !before.Paper.SequenceEqual(air.Paper))
        {
            _air.Value = air;
        }

        foreach (var (client, view) in mine)
        {
            if (_mine.ValueFor(client) != view)
            {
                _mine.SetFor(client, view);
            }
        }
    }
}

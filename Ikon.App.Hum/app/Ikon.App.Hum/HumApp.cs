return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per band that friends share (?room=). Without a room, one instance serves everybody who plays alone.
public record SessionIdentity(string? Room);

/// <param name="Song">The kept song that a shared link opens.</param>
/// <param name="Invite">Any value opens the page with the link for friends.</param>
public record ClientParameters(string? Song = null, string? Invite = null);

[App]
[PersonalData("hum_song", "user_id")]
[PersonalData("hum_used", "user_id")]
public partial class HumApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 10;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFF6E4",
        ["foreground"] = "#14312F",
        ["card"] = "#FFF6E4",
        ["card-foreground"] = "#14312F",
        ["muted"] = "#F3E4C8",
        ["muted-foreground"] = "#55675F",
        ["border"] = "#E2D2B2",
        ["primary"] = "#E8432D",
        ["primary-foreground"] = "#FFFFFF",
        ["font-sans"] = "Fredoka",
        ["font-body"] = "Fredoka",
        ["font-heading"] = "Fredoka",
        ["text-primary"] = "#14312F",
        ["text-secondary"] = "#14312F",
        ["text-tertiary"] = "#55675F",
        ["text-quaternary"] = "#55675F",
    });

    private readonly ConcurrentDictionary<int, Band> _bands = new();
    private readonly ClientReactive<BandView?> _view = new(null);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    // The clock that all devices play by
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    // The one band of a room, made for the first person who comes
    private readonly SemaphoreSlim _opening = new(1, 1);
    private Band? _shared;

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

    private double Now => _clock.Elapsed.TotalMilliseconds;

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in room {app.SessionIdentity.Room}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            await CreateTableAsync();
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
        });
        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context.ClientSessionId, context.UserId, parameters));

        app.OnClientLeft(async context =>
        {
            _taps.TryRemove(context.ClientSessionId, out _);
            _hummedAt.TryRemove(context.ClientSessionId, out _);

            if (_bands.TryRemove(context.ClientSessionId, out var band))
            {
                var isChanged = band.Leave(context.ClientSessionId, Now);
                await ShowAsync(band, isChanged);
            }
        });

        app.OnMessage<HumClock>(async (clock, client) => await app.SendMessageAsync(new HumClock { Sent = clock.Sent, Now = Now }, client));
        app.OnMessage<HumTune>(async (tune, client) => await HearAsync(tune, client));
        app.OnMessage<HumTap>(async (tap, client) => await PassOnAsync(tap, client));
        app.OnMessage<HumVoice>(async (voice, client) => KeepVoice(voice, client));

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(int client, string userId, ClientParameters parameters)
    {
        var band = await BandForAsync(client, parameters.Song);
        _isInviting.SetFor(client, InRoom && parameters.Invite is { Length: > 0 });
        band.Join(client);
        _bands[client] = band;

        // The page may have closed during the wait above. Its leaving found no band to leave then, so it would stay in this one for good
        if (app.Clients.All(c => c.SessionId != client))
        {
            _bands.TryRemove(client, out _);
            await ShowAsync(band, band.Leave(client, Now));
            return;
        }

        await ShowAsync(band, isChanged: false);
        await LoadShelfAsync(client, userId);
    }

    private async Task<Band> BandForAsync(int client, string? song)
    {
        if (!InRoom)
        {
            return await OpenAsync(client, song);
        }

        await _opening.WaitAsync();

        try
        {
            return _shared ??= await OpenAsync(client, song);
        }
        finally
        {
            _opening.Release();
        }
    }

    private async Task<Band> OpenAsync(int client, string? id)
    {
        if (id is { Length: > 0 and <= 40 })
        {
            try
            {
                if (await FindSongAsync(id) is { } song)
                {
                    return new Band(song, Now, isGuestTune: false, keptId: id);
                }

                _problem.SetFor(client, "That song isn't here any more.");
            }
            catch (Exception e)
            {
                Log.Instance.Error($"Song {id} could not be read: {e}");
                _problem.SetFor(client, "That song could not be opened. Try the link again.");
            }
        }

        return new Band(ReadyTunes.All[0], Now, isGuestTune: true);
    }

    /// <summary>Shows everybody with a band what it is like now.</summary>
    /// <param name="isChanged">The music changed too, so it is sent.</param>
    private async Task ShowAsync(Band band, bool isChanged)
    {
        var (view, clients) = (band.View(), band.Clients);

        foreach (var client in clients)
        {
            _view.SetFor(client, view);
        }

        if (isChanged && clients.Count > 0)
        {
            await app.SendMessageAsync(CueOf(band), clients);
        }
    }

    private static HumCue CueOf(Band band)
    {
        var cue = band.Cue;
        var plan = band.View().Song.Plan;
        return new HumCue
        {
            Number = cue.Number,
            Tempo = cue.Score.Tempo,
            Meter = cue.Score.Meter,
            Bars = cue.Score.Bars,
            Rounds = cue.Score.Rounds,
            StartsAt = cue.StartsAt,
            FromBar = cue.FromBar,
            CountIn = cue.CountIn,
            Notes = cue.Score.ToBytes(),
            Pads = cue.Score.Pads,
            Sounds = [.. Enum.GetValues<Player>().Select(p => plan.SoundOf(p).Id)],
            Leads = [.. cue.Score.Leads.Select(p => (int)p)],
            VoiceMs = band.VoiceMs,
        };
    }

    private Band BandOf(int client) => _bands.TryGetValue(client, out var band) ? band : throw new UserException("The band isn't here. Reload the page.");

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);

    /// <summary>Opens the link for friends. Somebody who plays alone moves to a stage with a link first, and takes the song along.</summary>
    private async Task InviteAsync()
    {
        if (InRoom)
        {
            _isInviting.Value = true;
            return;
        }

        var view = BandOf(ReactiveScope.ClientId).View();
        var song = view.IsGuestTune ? null : view.KeptId ?? await KeepAsync(ReactiveScope.ClientId, ReactiveScope.UserId, view.Song.Name);
        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId(), song, invite = 1 }));
    }
}

using Planet.Feeds;
using Planet.Fusion;
using Planet.Gibs;
using Planet.MapNode;
using Planet.Rooms;
using Planet.Voice;

return await App.Run(args);

// Every visitor gets a room of their own, and the room's name in the address is its key: the phone
// that drives the big screen and any friend given the link are in the same room, and nobody else is.
// What a person types or says never leaves their room. Only what the app itself fetched, the day's
// stories and the imagery, is the same in every room.
public record SessionIdentity(string? Room);

// `?face=remote` is the phone that drives the big screen; anything else is the planet itself.
public record ClientParameters(string Face = "wall");

[App]
[PersonalData("planet_used", "user_id")]
public partial class PlanetApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#0A0908",
        ["foreground"] = "#F6F0E8",
        ["card"] = "#171412",
        ["muted-foreground"] = "#A89F94",
        ["border"] = "#2B2622",
        ["primary"] = "#F1E6D8",
        ["primary-foreground"] = "#171412",
        ["text-secondary"] = "#D9D0C5",
        ["text-tertiary"] = "#A89F94",
        ["font-sans"] = "Poppins",
        ["font-body"] = "Poppins",
        ["font-heading"] = "Poppins",
    });

    private Audio Audio { get; } = new(app);

    private readonly Reactive<string> _baseLayerId = new(GibsCatalog.Default.Id);
    private readonly ReactiveList<string> _overlayIds = new();
    private readonly Reactive<int> _daysBack = new(0);

    // The newest day with imagery where the camera points, found by asking. Empty until the first
    // answer, and for a layer that is not daily.
    private readonly Reactive<string> _imageryDay = new("");

    private readonly ReactiveList<Briefing> _briefings = new();

    // Everything the last refresh found, before the chosen category narrowed it, so changing the
    // category is instant and can be undone.
    private readonly ReactiveList<Briefing> _found = new();

    // The story on screen. The story itself rather than its id, so a refresh that no longer finds it
    // does not take it away from someone reading it.
    private readonly Reactive<Briefing?> _shown = new(null);

    private readonly Reactive<string> _cameraJson = new("");
    private readonly Reactive<Viewport> _viewport = new(Viewport.World);

    private readonly Reactive<WatchFocus> _focus = new(WatchFocus.Everything);

    private readonly Reactive<bool> _ambient = new(true);
    private readonly Reactive<bool> _narration = new(true);
    private readonly Reactive<string> _voiceState = new("off");
    private readonly ClientReactive<string> _question = new("");

    // How many people are in the room, which the page shows so that everybody knows when others are there.
    // When a person is not signed in, their phone counts as another person.
    private readonly Reactive<int> _people = new(1);

    // Each page shows its own microphone. One value for the room would show an open microphone as closed
    // to its owner when somebody else closed theirs.
    private readonly ClientReactive<bool> _micOn = new(false);

    // Everything below holds words of a person or of a model. A page gets them only by being drawn
    // them, never by asking for the value by name, and the shared ones are written only after the
    // words passed the check (Exchange).
    [ServerOnly]
    private readonly Reactive<string> _lastUtterance = new("");

    [ServerOnly]
    private readonly Reactive<string> _lastReply = new("");

    [ServerOnly]
    private readonly Reactive<string> _focusTopic = new("");

    // Who reported what was just looked up.
    [ServerOnly]
    private readonly ReactiveList<string> _lookupSources = new();

    // What was asked for when it is not one of the stories: a place, or a question that was looked up.
    [ServerOnly]
    private readonly Reactive<string> _askedHeadline = new("");

    [ServerOnly]
    private readonly Reactive<string> _askedWhere = new("");

    [ServerOnly]
    private readonly Reactive<string> _askedBody = new("");

    // A person's words while only they may see them: not yet checked, refused, or never an instruction.
    // The note is the app's line to that person alone.
    [ServerOnly]
    private readonly UserReactive<string> _ownWords = new("");

    [ServerOnly]
    private readonly UserReactive<string> _ownNote = new("");

    // A plain field, so no page can ask for it.
    private readonly RecentTurns _recentTurns = new();

    // Only the news half takes a while, so an empty list means "still looking" until this is set.
    private readonly Reactive<bool> _sweptNews = new(false);

    private readonly CancellationTokenSource _shutdown = new();

    private string Room => app.SessionIdentity.Room ?? "";

    public async Task Main()
    {
        app.OnStopping(() => _shutdown.CancelAsync());

        UI.ActionFailedAsync += async args =>
        {
            // The message can quote what somebody typed, so only the kind of failure is logged.
            Log.Instance.Warning($"An action failed in room {Short.Hash(Room)}: {args.Exception.GetType().Name}");
            await Task.CompletedTask;
        };

        // Not awaited here: the globe is drawn at once, and whatever needs the database waits for this.
        _tables = CreateTablesAsync();

        _ = _tables.ContinueWith(
            failed => Log.Instance.Error($"The tables could not be created for room {Short.Hash(Room)}: {failed.Exception?.GetBaseException()}"),
            TaskContinuationOptions.OnlyOnFaulted);

        // No room, or a name that is not a room's: the page is sent to a new room of its own. The
        // scheduled clean-up runs in this instance too, and nothing else does.
        if (!RoomName.IsValid(Room))
        {
            app.OnClientJoined(async context =>
            {
                await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = RoomName.New() }), context.ClientSessionId);
            });

            UI.Root([Page.Default], content: view => view.Box(["h-dvh w-full bg-background"]));
            await Task.CompletedTask;
            return;
        }

        _overlayIds.Add("Reference_Features");
        _overlayIds.Add("Reference_Labels");

        app.OnClientJoined(async context =>
        {
            CountPeople();
            await Task.CompletedTask;
        });

        app.OnClientLeft(async context =>
        {
            ForgetMic(context.ClientSessionId);
            CountPeople();
            await Task.CompletedTask;
        });

        SetUpVoice();

        // No app.BackgroundWork here: these loops are worth running only while somebody is looking,
        // and holding the instance open would keep reading the news and calling models for nobody.
        StartIngest(_shutdown.Token);
        StartAmbient(_shutdown.Token);

        UI.Root([Page.Default], content: view =>
        {
            if (app.ClientParameters.Face.Equals("remote", StringComparison.OrdinalIgnoreCase))
            {
                RenderRemote(view);
            }
            else
            {
                RenderWall(view);
            }
        });
    }

    private GibsLayer ActiveLayer => GibsCatalog.ById(_baseLayerId.Value) ?? GibsCatalog.Default;

    private GibsFrame ActiveFrame => FrameFor(ActiveLayer);

    private GibsFrame FrameFor(GibsLayer layer)
    {
        var now = DateTimeOffset.UtcNow;

        if (layer.Cadence != GibsCadence.Daily)
        {
            return _daysBack.Value == 0
                ? GibsTime.Latest(layer, now)
                : GibsTime.At(layer, now - layer.Lag - TimeSpan.FromDays(_daysBack.Value), now);
        }

        if (_daysBack.Value > 0)
        {
            var wanted = now - TimeSpan.FromDays(_daysBack.Value);
            var newest = GibsTime.NewestWholeDay(now);

            return GibsTime.At(layer, wanted < newest ? wanted : newest, now);
        }

        return DateTimeOffset.TryParseExact(
            _imageryDay.Value, "yyyy'-'MM'-'dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var day)
            ? GibsTime.At(layer, day, now)
            : GibsTime.At(layer, GibsTime.NewestWholeDay(now), now);
    }

    // Every camera move goes through here, so the zoom is always one the active layer can serve. The
    // key changes each time, which is what makes the same destination fly again when asked for twice.
    private void MoveCamera(double latitude, double longitude, double zoom, double seconds = 2.2)
    {
        var target = new CameraTarget(
            Math.Clamp(latitude, -82, 82),
            Camera.WrapLongitude(longitude),
            Camera.Clamp(zoom, ActiveLayer),
            Guid.NewGuid().ToString("N")[..8],
            seconds);

        _cameraJson.Value = PlanetJson.Serialize(target);
    }

    // Switches the imagery to something that can see where the camera is, and returns what was
    // applied, which is not always what was asked for.
    private GibsLayer ApplyBaseLayer(GibsLayer wanted)
    {
        var current = _viewport.Value;

        var applied = wanted.Covers(current.Latitude, current.Longitude)
            ? wanted
            : GibsCatalog.BaseLayers.FirstOrDefault(l => l.Category == wanted.Category && l.Covers(current.Latitude, current.Longitude))
              ?? GibsCatalog.Default;

        _baseLayerId.Value = applied.Id;

        var clamped = Camera.Clamp(current.Zoom, applied);

        if (Math.Abs(clamped - current.Zoom) > 0.01)
        {
            MoveCamera(current.Latitude, current.Longitude, clamped, seconds: 1.2);
        }

        return applied;
    }

    private void ClearAsked()
    {
        _askedHeadline.Value = "";
        _askedWhere.Value = "";
        _askedBody.Value = "";
        _lookupSources.Clear();
    }

    private void ShowAsked(string headline, string where, string body)
    {
        _shown.Value = null;
        _askedHeadline.Value = headline;
        _askedWhere.Value = where;
        _askedBody.Value = body;
    }

    // From afar the story is a point on the whole globe, in the imagery that shows a whole globe best.
    // Close, it is the place itself, in the imagery that shows what happened there.
    private void FocusBriefing(Briefing briefing, bool close, double seconds = 3.2)
    {
        ClearAsked();
        _shown.Value = briefing;

        // The layer changes first, because MoveCamera clamps the zoom to whichever layer is active.
        _baseLayerId.Value = (close ? GibsCatalog.ById(briefing.SuggestedLayerId) ?? GibsCatalog.Default : GibsCatalog.Default).Id;

        MoveCamera(
            briefing.Latitude,
            briefing.Longitude,
            close ? Camera.ZoomForStory(briefing.SpanKilometres, briefing.Latitude) : Camera.MinZoom,
            seconds);
    }

    private async Task OpenStoryAsync(Briefing briefing)
    {
        var userId = ReactiveScope.UserId;

        LastInteractionUtc = DateTimeOffset.UtcNow;
        ClearWords();
        FocusBriefing(briefing, close: true);
        await NarrateAsync(userId, briefing);
    }

    private void CountPeople()
    {
        _people.Value = app.Clients.Select(c => c.UserId).Distinct().Count();
    }

    // Takes what was asked and answered off every page of the room.
    private void ClearWords()
    {
        _lastUtterance.Value = "";
        _lastReply.Value = "";

        foreach (var userId in app.Clients.Select(c => c.UserId).Distinct())
        {
            _ownWords.SetFor(userId, "");
            _ownNote.SetFor(userId, "");
        }
    }

    private void ApplyFocus(WatchFocus focus, string? topic)
    {
        _focus.Value = focus;
        _focusTopic.Value = topic?.Trim() ?? "";
        LastInteractionUtc = DateTimeOffset.UtcNow;

        // Selected from everything found, never from the visible list, which is already narrowed to
        // the previous category.
        var selected = BriefingPriority.ForFocus(_found, focus, _focusTopic.Value);
        _briefings.ReplaceAll(selected);

        if (selected.Count > 0)
        {
            FocusBriefing(selected[0], close: false);
        }
    }

    private MapTileLayer TileLayerFor(GibsLayer layer)
    {
        return new MapTileLayer(layer.Id, GibsTime.TileUrlTemplate(FrameFor(layer)), layer.MaxZoom, layer.Opacity, HasGaps: !layer.IsOverlay && layer.Cadence != GibsCadence.Static);
    }

    private IReadOnlyList<MapTileLayer> BuildOverlays()
    {
        return _overlayIds
            .Select(GibsCatalog.ById)
            .OfType<GibsLayer>()
            .Select(TileLayerFor)
            .ToArray();
    }

    private IReadOnlyList<MapMarker> BuildMarkers()
    {
        var shown = _shown.Value;

        var markers = _briefings
            .Where(b => b.Id != shown?.Id)
            .Select(b => new MapMarker(b.Id, b.Latitude, b.Longitude, "story", b.Headline))
            .ToList();

        if (shown == null)
        {
            return markers;
        }

        // The places the reporting named, drawn only for the story being shown.
        markers.AddRange(shown.Incidents.Select((incident, index) =>
            new MapMarker($"{shown.Id}#{index}", incident.Latitude, incident.Longitude, "place", incident.Label)));

        markers.Add(new MapMarker(shown.Id, shown.Latitude, shown.Longitude, "shown", shown.Headline));

        return markers;
    }

    private static string KindLabel(SignalKind kind)
    {
        return kind switch
        {
            SignalKind.SevereStorm => "Storm",
            SignalKind.SeaIce => "Sea ice",
            SignalKind.DustHaze => "Dust and haze",
            SignalKind.TemperatureExtreme => "Extreme heat",
            SignalKind.WaterColour => "Water colour",
            SignalKind.ManMade => "Accident",
            SignalKind.News or SignalKind.Unknown => "News",
            _ => kind.ToString(),
        };
    }
}

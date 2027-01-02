return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per call (?call=). The page gives itself a call before it connects (frontend-node/src/lib/minutes/address.ts)
public record SessionIdentity(string? Call);

public record ClientParameters();

[App]
public partial class MinutesApp(IApp<SessionIdentity, ClientParameters> app)
{
    /// <summary>One for each person in a call, strong enough for a thin line and for white words on it.</summary>
    private static readonly string[] Colors = ["#2B59F0", "#E2571A", "#0E8A64", "#C2338A", "#7A4BE0", "#A37200"];

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#CFDFEA",
        ["foreground"] = "#13212E",
        ["card"] = "#FFFFFF",
        ["muted"] = "#F4F8FB",
        ["muted-foreground"] = "#51626F",
        ["border"] = "#D3DEE6",
        ["primary"] = "#13212E",
        ["primary-foreground"] = "#FFFFFF",
        ["destructive"] = "#B3261E",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Onest",
        ["font-body"] = "Onest",
        ["font-heading"] = "Onest",
        ["text-primary"] = "#13212E",
        ["text-secondary"] = "#13212E",
        ["text-tertiary"] = "#51626F",
        ["text-quaternary"] = "#51626F",
    });

    private Audio Audio { get; } = new(app);

    private Video Video { get; } = new(app);

    private readonly Lock _gate = new();
    private readonly Reactive<Call> _call = new(new Call("", Languages.Fallback, DateTimeOffset.UtcNow));

    /// <summary>The pages that are in the call now, and whose they are.</summary>
    private readonly ReactiveDictionary<int, string> _present = new();

    private readonly ConcurrentDictionary<int, string> _users = new();

    /// <summary>What each person is saying at this moment.</summary>
    private readonly Reactive<ImmutableDictionary<string, string>> _live = new(ImmutableDictionary<string, string>.Empty);
    private readonly ReactiveHashSet<string> _talking = new();

    /// <summary>The texts and tables that the AI is writing now, as far as they have come.</summary>
    private readonly Reactive<ImmutableDictionary<string, Growth>> _growing = new(ImmutableDictionary<string, Growth>.Empty);

    /// <summary>Who is editing which piece. The AI and the others leave it alone meanwhile.</summary>
    private readonly ReactiveDictionary<string, int> _editing = new();

    /// <summary>What the AI answered aloud last.</summary>
    private readonly Reactive<string?> _answer = new(null);
    private readonly Reactive<Change?> _removed = new(null);
    private readonly Reactive<bool> _isPaused = new(false);

    private readonly ClientReactive<IReadOnlyList<KeptCall>> _calls = new([]);

    private readonly ClientReactive<string> _nameDraft = new("");

    /// <summary>The language that the recognizer listens for, because it hears one much better when it knows which.</summary>
    private readonly ClientReactive<string> _speaks = new(Languages.Fallback);
    private readonly ClientReactive<bool> _isJoining = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isReadingBack = new(false);
    private readonly ClientReactive<bool> _isDeleting = new(false);

    /// <summary>The menu that is open: that of a piece by its id, or that of the page.</summary>
    private readonly ClientReactive<string?> _menu = new(null);
    private readonly ClientReactive<bool> _isForgetting = new(false);
    private readonly ClientReactive<string?> _versionsOf = new(null);
    private readonly ClientReactive<Piece?> _edit = new(null);
    private readonly ClientReactive<Mark?> _mark = new(null);
    private readonly ClientReactive<Gap?> _gap = new(null);
    private readonly ClientReactive<string> _gapDraft = new("");
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<string?> _microphone = new(null);
    private readonly ClientReactive<string?> _camera = new(null);

    // The time that people have been in the call, which goes on where it stopped when they come back
    private readonly Stopwatch _clock = new();

    public sealed record Growth(string Body, ImmutableList<ImmutableList<string>> Rows, bool HasFailed = false, bool IsVeiled = false)
    {
        public static Growth Nothing { get; } = new("", []);
    }

    private string CallId => app.SessionIdentity.Call ?? "";

    /// <summary>The call in the log. Whoever has the id can read the page, so the log has only a short hash of it.</summary>
    private string CallTag => field ??= Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"minutes-log:{CallId}")))[..8];

    private double Now => _call.Value.Seconds + _clock.Elapsed.TotalSeconds;

    private string CallLink => app.JoinUrl(new { call = CallId });

    private bool IsIn => _present.ContainsKey(ReactiveScope.ClientId);

    private string Me => IdOf(ReactiveScope.UserId);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in call {CallTag}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            _scribe = await app.Files.Private.ReadTextAsync("scribe.md");
            _writer = await app.Files.Private.ReadTextAsync("writer.md");
            _example = Example.Read(await app.Files.Private.ReadTextAsync("example/call.json"));
            _call.Value = await ReadCallAsync(CallId) ?? _call.Value with { Id = CallId };
            _scribed = _call.Value.LastNumber;
            SomebodyForgotten.Subscribe(somebody => Forget(somebody.Person), onMissed: () => { });
        });

        app.OnClientJoined(async (context, _) =>
        {
            var client = context.ClientSessionId;
            _speaks.SetFor(client, Languages.ForLocale(context.Locale).Code);
            _isJoining.SetFor(client, _present.Count > 0);

            if (!_call.Value.HasBeenHeld)
            {
                if (_present.Count == 0)
                {
                    Change(c => c with { Language = Languages.ForLocale(context.Locale).Code });
                }

                PlayExample(client, hasSound: false);
            }

            // The page must not wait for the files
            ShowKeptAsync(client, IdOf(context.UserId), context.Timezone).ObserveInBackground();
        });

        app.OnClientLeft(async context =>
        {
            StopExample(context.ClientSessionId);
            Leave(context.ClientSessionId);
        });

        app.OnStopping(async () =>
        {
            await SaveAsync();

            if (_classifier is { IsCompletedSuccessfully: true } classifier)
            {
                (await classifier).Dispose();
            }
        });
        app.OnMessage<MinutesPoint>(PointAsync);

        ListenToMicrophones();
        ShowCameras();
        ScribeAsync().ObserveInBackground();
        UI.Root([Page.Default], content: Render);
    }

    /// <summary>People and the AI change the call at the same moment, so every change goes through here.</summary>
    private Call Change(Func<Call, Call> change)
    {
        lock (_gate)
        {
            var before = _call.Value;
            var after = change(before);

            if (!ReferenceEquals(before, after))
            {
                _call.Value = after;
                SaveSoon();
            }

            return after;
        }
    }

    /// <summary>A change that a person makes to the page of the call.</summary>
    private void ChangeByMe(Func<Call, string, Call> change)
    {
        var me = Me;

        if (Rules.WhyNotChange(_call.Value, me) is { } why)
        {
            throw new UserException(why);
        }

        Change(call => change(call, me));
    }

    private async Task JoinAsync()
    {
        var (client, user, me) = (ReactiveScope.ClientId, ReactiveScope.UserId, Me);
        _problem.Value = null;
        var name = await CheckedNameAsync(_nameDraft.Value, user);

        lock (_gate)
        {
            // The page may have closed while the press was on its way, and then nobody would take the person out again
            if (app.Clients[client] == null)
            {
                return;
            }

            if (Rules.WhyNotEnter(_call.Value, me, [.. _present.Values.Distinct()]) is { } why)
            {
                throw new UserException(why);
            }

            if (_present.Count == 0)
            {
                _clock.Start();
                var before = _call.Value;
                Change(c => Rules.Begin(c, DateTimeOffset.UtcNow));
                RenewMarks(before);
            }

            Change(c => Rules.Enter(c, me, name));
            _present[client] = me;
            _users[client] = user;
            _unmarked[me] = true;
        }

        StopExample(client);
        _isJoining.Value = false;
        _mixer.AddParticipant(client);
        ShowCamerasToAll();
        SaveSoon();
        KeepAboutMeAsync(me, new AboutMe(name, _speaks.Value)).ObserveInBackground();

        if (_microphone.Value == null)
        {
            await OpenMicrophoneAsync();
        }
    }

    private void Leave(int client)
    {
        if (!_present.Remove(client, out var person))
        {
            return;
        }

        _mixer.RemoveParticipant(client);
        CloseMicrophones(client);
        _users.TryRemove(client, out _);
        ShowCamerasToAll();

        foreach (var piece in _editing.Where(e => e.Value == client).Select(e => e.Key).ToList())
        {
            _editing.Remove(piece);
        }

        if (!_present.Values.Contains(person))
        {
            _talking.Remove(person);
            SaysNow(person, null);
        }

        if (_present.Count > 0)
        {
            return;
        }

        lock (_gate)
        {
            Change(c => c with { Seconds = Now });
            _clock.Reset();
        }

        _isPaused.Value = false;
        _answer.Value = null;
    }

    private async Task HangUpAsync()
    {
        await CloseMicrophoneAsync();
        await CloseCameraAsync();
        Leave(ReactiveScope.ClientId);
    }

    /// <summary>Shows everybody else what somebody points at.</summary>
    private async Task PointAsync(MinutesPoint point, int client)
    {
        if (!_present.TryGetValue(client, out var id) || _call.Value.PersonOf(id) is not { } person || _call.Value.Find(point.Piece) == null)
        {
            return;
        }

        point.Hand = client;
        point.Name = person.Name;
        point.Color = Colors[person.Color];
        await app.SendMessageAsync(point, [.. _present.Keys.Where(c => c != client)]);
    }
}

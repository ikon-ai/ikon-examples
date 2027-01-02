using System.Diagnostics;

return await App.Run(args);

// No fields: everyone who opens the app shares one city and its controls.
public record SessionIdentity();

public record ClientParameters();

[PersonalData("gridlock_used", "who")]
[App]
public partial class GridlockApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const int MinSize = 3;
    private const int MaxSize = 8;
    private const int StartSize = 4;
    private const int MinTraffic = 1;
    private const int MaxTraffic = 20;
    private const int StartTraffic = 10;

    private const float StepSeconds = 0.02f;
    private const int StepsPerSnapshot = 2;

    // A new city is run this far ahead, so it opens with traffic and with the timers' speed measured.
    private const float WarmUpSeconds = 90f;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F4F0E9",
        ["foreground"] = "#26221E",
        ["card"] = "#FBF9F5",
        ["muted"] = "#E6DFD4",
        ["muted-foreground"] = "#776D62",
        ["border"] = "#DDD5C9",
        ["primary"] = "#26221E",
        ["primary-foreground"] = "#FBF9F5",
        ["success-500"] = "#2F9E6B",
        ["font-sans"] = "Poppins",
        ["font-body"] = "Poppins",
        ["font-heading"] = "Poppins",
    });

    private readonly City _city = new(StartSize, new Random());

    private readonly Reactive<bool> _aiOn = new(false);
    private readonly Reactive<bool> _paused = new(false);
    private readonly Reactive<int> _size = new(StartSize);
    private readonly Reactive<int> _traffic = new(StartTraffic);
    private readonly Reactive<string> _notice = new("");
    private readonly Reactive<Readout> _readout = new(new Readout(null, null, 0));
    private readonly ClientReactive<bool> _isAbout = new(false);

    private readonly Rebuilds _rebuilds = new();
    private CancellationTokenSource? _loops;
    private int _sending;

    // The switching-on that the AI runs under now, or null while the timers run the lights
    private volatile AiRun? _run;

    /// <summary>What the panel shows of the city: speeds in percent and the stopped seconds per trip.</summary>
    private sealed record Readout(int? TimerSpeed, int? AiSpeed, double StoppedSeconds);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args => Log.Instance.Warning($"Gridlock control failed: {args.Exception.GetType().Name}");

        app.OnMessage<CityCommand>(async (command, senderId) => FlipLight(command.Index));

        app.OnStarting(async () =>
        {
            // A restart restores the switch. AI calls cost money, so they start only when someone asks.
            StopAi("");

            _loops = new CancellationTokenSource();
            _ = Task.Run(() => RunCityAsync(_loops.Token));
            _ = Task.Run(() => RunAiAsync(_loops.Token));
        });

        app.OnStopping(async () =>
        {
            if (_loops != null)
            {
                await _loops.CancelAsync();
            }
        });

        UI.Root([Page.Default], content: RenderRoot);
    }

    private void FlipLight(int index)
    {
        if (!_aiOn.Value && !_paused.Value)
        {
            _city.Post(city => city.FlipLight(index));
        }
    }

    private void SetAi(bool on)
    {
        string userId = ReactiveScope.UserId;

        // The AI's seconds are counted against a person, so nobody without a user id switches it on
        if (on && userId.Length == 0)
        {
            return;
        }

        _notice.Value = "";
        _run = on ? new AiRun(userId) : null;
        _aiOn.Value = on;
        _city.Post(city => city.AiDrives = on);
    }

    private void StopAi(string notice)
    {
        _run = null;
        _aiOn.Value = false;
        _notice.Value = notice;
        _city.Post(city => city.AiDrives = false);
    }

    private void SetSize(int size)
    {
        size = Math.Clamp(size, MinSize, MaxSize);

        if (size == _size.Value)
        {
            return;
        }

        // The loop that moves the cars builds the new city, when Rebuilds lets it
        _size.Value = size;
    }

    private void SetTraffic(int traffic)
    {
        traffic = Math.Clamp(traffic, MinTraffic, MaxTraffic);

        if (traffic == _traffic.Value)
        {
            return;
        }

        _traffic.Value = traffic;

        _city.Post(city =>
        {
            city.Traffic = traffic;
            city.ResetComparison();
        });
    }

    private void SetPaused(bool paused)
    {
        _paused.Value = paused;
        _city.Post(city => city.Paused = paused);
    }

    private void RebuildCity(int size)
    {
        int traffic = _traffic.Value;
        bool aiOn = _aiOn.Value;
        bool paused = _paused.Value;

        _city.Post(city =>
        {
            city.Traffic = traffic;
            city.Build(size);
            city.Paused = false;
            city.AiDrives = false;
            city.Run(WarmUpSeconds, StepSeconds);
            city.AiDrives = aiOn;
            city.Paused = paused;
        });
    }

    private async Task RunCityAsync(CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        double previous = 0;
        double lastReadout = 0;
        int steps = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(StepSeconds), ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // The browsers draw by the time in each snapshot, so a late step must count its real length
            double now = clock.Elapsed.TotalSeconds;
            float elapsed = (float)Math.Clamp(now - previous, 0, 0.05);
            previous = now;

            try
            {
                if (_rebuilds.Next(_size.Value, now) is { } size)
                {
                    RebuildCity(size);
                }

                _city.Step(elapsed);

                if (++steps % StepsPerSnapshot == 0)
                {
                    Broadcast();
                }

                if (now - lastReadout >= 0.5)
                {
                    lastReadout = now;
                    _readout.Value = new Readout(Percent(_city.TimerSpeed), Percent(_city.AiSpeed), Math.Round(_city.StoppedSecondsPerTrip, 1));
                }
            }
            catch (Exception ex)
            {
                // An exception that left this loop would freeze the city for good
                Log.Instance.Error($"Gridlock simulation step failed: {ex.GetType().Name} at {ex.StackTrace}");
            }
        }
    }

    private static int? Percent(double? share) => share is { } value ? (int)Math.Round(value * 100) : null;

    // Not awaited, so a slow browser does not slow the city down for everyone. A snapshot is skipped
    // while the one before it is still being sent; each one is complete, so nothing is lost.
    private void Broadcast()
    {
        var targets = BrowserIds();

        if (targets.Count == 0 || Interlocked.CompareExchange(ref _sending, 1, 0) != 0)
        {
            return;
        }

        var snapshot = _city.Snapshot();

        _ = Task.Run(async () =>
        {
            try
            {
                await app.SendMessageAsync(snapshot, targets);
            }
            catch (Exception ex)
            {
                Log.Instance.Debug($"Gridlock snapshot {snapshot.Tick} was not sent: {ex.GetType().Name}");
            }
            finally
            {
                Interlocked.Exchange(ref _sending, 0);
            }
        });
    }

    private List<int> BrowserIds()
    {
        int selfId = app.SessionId;
        return app.Clients.Ids.Where(id => id != selfId).ToList();
    }
}

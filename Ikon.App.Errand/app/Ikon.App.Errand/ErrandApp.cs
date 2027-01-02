return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per errand (?room=). The page gives itself a room before it connects (frontend-node/src/room.ts)
public record SessionIdentity(string? Room);

/// <param name="Replay">A finished errand that somebody shared.</param>
public record ClientParameters(string? Replay = null);

[App]
public partial class ErrandApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#5CC4BC",
        ["foreground"] = "#10312F",
        ["card"] = "#FFFFFF",
        ["card-foreground"] = "#10312F",
        ["muted"] = "#EEF5F3",
        ["muted-foreground"] = "#47635F",
        ["border"] = "#D3E3E0",
        ["bg-primary"] = "#FFFFFF",
        ["bg-secondary"] = "#EEF5F3",
        ["bg-tertiary"] = "#EEF5F3",
        ["bg-tertiary-hover"] = "#DCEBE8",
        ["bg-transparent-hover"] = "#EEF5F3",
        ["primary"] = "#10312F",
        ["primary-foreground"] = "#FFFFFF",
        ["destructive"] = "#B3321D",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Overpass",
        ["font-body"] = "Overpass",
        ["font-heading"] = "Overpass",
        ["text-primary"] = "#10312F",
        ["text-secondary"] = "#10312F",
        ["text-tertiary"] = "#47635F",
        ["text-quaternary"] = "#47635F",
    });

    /// <summary>The errand of this room. Null while the page shows the sample.</summary>
    [ServerOnly]
    private readonly Reactive<Errand?> _errand = new(null);

    /// <summary>What went wrong for everybody in the room, with a way to try again.</summary>
    private readonly Reactive<string?> _trouble = new(null);
    private readonly Reactive<Reach> _reach = new(Reach.Looking);
    private readonly Reactive<bool> _isTurning = new(false);

    // Kept from one errand to the next, so it can't belong to the instance
    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    /// <summary>The person's own errands, read from their marks in the files when the page opens.</summary>
    private readonly ClientReactive<IReadOnlyList<Mine>> _mine = new([]);

    [ServerOnly]
    private readonly ClientReactive<Errand?> _replay = new(null);
    private readonly ClientReactive<string> _draft = new("");
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<bool> _isSending = new(false);

    /// <summary>How far the loading of a shared replay has come, on a page that was opened for one. Null on other pages.</summary>
    private readonly ClientReactive<Reach?> _replayReach = new(null);

    /// <summary>The room that this page's errand was sent to, until the browser is there.</summary>
    private readonly ClientReactive<string?> _elsewhere = new(null);

    private static readonly Lazy<Errand> Sample = new(ReadSample);

    /// <summary>An errand in a person's own list.</summary>
    public sealed record Mine(string Room, string Title, long SentAt);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Errands, int Changes, int Says);

    /// <summary>Empty on a page that came without a room: it shows the sample, and an errand sent from it gets a room of its own.</summary>
    private string Room => app.SessionIdentity.Room ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed on the page of errand {_errand.Value?.Id}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // Nobody waits for the storage: the page shows the sample until the errand is here
            FetchRoom();
        });

        app.OnStopping(StopRunningAsync);

        app.OnClientJoined(async (context, parameters) =>
        {
            if (parameters.Replay is { Length: > 0 } replay)
            {
                FetchReplay(context.ClientSessionId, replay);
            }

            FetchMine(context.ClientSessionId, context.UserId);
        });

        UI.Root([Ikon.Parallax.Theming.Page.Default], content: Render);
    }

    private static string NewId() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    // Files name a person only by a hash, which is enough to find the person's part again
    private static string HashOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"errand:{userId}")))[..24];

    private static string Me => HashOf(ReactiveScope.UserId);

    /// <summary>What this page shows: a replay that was opened by its link, the errand of the room, or the sample.</summary>
    private Errand Shown => Welcome.Shows switch
    {
        Showing.Replay => _replay.Value!,
        Showing.Errand => _errand.Value!,
        _ => Sample.Value,
    };

    private (Showing Shows, bool IsAway) Welcome => Arrival.For(_reach.Value, _errand.Value != null, _replayReach.Value, _replay.Value != null);

    /// <summary>The page shows a shared replay or the sample, and not the errand of this room.</summary>
    private bool IsVisiting => _replay.Value != null || _errand.Value == null;

    private static Allowance AllowanceOf(Used? used) =>
        new Allowance(DateOnly.FromDayNumber(used?.Day ?? 0), used?.Errands ?? 0, used?.Changes ?? 0, used?.Says ?? 0).On(DateOnly.FromDateTime(DateTime.UtcNow));

    /// <summary>What the person on this page has used today.</summary>
    private Allowance Today => AllowanceOf(_used.Value);

    private void Use(Func<Allowance, string?> whyNot, Func<Allowance, Allowance> use)
    {
        string? reason = null;
        _used.UpdateFor(ReactiveScope.UserId, old =>
        {
            var now = AllowanceOf(old);
            reason = whyNot(now);
            now = reason == null ? use(now) : now;
            return new Used(now.Day.DayNumber, now.Errands, now.Changes, now.Says);
        });

        if (reason != null)
        {
            throw new UserException(reason);
        }
    }
}

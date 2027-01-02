return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per room (?room=), which holds one business. The page gives itself a room before it connects (frontend-node/src/lib/place/room.ts)
public record SessionIdentity(string? Room);

/// <param name="Copy">A business that somebody sent. It opens in a new room.</param>
public record ClientParameters(string? Copy = null);

[App]
public partial class WhatIfApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#DDE8C4",
        ["foreground"] = "#2A1E1B",
        ["card"] = "#FFFFFF",
        ["muted"] = "#EEF3E0",
        ["muted-foreground"] = "#56634A",
        ["border"] = "#C9D6AC",
        ["primary"] = "#2A1E1B",
        ["primary-foreground"] = "#FFFFFF",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Rethink Sans",
        ["font-body"] = "Rethink Sans",
        ["font-heading"] = "Fredoka",
        ["text-primary"] = "#2A1E1B",
        ["text-secondary"] = "#2A1E1B",
        ["text-tertiary"] = "#56634A",
        ["text-quaternary"] = "#56634A",
    });

    private readonly Lock _gate = new();

    /// <summary>The business with everything that can be undone.</summary>
    [ServerOnly]
    private readonly Reactive<History> _history = new(History.Of(Board.Of(Examples.All[0].Business)));

    /// <summary>The season that is shown.</summary>
    [ServerOnly]
    private readonly Reactive<Season?> _season = new(null);

    /// <summary>Many seasons. Null while they are being counted for the first time.</summary>
    [ServerOnly]
    private readonly Reactive<Outlook?> _outlook = new(null);

    /// <summary>What is said about the season on the page.</summary>
    [ServerOnly]
    private readonly Reactive<Told> _told = new(new Told("", ""));

    private readonly Reactive<int> _day = new(0);
    private readonly Reactive<bool> _isPaused = new(false);

    /// <summary>What the AI is doing for the room. Only one thing at a time.</summary>
    private readonly Reactive<string?> _working = new(null);

    /// <summary>The slider that somebody holds, so that the others see whose hand it is.</summary>
    [ServerOnly]
    private readonly Reactive<Held?> _held = new(null);

    // Kept from one room to the next, so these can't belong to the instance
    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Mines> _mine = new(new Mines([]));

    /// <summary>What the room was offered in place of a business that the blocks can't carry.</summary>
    [ServerOnly]
    private readonly Reactive<Offer?> _offer = new(null);

    private readonly ClientReactive<string> _words = new("");
    /// <summary>The key of the menu that is open.</summary>
    private readonly ClientReactive<string?> _menu = new(null);

    private readonly ClientReactive<bool> _isLooking = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isComparing = new(false);
    private readonly ClientReactive<bool> _isErasing = new(false);
    private readonly ClientReactive<bool> _isDeleting = new(false);
    private readonly ClientReactive<string?> _copyLink = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    /// <summary>Whose business the room holds. Empty while it is one of the examples and nobody has changed it.</summary>
    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Author>> _authors = new([]);

    /// <param name="Text">What happened, in a sentence or two.</param>
    /// <param name="Cannot">What the simulation can't show, or empty.</param>
    public sealed record Told(string Text, string Cannot);

    /// <param name="Why">What can't be modelled, in a sentence.</param>
    /// <param name="Text">The sentence that offers the nearest thing.</param>
    /// <param name="Nearest">The nearest thing, or null when there is none.</param>
    /// <param name="By">Who described the business.</param>
    public sealed record Offer(string Why, string Text, Business? Nearest, IReadOnlyList<Search> Searches, string By);

    /// <summary>The shown season, without and with the change.</summary>
    public sealed record Season(Business Now, SeasonResult NowResult, Business? Then, SeasonResult? ThenResult);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Businesses, int Questions);

    /// <summary>A business in a person's own list.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Mine(string Room, string Name, int Day);

    [Ikon.Teleport.Teleport]
    public sealed partial record Mines(List<Mine> All);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in room {Room}: {args.Exception.GetType().Name} {args.Exception.StackTrace}");
            _problem.Value = "That didn’t work. Try again.";
        };

        app.OnStarting(async () =>
        {
            await OpenRoomAsync();
            Show(isNewDay: true);
            RunClockAsync(app.StoppingToken).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) =>
        {
            _hands.Come(context.SessionId);
            await OpenRoomAsync();

            if (parameters.Copy is { } copy)
            {
                await OpenCopyAsync(copy, context.SessionId);
            }

            await TidyMineAsync();
        });

        app.OnClientLeft(async context => await LeaveAsync(context.SessionId));
        ListenToHands();
        UI.Root([Page.Default], content: Render);
    }

    private static string NewId() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    // Files and lists name a person only by a hash, which is enough to find the person's part again
    private static string HashOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"whatif:{userId}")))[..24];

    private static string Me => HashOf(ReactiveScope.UserId);

    /// <summary>The room in the address, or null when no page made it. Then nothing is kept: such a name could point to another file.</summary>
    private string? Room { get; } = Cabinet.IsRoom(app.SessionIdentity.Room) ? app.SessionIdentity.Room : null;

    private Board Board => _history.Value.Now;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Counts one more use for the person, in whatever room they are.</summary>
    /// <exception cref="UserException">The day's limit is reached.</exception>
    private async Task UseAsync(Costly what)
    {
        await _used.LoadForAsync(ReactiveScope.UserId);

        string? reason = null;

        // Checked and counted in one step, so that two presses at once can't both be the last one. It runs again on top of what
        // another room of the same person wrote meanwhile; two rooms at the very same moment can still get one more than the limit
        _used.Update(used =>
        {
            (var after, reason) = Read(used).Use(what);
            return new Used(after.Day.DayNumber, after.Businesses, after.Questions);
        });

        if (reason != null)
        {
            throw new UserException(reason);
        }

        static Allowance Read(Used? used) => new Allowance(DateOnly.FromDayNumber(used?.Day ?? 0), used?.Businesses ?? 0, used?.Questions ?? 0).On(Today);
    }
}

return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per meadow (?room=). The page gives itself a meadow before it connects (frontend-node/src/lib/meadow/room.ts), except to show one creature's page
public record SessionIdentity(string? Room);

/// <param name="Beast">The creature whose page a link opens.</param>
/// <param name="Cam">Set on a phone that is the camera of a meadow shown on a larger screen.</param>
/// <param name="Bring">A creature to take into this meadow.</param>
public record ClientParameters(string? Beast = null, string? Cam = null, string? Bring = null);

[App]
[PersonalData("doodlebeast_used", "user_id")]
public partial class DoodlebeastApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F4EEDD",
        ["foreground"] = "#2B2A33",
        ["card"] = "#FFFDF6",
        ["muted"] = "#EDE5D0",
        ["muted-foreground"] = "#6B6558",
        ["border"] = "#D9CFB6",
        ["primary"] = "#E8452C",
        ["primary-foreground"] = "#FFFDF6",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Patrick Hand",
        ["font-body"] = "Patrick Hand",
        ["font-heading"] = "Gochi Hand",
        ["text-primary"] = "#2B2A33",
        ["text-secondary"] = "#2B2A33",
        ["text-tertiary"] = "#6B6558",
        ["text-quaternary"] = "#6B6558",
    });

    private const int MostMine = 60;

    private readonly Lock _gate = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>Where everybody is. Changed only under <see cref="_gate"/>.</summary>
    private readonly Meadow _meadow = new(Random.Shared.Next());

    /// <summary>The creatures of this meadow. They carry a hash of who drew each, so a page gets only what <see cref="MeadowNodes"/> makes of them.</summary>
    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Beast>> _beasts = new([]);

    /// <summary>What every creature is doing and saying, as the browsers get it.</summary>
    private readonly Reactive<string> _scene = new("");

    /// <summary>The same in words, for whoever can't see the meadow: who is with whom, and what is being said.</summary>
    private readonly Reactive<string> _happening = new("");

    private readonly List<Said> _said = [];

    /// <summary>What the person of this page has used today, as the database last said. The database counts and refuses. This copy only lets a page say so before somebody tries.</summary>
    [ServerOnly]
    private readonly ClientReactive<Allowance?> _today = new(null);

    /// <summary>The album of this page's person, read from the files when it is opened. Nothing of it is kept between visits.</summary>
    private readonly ClientReactive<IReadOnlyList<Mine>> _album = new([]);

    // Earlier versions kept each person's counts and album in these two values, which the platform stores for each person. They are declared as they were,
    // names included, because that is how the platform finds what it stored. MoveOldStateAsync empties them when their person comes
    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Mines> _mine = new(new Mines([]));

    /// <summary>The drawing on the sheet to draw on is still wanted: it was sent and is no creature yet, so the sheet shows it again after a refusal.</summary>
    private readonly ClientReactive<bool> _keepsDrawing = new(false);

    private readonly ClientReactive<string?> _chosen = new(null);
    private readonly ClientReactive<Panel> _panel = new(Panel.None);
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<bool> _isRenaming = new(false);
    private readonly ClientReactive<bool> _isMenuOpen = new(false);
    private readonly ClientReactive<bool> _isBusy = new(false);

    /// <summary>The microphone of this page is held down.</summary>
    private readonly ClientReactive<bool> _isHeld = new(false);

    /// <summary>The day's last press of the microphone is over and its words are still on their way, so the microphone stays for them.</summary>
    private readonly ClientReactive<bool> _isOwed = new(false);

    /// <summary>The microphone was taken from a press that was held too long, and comes back in a moment.</summary>
    private readonly ClientReactive<bool> _isCut = new(false);

    /// <summary>How many presses of the microphone this page has begun, by which a late timer knows whether its press is still the one held.</summary>
    [ServerOnly]
    private readonly ClientReactive<int> _presses = new(0);
    private readonly ClientReactive<string?> _problem = new(null);

    /// <summary>The drawing of this page that is becoming a creature. Nobody else gets it.</summary>
    [ServerOnly]
    private readonly ClientReactive<Making?> _making = new(null);

    /// <summary>The creature that a link to its page opened.</summary>
    [ServerOnly]
    private readonly ClientReactive<Beast?> _page = new(null);
    private readonly ClientReactive<bool> _isPageMissing = new(false);
    private readonly ClientReactive<bool> _isPageUnreachable = new(false);

    private IReadOnlyList<Beast> _examples = [];

    /// <summary>Whether the meadow's creatures were read. A page that sees false says that the meadow can't be reached.</summary>
    private readonly Reactive<bool> _isLoaded = new(false);
    private readonly SemaphoreSlim _opening = new(1);
    private volatile bool _isSaveOwed;

    private enum Panel { None, Make, Draw, Camera, Album, Invite, Share, About, Erase }

    /// <summary>A creature in a person's album.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Mine(string Id, string Name, string Url);

    /// <summary>The album as earlier versions stored it for each person. Only <see cref="MoveOldStateAsync"/> reads it.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Mines(List<Mine> All);

    /// <summary>A day's counts as earlier versions stored them for each person. Only <see cref="MoveOldStateAsync"/> reads it.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Beasts, int Talks, int Names, int Presses);

    /// <param name="Words">What is happening, in a word or two.</param>
    /// <param name="Cut">The cut-out as a data address, once there is one.</param>
    /// <param name="Problem">Why there will be no creature.</param>
    public sealed record Making(string Words, string Cut = "", string? Problem = null);

    /// <summary>A line a creature says, between two moments on the meadow's clock.</summary>
    public sealed record Said(string Id, string Text, double At, double Until);

    /// <summary>The meadow of this instance, when the page named one that a page could have made.</summary>
    private string? Room => app.SessionIdentity.Room is { } room && IsId(room) ? room : null;

    private bool IsPage => app.ClientParameters.Beast != null;

    private bool IsCamera => app.ClientParameters.Cam != null;

    private double Now => _clock.Elapsed.TotalSeconds;

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            _isBusy.Value = false;

            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in a meadow: {TraceOf(args.Exception)}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            _examples = await ReadExamplesAsync();
            await CreateTablesAsync();

            if (Room is { } room)
            {
                await OpenMeadowAsync(room);
            }
            else
            {
                // A page gives itself a meadow before it connects. Whatever comes without one sees the examples and can keep nothing.
                // A restart of the run keeps what the page was shown, and the meadow itself starts empty
                _beasts.Value = [];

                foreach (var example in _examples)
                {
                    Enter(example, isNew: false);
                }

                _isLoaded.Value = true;
            }

            Task.Run(() => LiveAsync(app.StoppingToken)).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) =>
        {
            ArriveAsync(context.UserId, context.ClientSessionId).ObserveInBackground();

            if (parameters.Beast is { } id)
            {
                try
                {
                    // On its own page it has the name it was made with
                    var beast = (await ReadCreatureAsync(id))?.In(null);
                    _page.SetFor(context.ClientSessionId, beast);
                    _isPageMissing.SetFor(context.ClientSessionId, beast == null);
                }
                catch (Exception e)
                {
                    // The page says that it can't be reached, which is another thing than a creature that is gone
                    Log.Instance.Warning($"The page of creature {Mark(id)} could not be read: {NameOf(e)}");
                    _isPageUnreachable.SetFor(context.ClientSessionId, true);
                }

                return;
            }

            // A meadow that couldn't be read when the instance started is read again for whoever comes
            if (!_isLoaded.Value && Room is { } room)
            {
                await OpenMeadowAsync(room);
            }

            // Its maker may have deleted a creature elsewhere while the meadow was empty
            await DropGoneAsync();

            if (parameters.Bring is { } bring)
            {
                await BringAsync(bring, context.ClientSessionId);
            }
        });

        UI.Root([Page.Default], content: Render);
    }

    private static string NewId() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    /// <summary>A room is named by the page, so only what the page could have made is a room.</summary>
    private static bool IsId(string id) => id.Length is >= 12 and <= 32 && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c));

    // Files name a person only by a hash, which is enough to find the person's creatures again
    private static string HashOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"doodlebeast:{userId}")))[..24];

    private static string Me => HashOf(ReactiveScope.UserId);

    /// <summary>This meadow as a creature's file names it: by a hash, because a meadow's address lets anybody in.</summary>
    private string? Here => Room is { } room ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"doodlebeast-meadow:{room}")))[..24] : null;

    /// <summary>A creature's id is the key to its page, so the log gets a short hash of it, by which the lines about one creature still find each other.</summary>
    private static string Mark(string id) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8];

    /// <summary>What went wrong, without the exception's own words: a file's path holds a meadow's address, and a model's service may repeat what it was sent.</summary>
    private static string NameOf(Exception e) => e.InnerException == null ? e.GetType().Name : $"{e.GetType().Name} ({e.InnerException.GetType().Name})";

    private static string TraceOf(Exception e) => $"{NameOf(e)}\n{e.StackTrace}";

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>What the person of this page has used today, as far as the page knows.</summary>
    private Allowance UsedToday => UsedOf(ReactiveScope.ClientId);

    private Allowance UsedOf(int client) => (_today.ValueFor(client) ?? new Allowance(Today)).On(Today);

    /// <summary>Counts one more of what costs money against the person's day, in the database, which checks the limit in the same statement. So the limit holds in every meadow at once.</summary>
    /// <exception cref="UserException">The day's limit of this kind is used up, or the count could not be saved. Either way the paid service is not used.</exception>
    private async Task UseAsync(string userId, int client, Costly what)
    {
        int? used;

        try
        {
            used = await CountAsync(userId, what).WaitAsync(LongestCount);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A use of {what} by user {userId} could not be counted, so it was refused: {NameOf(e)}");
            throw new UserException("That couldn't be counted just now, so it wasn't done. Try again in a moment.");
        }

        _today.SetFor(client, UsedOf(client).With(what, used ?? Allowance.Most(what)));

        if (used == null)
        {
            throw new UserException(Allowance.UsedUp(what));
        }
    }

    /// <summary>Runs the meadow while somebody looks at it: twice a second the creatures that finished something start something new.</summary>
    private async Task LiveAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(0.5));
        var (seen, lookedForGone) = (-1, 0.0);

        while (await NextAsync())
        {
            if (app.Clients.Count == 0 || !_isLoaded.Value)
            {
                continue;
            }

            try
            {
                lock (_gate)
                {
                    var now = Now;

                    foreach (var met in _meadow.Step(now))
                    {
                        Speak(met, now);
                    }

                    if (_meadow.Version != seen || _said.RemoveAll(s => s.Until < now) > 0)
                    {
                        seen = _meadow.Version;
                        Show(now);
                    }
                }

                if (Now - lookedForGone > 30)
                {
                    lookedForGone = Now;
                    await DropGoneAsync();

                    // A list that couldn't be written is written again here, so that it doesn't wait for the next change
                    if (_isSaveOwed)
                    {
                        await SaveMeadowAsync();
                    }
                }
            }
            catch (Exception e)
            {
                // The next tick tries again, and a meadow that stands still for a moment is no loss
                Log.Instance.Warning($"A tick of a meadow failed: {NameOf(e)}");
            }
        }

        async Task<bool> NextAsync()
        {
            try
            {
                return await timer.WaitForNextTickAsync(stopping);
            }
            catch (OperationCanceledException)
            {
                // The instance is stopping, and the meadow with it
                return false;
            }
        }
    }

    /// <summary>Sends everybody what the creatures are doing now. Called under <see cref="_gate"/>.</summary>
    private void Show(double now)
    {
        _scene.Value = MeadowNodes.SceneOf(_meadow.Moves, _said, now);

        var names = _beasts.Value.DistinctBy(b => b.Id).ToDictionary(b => b.Id, b => b.Nature.Name);
        var together = _meadow.Moves.OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => m.With != null && names.TryGetValue(m.Id, out var name) && names.TryGetValue(m.With, out var other) ? m.Doing switch
        {
            Doing.Play when string.CompareOrdinal(m.Id, m.With) < 0 => $"{name} plays with {other}.",
            Doing.Chase => $"{name} chases {other}.",
            Doing.Hide => $"{name} hides from {other}.",
            Doing.Give => $"{name} gives {other} a berry.",
            _ => null,
        } : null).OfType<string>();
        var saying = _said.Where(s => s.At <= now + 0.5 && names.ContainsKey(s.Id)).Select(s => $"{names[s.Id]} says: {s.Text}");
        _happening.Value = string.Join(' ', [.. together, .. saying]);
    }

    /// <summary>What two creatures say when they meet: the one that leads first, the other a moment later.</summary>
    private void Speak(Met met, double now)
    {
        var (lead, other) = met.Kind switch
        {
            MeetKind.Chase => (Moment.Chase, Moment.Flee),
            MeetKind.Hide => (Moment.Hide, Moment.Hello),
            MeetKind.Share => (Moment.Share, Moment.Thanks),
            _ => (Moment.Play, Moment.Play),
        };
        Say(met.Lead, lead, now + 0.4);
        Say(met.Other, other, now + 2.2);
    }

    private void Say(string id, Moment moment, double at)
    {
        if (_beasts.Value.FirstOrDefault(b => b.Id == id) is { } beast)
        {
            Say(id, beast.Nature.Lines[moment], at);
        }
    }

    private void Say(string id, string text, double at)
    {
        lock (_gate)
        {
            _said.RemoveAll(s => s.Id == id && s.At >= at - 0.5);
            _said.Add(new Said(id, text, at, at + 2.2 + text.Length * 0.06));
        }
    }

    /// <summary>Puts a creature in the meadow and in the list everybody sees.</summary>
    /// <returns>False when the meadow is full or it is here already.</returns>
    private bool Enter(Beast beast, bool isNew)
    {
        lock (_gate)
        {
            if (!_meadow.Add(beast.Dweller, Now, isNew))
            {
                return false;
            }

            _beasts.Value = [.. _beasts.Value, beast];

            if (isNew)
            {
                Say(beast.Id, Moment.Hello, Now + Meadow.ArriveTime - 0.6);
            }

            Show(Now);
            return true;
        }
    }

    private bool Leave(string id)
    {
        lock (_gate)
        {
            if (!_meadow.Remove(id))
            {
                return false;
            }

            _beasts.Value = [.. _beasts.Value.Where(b => b.Id != id)];
            _said.RemoveAll(s => s.Id == id);
            Show(Now);
            return true;
        }
    }
}

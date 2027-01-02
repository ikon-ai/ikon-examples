return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per hall (?room=). Without a room, the page shows a herd of computer animals and offers to host a stampede or to join one by its code.
public record SessionIdentity(string? Room);

/// <param name="Stage">Asks for the big screen. Every other page in a room is a phone with an animal.</param>
public record ClientParameters(string? Stage);

/// <summary>Where a page's person stands with the herd.</summary>
public enum Standing
{
    In,

    /// <summary>The herd has no place left.</summary>
    Full,

    /// <summary>They deleted their data, or have not joined.</summary>
    Out,
}

/// <summary>What a phone knows about its own animal. Each page gets only its own.</summary>
public sealed record Mine(int Place, int Team, int Species, string? Name, Standing Standing);

[App]
[PersonalData("stampede_used", "user_id")]
// A hall of phones needs more memory than the smallest server has, and a second processor: 300 phones kept up to half of one busy when measured
[ComputeProfile("halls", ComputeShape.Standard8, IdentityKeys = ["Room"])]
public partial class StampedeApp(IApp<SessionIdentity, ClientParameters> app)
{
    // No 0 or O and no 1 or I, so that a code is read right from the back of a hall
    private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 5;

    /// <summary>Computer animals on the page without a room, and the most a host can add to a hall.</summary>
    private const int DemoCrowd = 140;
    private const int MostCrowd = 400;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#EAD9B5",
        ["foreground"] = "#2B1D14",
        ["card"] = "#FFF7E3",
        ["card-foreground"] = "#2B1D14",
        ["muted"] = "#DCC89E",
        ["muted-foreground"] = "#6B5443",
        ["border"] = "#2B1D14",
        ["primary"] = "#E2452B",
        ["primary-foreground"] = "#FFF7E3",
        ["destructive"] = "#B3261E",
        ["font-sans"] = "Archivo",
        ["font-body"] = "Archivo",
        ["font-heading"] = "Bowlby One",
        ["text-primary"] = "#2B1D14",
        ["text-secondary"] = "#2B1D14",
        ["text-tertiary"] = "#6B5443",
        ["text-quaternary"] = "#6B5443",
        ["radius"] = "rounded-md",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>Everything that changes the show or the herd holds this: phones send at the same moment as the clock steps.</summary>
    private readonly Lock _gate = new();

    private readonly Show _show = new((uint)Random.Shared.Next(1, int.MaxValue), isLooping: app.SessionIdentity.Room is not { Length: > 0 });

    /// <summary>Whose animal each phone's page steers. A user id never goes to a page.</summary>
    private readonly Dictionary<int, string> _keys = [];

    /// <summary>The pages that are open, and whether each is a big screen.</summary>
    private readonly Dictionary<int, bool> _pages = [];

    private int[] _everyone = [];
    private int[] _screens = [];

    /// <summary>Who opened the first big screen of this room, and the phones that came before it. Hold <see cref="_gate"/>.</summary>
    private readonly Door _door = new();

    /// <summary>Who opened the first big screen of this room (<see cref="Door.Host"/>). Only their big screens have the controls and the voice.</summary>
    [ServerOnly]
    private readonly Reactive<string?> _host = new(null);

    /// <summary>What the big screen's buttons depend on. Only big screens read it, so a change redraws no phone.</summary>
    [ServerOnly]
    private readonly Reactive<Look> _look = new(new Look(Phase.Lobby, false, 0));

    [ServerOnly]
    private readonly Reactive<bool> _wantsVoice = new(true);

    [ServerOnly]
    private readonly Reactive<string?> _hostNotice = new(null);

    private readonly ClientReactive<Mine?> _mine = new(null);
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<bool> _isNaming = new(false);
    private readonly ClientReactive<string> _codeDraft = new("");
    private readonly ClientReactive<bool> _isAboutOpen = new(false);
    private readonly ClientReactive<bool> _isDeleted = new(false);
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<string?> _notice = new(null);

    private int _botsMade;

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

    /// <summary>The room's name is a code as this app makes them. Anything else that somebody wrote into the address is no hall, and is never shown.</summary>
    private bool IsHall => app.SessionIdentity.Room is { Length: CodeLength } room && room.All(c => CodeLetters.Contains(c));

    /// <summary>The room in the log. A code lets anybody into the room, so the log has a random mark that only tells two rooms apart.</summary>
    private string RoomTag { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    /// <param name="Phase">The phase of the show.</param>
    /// <param name="IsVoiced">A voice says the commentator's lines in this show.</param>
    /// <param name="Bots">Computer animals in the herd.</param>
    private sealed record Look(Phase Phase, bool IsVoiced, int Bots);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in room {RoomTag}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        // Nothing here waits for the database: a hall opens also when it is slow or away, and plays without names and without a voice
        app.OnStarting(async () =>
        {
            if (!InRoom)
            {
                lock (_gate)
                {
                    AddCrowd(DemoCrowd);
                }
            }
            else
            {
                // A room that was cut off for a moment may not have heard of a deletion, so it reads the marks of the deletions then
                SomebodyForgotten.Subscribe(somebody => ForgetHere(somebody.UserId), onMissed: () => ForgetMissedAsync().ObserveInBackground(e => Log.Instance.Warning($"Room {RoomTag} could not read who deleted their data meanwhile: {e.GetType().Name}")));
            }

            Task.Run(RunAsync).ObserveInBackground(e => Log.Instance.Error($"The clock of room {RoomTag} stopped: {e.GetType().Name}"));
            Task.Run(SpeakAsync).ObserveInBackground(e => Log.Instance.Error($"The commentator of room {RoomTag} stopped: {e.GetType().Name}"));
            Task.Run(CheckNamesAsync).ObserveInBackground(e => Log.Instance.Error($"The name checks of room {RoomTag} stopped: {e.GetType().Name}"));
        });

        // Hundreds arrive within a minute, so arriving waits for nothing: no database, no AI
        app.OnClientJoined(async (context, parameters) => Arrive(context.ClientSessionId, context.UserId, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        app.OnMessage<HerdInput>(async (input, client) => Hear(client, input));

        UI.Root([Page.Default], content: Render);
    }

    private static bool IsScreen(ClientParameters parameters) => parameters.Stage is { Length: > 0 };

    private void Arrive(int page, string userId, ClientParameters parameters)
    {
        if (InRoom && !IsHall)
        {
            return;
        }

        // The page without a room is all big screen: it shows the computer herd
        var isScreen = !InRoom || IsScreen(parameters);
        List<(int Page, Mine Mine)> seated = [];
        string? host;

        lock (_gate)
        {
            _pages[page] = isScreen;

            if (InRoom && isScreen)
            {
                // The phones that came before the room was a hall get their animals now
                seated = [.. _door.Screen(userId).Select(waited => (waited.Page, Seat(waited.Page, waited.UserId)))];
            }
            else if (InRoom && _door.Phone(page, userId))
            {
                seated = [(page, Seat(page, userId))];
            }

            host = _door.Host;
            ListPages();
        }

        if (InRoom && _host.Value != host)
        {
            _host.Value = host;
        }

        foreach (var (phone, mine) in seated)
        {
            if (phone == page)
            {
                _mine.SetFor(phone, mine);
            }
            else
            {
                Tell(phone, mine);
            }
        }

        // Nobody touches a big screen during a show, and a phone that is tilted or held isn't touched either
        if (InRoom)
        {
            KeepAwakeAsync(page).ObserveInBackground();
        }
    }

    /// <summary>Gives the page's person their animal. Call it holding <see cref="_gate"/>.</summary>
    private Mine Seat(int page, string userId)
    {
        var before = _show.Herd.Here;
        var animal = _show.Herd.Join(userId, _show.Tick);

        if (animal == null)
        {
            return new Mine(-1, 0, 0, null, Standing.Full);
        }

        _keys[page] = userId;
        _since.TryAdd(userId, _keeper.Now);
        Grew(before);
        return new Mine(animal.Place, animal.Team, animal.Species, animal.Name, Standing.In);
    }

    private void Depart(int page)
    {
        lock (_gate)
        {
            _pages.Remove(page);
            _door.Leave(page);

            // The animal stays while another page of its person is open
            if (_keys.Remove(page, out var userId) && !_keys.ContainsValue(userId))
            {
                _show.Herd.Leave(userId, _show.Tick);
            }

            ListPages();
        }
    }

    private void ListPages()
    {
        _everyone = [.. _pages.Keys];
        _screens = [.. _pages.Where(p => p.Value).Select(p => p.Key)];
    }

    private void Hear(int page, HerdInput input)
    {
        lock (_gate)
        {
            if (_keys.TryGetValue(page, out var userId) && _show.Herd.Find(userId) is { } animal)
            {
                _show.Hear(animal, input.Round, input.Steer, input.Taps, input.Hold, input.Beats);
                _heard++;
            }
        }
    }

    /// <summary>Tells one page about its own animal. The page may have closed, which is fine.</summary>
    private void Tell(int page, Mine mine)
    {
        try
        {
            _mine.SetFor(page, mine);
        }
        catch (Exception e)
        {
            // A page that has closed has nothing to show it on
            Log.Instance.Debug($"A page of room {RoomTag} had closed before it heard of its animal: {e.GetType().Name}");
        }
    }

    private static async Task KeepAwakeAsync(int page)
    {
        try
        {
            await ClientFunctions.KeepScreenAwakeAsync(true, page);
        }
        catch (Exception e)
        {
            // The game can be played anyway, by touching the screen now and then
            Log.Instance.Debug($"The screen of a page may go to sleep: {e.GetType().Name}");
        }
    }

    /// <summary>Adds computer animals. Call it holding <see cref="_gate"/>.</summary>
    private int AddCrowd(int count)
    {
        var before = _show.Herd.Here;
        var added = 0;

        for (; added < count && _show.Herd.All.Count(a => a.IsBot) < MostCrowd; added++)
        {
            if (_show.Herd.Join($"bot:{_botsMade++}", _show.Tick, isBot: true, skill: _show.Dice.Between(0.15f, 1f)) == null)
            {
                break;
            }
        }

        Grew(before);
        return added;
    }

    // The sizes of a herd that the commentator calls out
    private static readonly int[] Sizes = [10, 25, 50, 100, 150, 200, 300, 400, 500, 600];

    private void Grew(int before)
    {
        var here = _show.Herd.Here;

        if (_show.Phase == Phase.Lobby && Sizes.LastOrDefault(s => s <= here) is var size && size > before)
        {
            _show.News.Add(new News(What.HerdGrew, size));
        }
    }

    private static string NewCode() => RandomNumberGenerator.GetString(CodeLetters, CodeLength);

    /// <summary>The path of the big screens, which is a surface of its own in the config: the only one that opens a media connection, for the voice.</summary>
    private const string ScreenPath = "/screen";

    private Task HostAsync() => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewCode(), stage = 1 }, ScreenPath));

    private Task EnterRoomAsync()
    {
        var code = new string([.. _codeDraft.Value.Where(char.IsLetterOrDigit)]).ToUpperInvariant();

        if (code.Length != CodeLength || code.Any(c => !CodeLetters.Contains(c)))
        {
            throw new UserException($"A code has {CodeLength} letters and numbers. It is on the big screen.");
        }

        return ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = code }));
    }

    /// <summary>This page is a big screen of the person who opened the room: it has the controls and the voice.</summary>
    private bool IsHostScreen(int page, string userId) => InRoom && _pages.GetValueOrDefault(page) && userId == _host.Value;

    private void RequireHost()
    {
        bool isHost;

        lock (_gate)
        {
            isHost = IsHostScreen(ReactiveScope.ClientId, ReactiveScope.UserId);
        }

        if (!isHost)
        {
            throw new UserException("Only the big screen of the person who opened this room can do that.");
        }
    }

    private async Task StartAsync()
    {
        RequireHost();
        string? why;

        lock (_gate)
        {
            why = _show.WhyNotStart();
        }

        if (why != null)
        {
            throw new UserException(why);
        }

        // A voice costs money, so a show with one is counted for whoever starts it, before anything is said. The count waits at most
        // Keeper.Patience, and a show whose count did not answer starts without a voice
        var isVoiced = false;
        string? notice = null;

        if (_wantsVoice.Value)
        {
            try
            {
                notice = await _keeper.WhyNotAsync(ReactiveScope.UserId, Costly.Show);
                isVoiced = notice == null;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Could not count a show for room {RoomTag}, so it has no voice: {e.GetType().Name}");
                notice = "The voice can't be reached right now. The commentator goes on in writing.";
            }
        }

        lock (_gate)
        {
            // Two presses, or two big screens: the first one started it
            if (_show.WhyNotStart() != null)
            {
                return;
            }

            _show.Start();
            (_isVoiced, _spoken, _written) = (isVoiced, 0, 0);
            _showNumber++;
        }

        _hostNotice.Value = notice;
        _problem.Value = null;
    }

    /// <summary>Whether the next show has a voice. It is the room's setting, the same on every big screen of the host.</summary>
    private void SetVoice(bool isOn)
    {
        RequireHost();
        _wantsVoice.Value = isOn;
    }

    private void End()
    {
        RequireHost();

        lock (_gate)
        {
            _show.End();
            _isVoiced = false;
            _showNumber++;
        }

        Hush();
    }

    private void ChangeCrowd(int count)
    {
        RequireHost();

        lock (_gate)
        {
            if (count > 0)
            {
                AddCrowd(count);
            }
            else
            {
                _show.Herd.RemoveBots();
            }
        }
    }

    /// <summary>Gives the person at the big screen an animal, steered with the keys, so that one computer is enough to try a show.</summary>
    private void PlayHere()
    {
        RequireHost();
        var page = ReactiveScope.ClientId;
        Mine mine;

        lock (_gate)
        {
            mine = Seat(page, ReactiveScope.UserId);
        }

        _mine.Value = mine;
    }

    private void JoinAgain()
    {
        var page = ReactiveScope.ClientId;
        Mine mine;

        lock (_gate)
        {
            if (!_pages.ContainsKey(page))
            {
                return;
            }

            mine = Seat(page, ReactiveScope.UserId);
        }

        _mine.Value = mine;
        _isDeleted.Value = false;
    }
}

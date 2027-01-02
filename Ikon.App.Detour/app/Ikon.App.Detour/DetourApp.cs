return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per group of friends (?room=). The page gives itself a room when its address has none (frontend-node/src/main.tsx).
public record SessionIdentity(string? Room);

/// <param name="Ride">A hunt that somebody shared.</param>
public record ClientParameters(string? Ride = null);

[App]
public partial class DetourApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#14304A",
        ["foreground"] = "#FFFFFF",
        ["card"] = "#1B4468",
        ["card-foreground"] = "#FFFFFF",
        ["muted"] = "#255983",
        ["muted-foreground"] = "#BFD8EA",
        ["border"] = "#4A7BA3",
        ["bg-secondary"] = "#2C638F",
        ["bg-tertiary"] = "#2C638F",
        ["bg-tertiary-hover"] = "#37749F",
        ["bg-transparent-hover"] = "#2C638F",
        ["primary"] = "#FFC24B",
        ["primary-foreground"] = "#14304A",
        ["destructive"] = "#FF9A85",
        ["font-sans"] = "Gabarito",
        ["font-body"] = "Gabarito",
        ["font-heading"] = "Gabarito",
        ["text-primary"] = "#FFFFFF",
        ["text-secondary"] = "#FFFFFF",
        ["text-tertiary"] = "#BFD8EA",
        ["text-quaternary"] = "#BFD8EA",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();
    private readonly Reactive<ImmutableList<Rider>> _riders = new([]);
    private readonly Reactive<Run> _run = new(new Run(FirstHunt.Hunt, 1));

    // Holds no names, so nothing in it has to be erased when a person deletes their account
    [ServerOnly] private readonly PersistentReactive<ImmutableList<Ridden>> _hunts = new([]);

    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<Placement> _placement = new(new Placement(0, FirstHunt.Start.X, FirstHunt.Start.Y, 0));
    private readonly ClientReactive<bool> _quiet = new(false);
    private readonly ClientReactive<string?> _link = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    private City _city = new([], []);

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

            Log.Instance.Error($"A press failed in room {Room}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        _city = City.Read(await app.Files.Private.ReadTextAsync("places.json"));

        app.OnClientJoined(async (context, parameters) =>
        {
            if (Room.Length == 0)
            {
                // A page that connected before it could name its own room
                var room = Guid.NewGuid().ToString("n")[..10];
                await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room, ride = parameters.Ride }), context.ClientSessionId);
                return;
            }

            Join(context);

            if (parameters.Ride is { Length: > 0 } ride)
            {
                await OpenSharedAsync(context.ClientSessionId, ride);
            }
        });

        app.OnStarting(async () => SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { }));
        app.OnClientLeft(async context => Leave(context.ClientSessionId, context.UserId));
        ListenToRiders();

        UI.Root([Page.Default], content: Render);
    }

    private void Join(Context context)
    {
        var (client, userId) = (context.ClientSessionId, context.UserId);

        lock (_gate)
        {
            var riders = _riders.Value;
            var color = Enumerable.Range(0, Rider.Colors.Length).FirstOrDefault(c => riders.All(r => r.Color != c));

            // Nobody waits for their name: they set off under their colour, and the name follows when it has been read
            var rider = new Rider(client, color, Rider.Colors[color].Name);
            _riders.Value = [.. riders.Where(r => r.Id != rider.Id), rider];
            _nameDraft.SetFor(rider.Id, rider.Name);
            Place(rider);

            if (Rules.Fresh(_hunts.Value, Today) is var fresh && !ReferenceEquals(fresh, _hunts.Value))
            {
                _hunts.Value = fresh;
            }
        }

        MeetAsync(userId).ObserveInBackground();
    }

    private async Task MeetAsync(string userId)
    {
        try
        {
            await KnowAsync(userId);
        }
        catch (UserException)
        {
            // It is in the log where it failed. They ride under their colour, and it is read again when they ask for something
        }
    }

    private void Leave(int client, string userId)
    {
        lock (_gate)
        {
            _riders.Value = _riders.Value.RemoveAll(r => r.Id == client);
            _tracks.TryRemove(client, out _);
        }

        // The room lets go of what it read for somebody who has left, so it is read again when they come back
        if (app.Clients.All(c => c.UserId != userId || c.SessionId == client))
        {
            _known.TryRemove(userId, out _);
        }
    }

    /// <summary>Riders and the guide change the hunt at the same moment, so every change goes through here.</summary>
    private Run Change(Func<Run, Run> change)
    {
        Run before, after;

        lock (_gate)
        {
            before = _run.Value;
            after = change(before);
            _run.Value = after;

            if (after.IsDone && !before.IsDone)
            {
                _hunts.Value = Rules.Remember(_hunts.Value, after, Today);
            }
        }

        // The clue is read aloud when it is new, and the first one when somebody sets off
        if (after.Clue is { } clue && after.Began != null && (before.Began == null || before.Number != after.Number || before.Found.Count != after.Found.Count))
        {
            Say(clue.Riddle);
        }

        return after;
    }

    /// <summary>Starts a hunt for everybody in the room.</summary>
    /// <param name="fromStart">Takes the riders to where the hunt begins. Without it, they go on from where they are.</param>
    private void Begin(Hunt hunt, double? toBeat, bool fromStart)
    {
        lock (_gate)
        {
            Change(run => new Run(hunt, run.Number + 1, toBeat) { Began = fromStart ? null : DateTimeOffset.UtcNow });

            if (fromStart)
            {
                _tracks.Clear();

                foreach (var rider in _riders.Value)
                {
                    Place(rider);
                }
            }
        }
    }

    private void AskForHelp()
    {
        if (Rules.WhyNotHelp(_run.Value) is { } reason)
        {
            throw new UserException(reason);
        }

        var hint = _run.Value is { Help: 0, Clue: { } clue } ? clue.Hint : null;
        Change(Rules.Help);

        if (hint != null)
        {
            Say(hint);
        }
    }

    // ---------- the room's hunts ----------

    /// <summary>Rides a hunt from the room's list again.</summary>
    private async Task RideAgainAsync(Ridden ridden)
    {
        var hunt = await CheckedAsync(ridden.Hunt);

        lock (_gate)
        {
            _hunts.Value = hunt == null ? _hunts.Value.RemoveAll(h => h.Hunt.Id == ridden.Hunt.Id) : [.. _hunts.Value.Select(h => h.Hunt.Id == hunt.Id ? h with { Hunt = hunt, RiddenOn = Today } : h)];
        }

        if (hunt == null)
        {
            throw new UserException("That hunt can't be ridden any more.");
        }

        Begin(hunt, ridden.Best, fromStart: true);
    }

    /// <summary>Anybody in the room can take a hunt off its list, such as one that was written from their own wish.</summary>
    private void Remove(Ridden ridden)
    {
        lock (_gate)
        {
            _hunts.Value = _hunts.Value.RemoveAll(h => h.Hunt.Id == ridden.Hunt.Id);
        }
    }

    /// <summary>A hunt whose words have been checked for all ages. One that was kept or shared before that check existed gets it now.</summary>
    /// <returns>Null when the words were refused.</returns>
    /// <exception cref="UserException">They could not be checked.</exception>
    private async Task<Hunt?> CheckedAsync(Hunt hunt)
    {
        if (hunt.IsChecked)
        {
            return hunt;
        }

        try
        {
            return await IsForAllAgesAsync(hunt.Words) ? hunt with { IsChecked = true } : null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Hunt {hunt.Id} could not be checked in room {Room}: {e.GetType().Name}");
            throw new UserException("That hunt couldn't be checked. Try again.");
        }
    }

    // ---------- shared hunts ----------

    /// <summary>A shared hunt. Its time to beat is the one its rider had when they shared it.</summary>
    /// <param name="OpenedOn">The day it was last opened, as <see cref="DateOnly.DayNumber"/>. Writing it keeps the file from growing old.</param>
    private sealed record Shared(Hunt Hunt, double Seconds, int OpenedOn = 0);

    // Overwritten and deleted content goes at once, so that deleting really deletes
    private static readonly AppFileWriteOptions Kept = new() { IsTemporary = true, MimeType = "application/json" };

    private string _opened = "";

    private static string FolderOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"detour:{userId}")))[..24];

    [GeneratedRegex("^([0-9a-f]{24})-([0-9a-f]{16})$")]
    private static partial Regex SharedPath();

    private static string PathOf(Match link) => $"hunts/{link.Groups[1].Value}/{link.Groups[2].Value}.json";

    private async Task ShareAsync(Ridden ridden)
    {
        var (userId, askedAt) = (ReactiveScope.UserId, DateTimeOffset.UtcNow);
        var hunt = await CheckedAsync(ridden.Hunt) ?? throw new UserException("That hunt can't be shared.");
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Shared(hunt, ridden.Best)))))[..16];
        var folder = FolderOf(userId);
        var json = JsonSerializer.Serialize(new Shared(hunt, ridden.Best, Today));

        if (await _keeping.SaveAsync(folder, askedAt, () => app.Files.Private.WriteTextAsync($"hunts/{folder}/{id}.json", json, Kept)))
        {
            _link.Value = $"{folder}-{id}";
        }
    }

    /// <summary>Takes back the hunt that was just shared.</summary>
    private async Task StopSharingAsync()
    {
        OnlyHumansAct.Require("stop sharing");

        if (_link.Value is { } shared && SharedPath().Match(shared) is { Success: true } link && link.Groups[1].Value == FolderOf(ReactiveScope.UserId))
        {
            await _keeping.SaveAsync(link.Groups[1].Value, DateTimeOffset.UtcNow, () => app.Files.Private.DeleteAsync(PathOf(link), permanently: true));
        }

        _link.Value = null;
    }

    private async Task OpenSharedAsync(int client, string ride)
    {
        Hunt? hunt = null;
        var seconds = 0.0;

        if (SharedPath().Match(ride) is { Success: true } link)
        {
            // Through the keeper, so that noting the day never writes a hunt back that its owner has just deleted
            await _keeping.SaveAsync(link.Groups[1].Value, DateTimeOffset.UtcNow, async () =>
            {
                if (!await app.Files.Private.ExistsAsync(PathOf(link)) || JsonSerializer.Deserialize<Shared>(await app.Files.Private.ReadTextAsync(PathOf(link))) is not { } shared)
                {
                    return;
                }

                try
                {
                    (hunt, seconds) = (await CheckedAsync(shared.Hunt), shared.Seconds);
                }
                catch (UserException)
                {
                    // A hunt that can't be checked now is not ridden now. The link works again later
                    return;
                }

                if (hunt != null && (shared.OpenedOn != Today || !shared.Hunt.IsChecked))
                {
                    await app.Files.Private.WriteTextAsync(PathOf(link), JsonSerializer.Serialize(new Shared(hunt, seconds, Today)), Kept);
                }
            });
        }

        if (hunt == null)
        {
            _problem.SetFor(client, "That hunt is gone. Here is another one.");
            return;
        }

        // A reload brings the link again, also after the room has slept, and the ride goes on
        var isRiding = _run.Value.Hunt.Id == hunt.Id && _run.Value.ToBeat == seconds;

        if (Interlocked.Exchange(ref _opened, ride) != ride && !isRiding && hunt.Clues.All(c => _city.Find(c.PlaceId) != null))
        {
            Begin(hunt, seconds, fromStart: true);
        }
    }
}

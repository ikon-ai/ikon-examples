return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a world of their own
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="World">The world a shared link opens.</param>
public record ClientParameters(string? World = null);

[App]
[PersonalData("cheatcode_world", "user_id")]
[PersonalData("cheatcode_link", "user_id")]
[PersonalData("cheatcode_use", "user_id")]
public partial class CheatcodeApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFFAF0",
        ["foreground"] = "#2C2430",
        ["card"] = "#FFFFFF",
        ["muted"] = "#F3EADB",
        ["muted-foreground"] = "#6F6472",
        ["border"] = "#2C2430",
        ["primary"] = "#FFC93C",
        ["primary-foreground"] = "#2C2430",
        ["destructive"] = "#C5301E",
        ["font-sans"] = "Bricolage Grotesque",
        ["font-body"] = "Bricolage Grotesque",
        ["font-heading"] = "Bricolage Grotesque",
        ["text-primary"] = "#2C2430",
        ["text-secondary"] = "#2C2430",
        ["text-tertiary"] = "#6F6472",
        ["text-quaternary"] = "#6F6472",
    });

    // Worlds were kept here before they had a table. A world that is still here moves to the table when its person opens the app
    [ServerOnly]
    private readonly PersistentUserReactive<IReadOnlyList<Cheat>> _mine = new([]);

    // The world in one window, with the words its person asked for: the page gets only the names and the code
    [ServerOnly]
    private readonly ClientReactive<IReadOnlyList<Cheat>> _cheats = new([]);

    // A world from a link is played without touching the person's own
    private readonly ClientReactive<bool> _visiting = new(false);
    private readonly ClientReactive<int> _round = new(0);
    private readonly ClientReactive<bool> _busy = new(false);
    private readonly ClientReactive<bool> _won = new(false);
    private readonly ClientReactive<bool> _isSharing = new(false);
    private readonly ClientReactive<bool> _isChecking = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<string?> _link = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    // A message for the person that is not an error, for example that the day's limit is reached
    private readonly ClientReactive<string?> _note = new(null);
    private readonly UserReactive<bool> _hasLinks = new(false);
    private readonly UserReactive<bool> _canTalk = new(true);

    private readonly Keeper _keeper = new(new Store(app), new Guard(), TimeProvider.System);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _note.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed for user {UserId}: {args.Exception.GetType().Name} at {args.Exception.TargetSite?.DeclaringType?.Name}.{args.Exception.TargetSite?.Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        await new Store(app).CreateTablesAsync();

        app.OnClientJoined(async (context, parameters) => await OpenAsync(context.ClientSessionId, parameters.World));

        UI.Root([Page.Default], content: Render);
    }

    private async Task OpenAsync(int client, string? shared)
    {
        var (mine, hasLinks, talked, visited) = (ArriveAsync(), _keeper.HasLinksAsync(UserId), _keeper.IsEnoughAsync(UserId, Use.Talk), shared == null ? Task.FromResult<IReadOnlyList<Cheat>?>(null) : _keeper.VisitAsync(shared));
        _cheats.SetFor(client, await mine);
        _hasLinks.SetFor(UserId, await hasLinks);
        _canTalk.SetFor(UserId, !await talked);

        if (shared == null)
        {
            return;
        }

        if (await visited is { } world)
        {
            _cheats.SetFor(client, world);
            _visiting.SetFor(client, true);
        }
        else
        {
            _note.SetFor(client, "That shared world no longer exists. You are in your own world.");
        }
    }

    /// <summary>Reads the person's own world. Opening the app keeps it for another 90 days.</summary>
    private async Task<IReadOnlyList<Cheat>> ArriveAsync()
    {
        var mine = await _keeper.WorldAsync(UserId);

        if (mine.Count == 0 && _mine.ValueFor(UserId) is { Count: > 0 } before)
        {
            mine = await _keeper.ChangeAsync(UserId, _keeper.Now, _ => before) ?? [];
            _mine.SetFor(UserId, []);
        }

        return mine;
    }

    /// <summary>Changes the world in the window. The person's own world changes in all their windows at once.</summary>
    /// <param name="begun">When the person asked for it.</param>
    private async Task ChangeAsync(int client, DateTimeOffset begun, Func<IReadOnlyList<Cheat>, IReadOnlyList<Cheat>> change)
    {
        if (_visiting.ValueFor(client))
        {
            _cheats.SetFor(client, change(_cheats.ValueFor(client)));
            return;
        }

        // The result is null when the person deleted their data after asking for this change, so the change is dropped
        if (await _keeper.ChangeAsync(UserId, begun, change) is { } cheats)
        {
            foreach (var window in app.Clients.Ids.Where(c => !_visiting.ValueFor(c)).ToList())
            {
                _cheats.SetFor(window, cheats);
            }
        }
    }

    private Task SwitchAsync(Cheat cheat, bool on) => ChangeAsync(ReactiveScope.ClientId, _keeper.Now, cheats => [.. cheats.Select(c => c.Id == cheat.Id ? c with { On = on } : c)]);

    private async Task StartOverAsync()
    {
        await ChangeAsync(ReactiveScope.ClientId, _keeper.Now, _ => []);
        _round.Value++;
        _won.Value = false;
    }

    private async Task GoHomeAsync()
    {
        var mine = await _keeper.WorldAsync(UserId);
        _visiting.Value = false;
        _cheats.Value = mine;
        _round.Value++;
        _won.Value = false;
    }

    private async Task OnBrokenAsync(string broken)
    {
        if (_cheats.Value.FirstOrDefault(c => c.Id == broken && c.On) is not { } cheat)
        {
            return;
        }

        Log.Instance.Debug($"Cheat {cheat.Id} of user {UserId} broke in the game and was switched off");
        await SwitchAsync(cheat, on: false);
        _note.Value = $"{cheat.Name} broke, so it is off.";
    }
}

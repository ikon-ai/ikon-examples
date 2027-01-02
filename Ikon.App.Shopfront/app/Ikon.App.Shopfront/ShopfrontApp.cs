return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per campaign (?room=). The page gives itself a room before it connects (frontend-node/src/lib/wall/room.ts), except to show a shop page
public record SessionIdentity(string? Room);

/// <param name="Shop">The shop page that a public link opens.</param>
public record ClientParameters(string? Shop = null);

[App]
public partial class ShopfrontApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F3D9D6",
        ["foreground"] = "#3A0D1C",
        ["card"] = "#FFFAF8",
        ["muted"] = "#F9E9E6",
        ["muted-foreground"] = "#7C4A55",
        ["border"] = "#E4BFBC",
        ["primary"] = "#A3123A",
        ["primary-foreground"] = "#FFFAF8",
        ["radius"] = "rounded-2xl",
        ["font-sans"] = "Figtree",
        ["font-body"] = "Figtree",
        ["font-heading"] = "Bricolage Grotesque",
        ["text-primary"] = "#3A0D1C",
        ["text-secondary"] = "#3A0D1C",
        ["text-tertiary"] = "#7C4A55",
        ["text-quaternary"] = "#7C4A55",
    });

    private readonly Lock _gate = new();

    /// <summary>The campaign of this room. Null while the page shows the examples.</summary>
    [ServerOnly]
    private readonly Reactive<Project?> _project = new(null);

    /// <summary>The photo that is becoming a campaign.</summary>
    [ServerOnly]
    private readonly Reactive<Making?> _making = new(null);

    /// <summary>The change that is being made. Everybody sees it, in the person's words once those are checked, and only one is made at a time.</summary>
    private readonly Reactive<string?> _changing = new(null);

    // Kept from one campaign to the next, so these can't belong to the instance
    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);
    private readonly PersistentGlobalUserReactive<string?> _name = new(null);
    private readonly PersistentGlobalUserReactive<Mines> _mine = new(new Mines([]));

    private readonly ClientReactive<int> _example = new(0);
    private readonly ClientReactive<PieceId?> _piece = new(null);
    private readonly ClientReactive<string> _language = new("");
    private readonly ClientReactive<string> _wish = new("");
    private readonly ClientReactive<string> _noteDraft = new("");
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string> _priceDraft = new("");
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isTaking = new(false);
    private readonly ClientReactive<bool> _isErasing = new(false);
    private readonly ClientReactive<Order?> _order = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    [ServerOnly]
    private readonly ClientReactive<ShopPage?> _page = new(null);

    private IReadOnlyList<Example> _examples = [];
    private int _orders;

    /// <summary>A campaign in a person's own list.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Mine(string Room, string Name, string Picture);

    [Ikon.Teleport.Teleport]
    public sealed partial record Mines(List<Mine> All);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Campaigns, int Changes);

    /// <summary>What the page is asked to turn into files.</summary>
    /// <param name="Number">Never the same twice, so that the page can ask for the same files again.</param>
    /// <param name="Piece">Null for all of them in one zip.</param>
    public sealed record Order(int Number, PieceId? Piece, bool IsReady);

    private bool InRoom => app.ClientParameters.Shop == null;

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
            _examples = await ReadExamplesAsync();

            if (app.SessionIdentity.Room is { } room)
            {
                _project.Value = await ReadProjectAsync(room);
            }
        });

        app.OnClientJoined(async (context, parameters) =>
        {
            if (parameters.Shop is { } shop)
            {
                _page.SetFor(context.ClientSessionId, await ReadPageAsync(shop));
            }
            else
            {
                _nameDraft.SetFor(context.ClientSessionId, _name.ValueFor(context.UserId) ?? "");

                if (_project.Value != null)
                {
                    // Its maker may have deleted it elsewhere while the room was empty
                    KeepAsync().ObserveInBackground();
                }
            }
        });

        UI.Root([Page.Default], content: Render);
    }

    private static string NewId() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    // Files and lists name a person only by a hash, which is enough to find the person's part again
    private static string HashOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"shopfront:{userId}")))[..24];

    private static string Me => HashOf(ReactiveScope.UserId);

    /// <summary>Several people and models change the campaign at once, so every change goes through here.</summary>
    /// <param name="change">Gives null to close the campaign.</param>
    /// <returns>Null when the room has no campaign any more.</returns>
    private Project? Update(Func<Project, Project?> change)
    {
        lock (_gate)
        {
            return _project.Value is { } project ? _project.Value = change(project) : null;
        }
    }

    /// <summary>The room's campaign. A change to an example first makes it the room's own.</summary>
    private Project Own()
    {
        lock (_gate)
        {
            if (_project.Value is { } project)
            {
                return project;
            }

            if (_making.Value != null || _examples.Count == 0)
            {
                throw new UserException("Wait until the campaign is ready.");
            }

            var example = Shown;
            return _project.Value = Project.Of(NewId(), Me, example.Campaign, example.Scenes, DateTimeOffset.UtcNow) with { IsPriceAsked = true };
        }
    }

    /// <summary>What the page shows: the room's campaign, or an example while it has none.</summary>
    private Campaign? Seen => _project.Value?.Now ?? (_examples.Count > 0 ? Shown.Campaign : null);

    private Example Shown => _examples[Math.Clamp(_example.Value, 0, _examples.Count - 1)];

    private void Use(Func<Allowance, string?> whyNot, Func<Allowance, Allowance> use)
    {
        var used = _used.Value ?? new Used(0, 0, 0);
        var now = new Allowance(DateOnly.FromDayNumber(used.Day), used.Campaigns, used.Changes).On(DateOnly.FromDateTime(DateTime.UtcNow));

        if (whyNot(now) is { } reason)
        {
            throw new UserException(reason);
        }

        now = use(now);
        _used.Value = new Used(now.Day.DayNumber, now.Campaigns, now.Changes);
    }
}

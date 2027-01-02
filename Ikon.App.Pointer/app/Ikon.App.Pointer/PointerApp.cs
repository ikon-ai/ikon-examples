return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per person who is helped, whose address is also the invitation for a friend. A page without a room makes one up before it connects (frontend-node/src/room.ts).
public record SessionIdentity(string? Room);

/// <param name="Guide">A guide that a link opens.</param>
public record ClientParameters(string? Guide);

public enum Role
{
    /// <summary>The one whose screen it is.</summary>
    Owner,

    /// <summary>Has opened the link and has to say who they are.</summary>
    AtTheDoor,

    /// <summary>Waits to be let in. Gets nothing of the screen, the words or the voice.</summary>
    Knocking,
    Friend,
    TurnedAway,

    /// <summary>The owner has opened another page since, and that one has the screen.</summary>
    Elsewhere,

    /// <summary>Reads a guide.</summary>
    Reader,
}

[App]
public partial class PointerApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#DCEBC4",
        ["foreground"] = "#1C2B1E",
        ["card"] = "#FFFFFF",
        ["card-foreground"] = "#1C2B1E",
        ["popover"] = "#FFFFFF",
        ["popover-foreground"] = "#1C2B1E",
        ["muted"] = "#EEF4E2",
        ["muted-foreground"] = "#54654F",
        ["border"] = "#C5D8A8",
        ["primary"] = "#1C2B1E",
        ["primary-foreground"] = "#FFFFFF",
        ["font-sans"] = "Lexend",
        ["font-body"] = "Lexend",
        ["font-heading"] = "Lexend",
        ["text-primary"] = "#1C2B1E",
        ["text-secondary"] = "#1C2B1E",
        ["text-tertiary"] = "#54654F",
        ["text-quaternary"] = "#54654F",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();
    private readonly ClientReactive<Role> _role = new(Role.AtTheDoor);
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<string> _draft = new("");
    private readonly ClientReactive<bool> _isQuiet = new(false);

    // The words on the page. They go to the owner and to the friends who were let in, so they are never shared by the whole instance
    private readonly ClientReactive<string> _title = new("");
    private readonly ClientReactive<string> _said = new("");
    private readonly ClientReactive<int> _steps = new(0);

    private string? _ownerUser;
    private int _owner;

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

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters.Guide));
        app.OnClientLeft(async context => await LeaveAsync(context.ClientSessionId));
        ListenToStage();
        ListenToFriends();
        ListenToMicrophone();

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, string? guide)
    {
        var client = context.ClientSessionId;

        // Their IKON Connect or another program can join as the same person, but it has no screen to share
        if (context.ContextType == ContextType.Plugin)
        {
            return;
        }

        if (guide is { Length: > 0 })
        {
            _role.SetFor(client, Role.Reader);
            await OpenGuideAsync(client, context.UserId, guide);
            return;
        }

        lock (_gate)
        {
            _ownerUser ??= context.UserId;
        }

        if (_ownerUser == context.UserId)
        {
            await TakeOverAsync(client);
            PrepareUseAsync(client, context.UserId).ObserveInBackground();
            LoadGuidesAsync(client, context.UserId).ObserveInBackground();
        }
    }

    private async Task PrepareUseAsync(int client, string userId)
    {
        await ReadUseAsync(userId);
        _isTalkedOut.SetFor(client, !Has(userId, Costly.Second));
    }

    /// <summary>Of the owner's pages, the one that was opened last has the screen.</summary>
    private async Task TakeOverAsync(int client)
    {
        int before;

        lock (_gate)
        {
            // They may have left while the page was made ready
            if (app.Clients[client] is null)
            {
                return;
            }

            (before, _owner) = (_owner, client);
            StartOver();
        }

        if (before != 0 && before != client)
        {
            _role.SetFor(before, Role.Elsewhere);
        }

        _role.SetFor(client, Role.Owner);
        ShowVisitors();
        await TellCrewAsync();
    }

    private async Task LeaveAsync(int client)
    {
        if (client != _owner)
        {
            await ForgetFriendAsync(client);
            return;
        }

        lock (_gate)
        {
            _owner = 0;
            StartOver();
        }

        await ShowAsync(new PointerShow { Phase = "away" });
    }

    /// <summary>Everybody who may see and hear the help: the owner and the friends who were let in.</summary>
    private List<int> Crew()
    {
        lock (_gate)
        {
            return [.. _friends.Keys.Append(_owner).Where(id => id != 0)];
        }
    }

    // The friends get the same words later, once they have been checked (TellFriends)
    private void SetOwner<T>(ClientReactive<T> what, T value)
    {
        if (_owner is var owner and not 0)
        {
            what.SetFor(owner, value);
        }
    }

    private void SetTitle(string title)
    {
        SetOwner(_title, title);
        TellFriends();
    }
}

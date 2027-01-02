return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per walk (?room=), shared by the one who films and those who watch. Without a room, the page starts a walk.
public record SessionIdentity(string? Room);

/// <param name="Film">The code that lets one more device film this walk. It works once.</param>
public record ClientParameters(string? Film);

// Deleting an account deletes its walks and its counts, and deleting a walk deletes its faults and pictures
[PersonalData("snag_walk", "user_id")]
[PersonalData("snag_use", "user_id")]
[App]
public partial class SnagApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghijkmnpqrstuvwxyz23456789";
    private const int RoomLength = 10;
    private const int LongestBrief = 300;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#E4E8E1",
        ["foreground"] = "#17201C",
        ["card"] = "#FAFBF7",
        ["card-foreground"] = "#17201C",
        ["muted"] = "#D6DCD2",
        ["muted-foreground"] = "#54605A",
        ["border"] = "#C3CBBF",
        ["primary"] = "#FF6A2B",
        ["primary-foreground"] = "#17201C",
        ["font-sans"] = "Instrument Sans",
        ["font-body"] = "Instrument Sans",
        ["font-heading"] = "Bricolage Grotesque",
        ["text-primary"] = "#17201C",
        ["text-secondary"] = "#33403A",
        ["text-tertiary"] = "#54605A",
        ["text-quaternary"] = "#54605A",
    });

    private Audio Audio { get; } = new(app);
    private Video Video { get; } = new(app);

    private readonly Lock _gate = new();

    // Each page is drawn on the server from this, for the person it is for. No browser can ask for the value itself.
    [ServerOnly]
    private readonly Reactive<Walk?> _walk = new(null);
    private volatile Holder? _owner;
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<IReadOnlyList<EarlierWalk>> _earlier = new([]);
    private string? _tag;

    private string Room => app.SessionIdentity.Room ?? "";
    private bool InRoom => Room.Length > 0;

    /// <summary>The walk's name in the log. The room opens the walk, so the log never has it.</summary>
    private string Tag => _tag ??= InRoom ? Walk.Tag(Room) : "none";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            // The kind and the place in the code, and not the message, which can have what the person wrote
            Log.Instance.Error($"A UI action failed in walk {Tag}: {Walk.Kind(args.Exception)}\n{args.Exception.StackTrace}");
            _problem.Value = "That didn't work. Try again.";
        };

        await CreateTablesAsync();

        if (!InRoom)
        {
            _cover.Value = await app.Files.Private.ReadBytesAsync("sample/kitchen.jpg");
        }

        if (InRoom)
        {
            await LoadAsync();
            WatchCameras();
            WalksDeleted.Subscribe(Recheck, Recheck);
            CheckList();
        }

        app.OnClientJoined(async (context, parameters) =>
        {
            if (!InRoom)
            {
                _earlier.SetFor(context.ClientSessionId, [.. await EarlierAsync(context.UserId)]);
                return;
            }

            await AdmitAsync(context.ClientSessionId, context.UserId, parameters.Film);
        });

        app.OnClientLeft(async context =>
        {
            LeftWalk(context.ClientSessionId);

            if (_clients.TryRemove(context.ClientSessionId, out _))
            {
                Seat();
            }
        });
        UI.Root([Page.Default], content: Render);
    }

    private static Task GoAsync(string url) => ClientFunctions.NavigateToAsync(url);

    /// <summary>The camera, the voice and people change the list at the same time, so every change goes through here.</summary>
    private T Change<T>(Func<Walk, (Walk, T)> change)
    {
        T result;

        lock (_gate)
        {
            (var walk, result) = change(_walk.Value ?? throw new UserException("This walk is gone."));
            _walk.Value = walk;
        }

        CheckList();
        return result;
    }

    /// <param name="least">What the person who pressed has to be in this walk. Null when the app itself makes the change.</param>
    private void Touch(int number, Func<Snag, Snag> change, Part? least = null)
    {
        if (least is { } part)
        {
            Require(part, part == Part.Watcher ? "This walk isn't shared." : "Only the person who started the walk can do that.");
        }

        if (Change(w => w.Change(number, change)) is { } changed)
        {
            Save(changed);
        }
    }
}

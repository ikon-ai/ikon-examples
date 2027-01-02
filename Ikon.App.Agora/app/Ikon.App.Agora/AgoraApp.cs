return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per room (?room=): everyone in a room shares its conversation, what was made and its AI.
// Without a room the page only offers to start one, so strangers never land in the same conversation.
public record SessionIdentity(string? Room);

/// <param name="Ask">What the person picked on the first page. A new room puts it in the message box, for the person to send or change.</param>
public record ClientParameters(string? Ask);

// Deleting an account deletes the person's messages, what the AI said to them and the things made at their request;
// "Delete my data" does the same for a guest (AgoraApp.Forget.cs). agora_rooms.opened_by is cleared there, because the
// room stays for the others. agora_erased names a deleted person only by a hash, and is emptied after 90 days.
[PersonalData("agora_lines", "user_id")]
[PersonalData("agora_items", "user_id")]
[PersonalData("agora_use", "user_id")]
[PersonalData("agora_names", "user_id")]
[App]
public partial class AgoraApp(IApp<SessionIdentity, ClientParameters> app)
{
    // Who is here and what they are called. Kept from the browsers: they hold user ids, and a name only shows once it was checked.
    [ServerOnly]
    private readonly ReactiveDictionary<int, string> _here = new();
    [ServerOnly]
    private readonly ReactiveDictionary<string, string> _people = new();
    private readonly Reactive<string> _floorWord = new("Listening");
    [ServerOnly]
    private readonly ReactiveList<RoomLine> _lines = new();
    private RoomLog? _said;

    // The names that passed the check in this room, by person
    private readonly ConcurrentDictionary<string, string> _fitNames = new();

    // What was said in the room, in order. Only what passed the check is in it.
    private RoomLog Said => LazyInitializer.EnsureInitialized(ref _said, () => new RoomLog(TimeProvider.System, _lines) { IsGone = IsGoneHere });

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

    public async Task Main()
    {
        UI.ActionFailedAsync += async args => _problem.Value = args.Exception is UserException refused ? refused.Message
            : app.GlobalState.ServerRunType == ServerRunType.Local ? $"That didn't work: {args.Exception.Message}"
            : "That didn't work. Try again.";
        RenderRoot();

        if (!InRoom)
        {
            return;
        }

        app.OnClientJoined(async ctx =>
        {
            if (ctx.IsSnapshot)
            {
                return;
            }

            _here[ctx.SessionId] = ctx.UserId;

            if (!_people.ContainsKey(ctx.UserId))
            {
                _people[ctx.UserId] = GuestName();
            }

            // An idea in the link is only put in the box. The person reads it and sends it, or doesn't: a link from
            // somebody else must not speak for them or use their day.
            if (app.ClientParameters.Ask is { Length: > 0 } ask && Said.Lines.Count == 0)
            {
                _draft.SetFor(ctx.SessionId, Typed.Cut(ask.Trim(), Typed.LongestIdea));
            }

            UseOwnNameAsync(ctx.UserId).ObserveInBackground();
            await ClaimAsync(ctx.UserId);
        });
        app.OnClientLeft(async ctx => _here.Remove(ctx.SessionId));

        await OpenStoreAsync();
        await OpenVoiceAsync();
        StartFloor();
        SomebodyDeleted.Subscribe(() => ForgetHereAsync().ObserveInBackground(), () => ForgetHereAsync().ObserveInBackground());
    }
}

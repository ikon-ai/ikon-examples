using Ikon.App.Demake;
using Ikon.Teleport;

/// <summary>The players: the names others read, what the app says about itself, and deleting what a person left.</summary>
public partial class DemakeApp
{
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    // A name is here only after it passed the check. Under _padLock.
    private readonly string?[] _padNames = new string?[Demake64.MaxPads];
    private readonly ConcurrentDictionary<string, bool> _checkedNames = new();

    private readonly ClientReactive<string> _notice = new("");
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);

    // The day on which the room's games stopped getting answers, for the line that says so
    private readonly Reactive<DateOnly> _answersUsedUpOn = new(default);

    // Names this room among the rooms that hear a signal, which the room's own name cannot do for a room without one
    private readonly string _here = Guid.NewGuid().ToString("N");

    /// <summary>Tells the other rooms that somebody's things were deleted, because each open room has its own copy.</summary>
    /// <param name="By">The room that has already taken them out, or empty.</param>
    [Teleport]
    private sealed partial record Forgotten(string UserId, string By);

    /// <summary>
    /// A name from the link is somebody's own words, so nobody else reads it before it was checked. Until then, and
    /// when the check fails or cannot run, the player has the seat's name.
    /// </summary>
    private async Task CheckNameAsync(int client, int pad, string userId)
    {
        var name = PlayerNames.Clean(app.Clients[client]?.Parameters.Name);

        if (name.Length == 0 || userId.Length == 0)
        {
            return;
        }

        try
        {
            if (!_checkedNames.TryGetValue(name, out var fine))
            {
                if (await CountUseAsync(userId, "name") > Limits.NamesAPersonADay)
                {
                    _notice.SetFor(client, $"That's enough new names for one day. You play as {PlayerNames.Seat(pad)}.");
                    return;
                }

                fine = _checkedNames[name] = await Checker.IsGoodNameAsync(name);
            }

            if (!fine)
            {
                _notice.SetFor(client, $"That name can't go on the scoreboard. You play as {PlayerNames.Seat(pad)}.");
                return;
            }
        }
        catch (Exception e)
        {
            // The name stays unshown, which is the safe side, and the player is told
            Log.Instance.Warning($"A player's name could not be checked: {Faults.Kind(e)}");
            _notice.SetFor(client, $"Your name couldn't be checked just now. You play as {PlayerNames.Seat(pad)}.");
            return;
        }

        lock (_padLock)
        {
            if (_padOwners[pad] != client)
            {
                return;
            }

            _padNames[pad] = name;
        }

        PublishPadBay();
    }

    private void RenderNotices(UIView view)
    {
        var lines = new List<string>();

        if (_notice.Value.Length > 0)
        {
            lines.Add(_notice.Value);
        }

        if (_answersUsedUpOn.Value == DateOnly.FromDateTime(DateTime.UtcNow))
        {
            lines.Add("The games have used all their AI answers for today. You can still play them without the answers.");
        }

        foreach (var line in lines)
        {
            view.Text([Text.Caption, "w-full shrink-0 px-3 pb-1 text-center"], line, key: line);
        }
    }

    private void RenderAbout(UIView view)
    {
        view.Dialog(["default", "sm:max-w-lg"], open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, overlayStyle: [Dialog.Overlay], showClose: true,
            contentSlot: view =>
            {
                view.Box([Dialog.Header], content: view => view.Text([Dialog.Title], "About Demake"));

                view.Column(["gap-3 py-2 text-sm"], content: view =>
                {
                    view.Text(["block"], "Demake is a made-up game console from the 1980s. Its games run on IKON's servers and your browser draws them. Up to four people play in one room from the same link.");
                    view.Text(["block"], "A name in your link is checked by AI models at OpenAI and Google before anybody else sees it. Some games ask an AI model at Anthropic questions that the game wrote itself, and the answer is checked before it is shown. None of them trains on what it gets. Nothing else you do here goes to an AI.");
                    view.Text(["block"], $"The room keeps the {ScoreBoard.Kept} best scores of each game with the players' names, and your own saved games. Scores are deleted when nobody has opened the room for {Limits.KeepDays} days, and a save {Limits.KeepDays} days after it was last written. Whoever has the room's link can play in it.");
                    view.Text(["block"], $"One person's games get {Limits.AsksAPersonADay} AI answers a day, and a room's {Limits.AsksARoomADay}. After that the games play on without them.");
                    view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data", key: "forget", onClick: async () => (_isAbout.Value, _isForgetting.Value) = (false, true));
                });
            });

        view.OnlyHumansAct(view => view.AlertDialog(["default", "sm:max-w-md"], title: "Delete your scores and saves?",
            description: "Your scores come off the scoreboards and your saved games are deleted, in every room, and they can't be brought back. Today's count of AI answers stays until tomorrow.",
            open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open,
            cancelLabel: "Keep them", actionLabel: "Delete them", destructive: true, onAction: ForgetMeAsync));
    }

    /// <summary>Deletes what the person left in every room. It works without an account too. The day's counts stay, because deleting them would let the person start the day's limit again.</summary>
    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        await ForgetHereAsync(userId);
        await EraseAsync(userId, _here);
        await app.EraseUserStateAsync(userId);
        _isForgetting.SetFor(client, false);
        _notice.SetFor(client, "Your scores and saves are deleted.");
    }

    /// <summary>
    /// The platform has already deleted the person's rows and saves. This deletes any row that was written meanwhile, and
    /// tells the open rooms, which still show the person's scores.
    /// </summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => EraseAsync(args.UserId, "");

    private async Task EraseAsync(string userId, string by)
    {
        await using (var db = await OpenDatabaseAsync())
        {
            await db.ExecuteAsync("DELETE FROM demake_score WHERE user_id = @userId", new { userId });
        }

        await SomebodyForgotten.PublishAsync(new Forgotten(userId, by));
    }

    /// <summary>
    /// Takes a person's scores and saves out of this room: its memory, a row that was on its way to the database, and
    /// what the running game holds of them, which only a restart of the game takes away.
    /// </summary>
    private async Task ForgetHereAsync(string userId)
    {
        bool isPlaying;

        lock (_padLock)
        {
            isPlaying = _padOwners.Any(owner => owner != -1 && _clientUsers.GetValueOrDefault(owner, "") == userId);
        }

        if (_savesInPlay.Forget(userId, isPlaying))
        {
            // A restart that is already on its way does the same
            Interlocked.CompareExchange(ref _pendingCartId, _cart.Id, null);
        }

        await _savingScores.WaitAsync();

        try
        {
            await using var db = await OpenDatabaseAsync();
            await db.ExecuteAsync("DELETE FROM demake_score WHERE user_id = @userId AND room = @Room", new { userId, Room });

            lock (_boards)
            {
                foreach (var cart in _boards.Keys.ToList())
                {
                    _boards[cart] = ScoreBoard.Without(_boards[cart], userId);
                }

                _unsaved.RemoveAll(score => score.Score.UserId == userId);
            }
        }
        finally
        {
            _savingScores.Release();
        }

        _saves.ClearFor(userId);
        _catalogue = BuildCatalogue();
    }
}

/// <summary>Sends errands out, changes them on the way and keeps them running after a restart.</summary>
public partial class ErrandApp
{
    private static readonly TimeSpan LongestRun = TimeSpan.FromMinutes(6);

    private readonly Lock _gate = new();
    private readonly Seat _seat = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly Models _models = new();
    private readonly Web _web = new();
    private Dispatcher? _dispatcher;
    private Task _running = Task.CompletedTask;
    private Task _fetching = Task.CompletedTask;

    private Dispatcher Out => _dispatcher ?? throw new UserException("There is no errand here yet.");

    /// <summary>Makes an errand the one of this room, and goes on with it if it isn't done.</summary>
    private void TakeUp(Errand errand)
    {
        Dispatcher? mine = null;
        mine = new Dispatcher(errand, _models, _web, this, TimeProvider.System, now =>
        {
            // An errand that was deleted or sent again meanwhile has nothing more to say
            if (_dispatcher != mine)
            {
                return;
            }

            _errand.Value = now;
            KeepSoon();
        }, text => Log.Instance.Info(text));
        _dispatcher = mine;
        _errand.Value = errand;
        GoOn();
    }

    /// <summary>Runs the errand in the background, once at a time.</summary>
    private void GoOn()
    {
        lock (_gate)
        {
            if (_dispatcher is { Now.Stage: Stage.Briefing or Stage.Running or Stage.Paused or Stage.Wrapping } && _running.IsCompleted && !SnapshotCapture.IsCaptureProcess)
            {
                _trouble.Value = null;
                _running = Task.Run(() => RunAsync(_dispatcher));
            }
        }
    }

    private async Task RunAsync(Dispatcher dispatcher)
    {
        var watch = Stopwatch.StartNew();

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(LongestRun, "running an errand");
            await dispatcher.RunAsync(_stopping.Token);
            var errand = dispatcher.Now;
            var facts = Judge.Pick(errand).SelectMany(o => o.Facts).ToList();
            Log.Instance.Info(string.Create(CultureInfo.InvariantCulture, $"Errand {errand.Id} is {errand.Stage} after {watch.Elapsed.TotalSeconds:0} s: {errand.Pages.Count} pages, {errand.Options.Count} options, first note at {errand.Steps.Find(s => s.Kind == StepKind.Note)?.At / 1000.0:0.0} s, {facts.Count(f => f.Trust == Trust.Checked)} of {facts.Count} facts of the choices checked"));
            await KeepAsync();
            await KeepReplayOrSayAsync(dispatcher);
        }
        catch (Exception) when (_stopping.IsCancellationRequested)
        {
            // The next start of this room takes the errand up from its file
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Errand {dispatcher.Now.Id} stopped on the way: {e}");

            if (dispatcher == _dispatcher)
            {
                _trouble.Value = "The hares lost their way, so the errand stopped.";
            }
        }

        // Somebody may have changed the course or sent the errand again in the last moment
        lock (_gate)
        {
            _running = Task.CompletedTask;
        }

        if (_trouble.Value == null && !_stopping.IsCancellationRequested)
        {
            GoOn();
        }
    }

    /// <summary>Writes the shared replay again after an errand ended. The errand itself is done and kept, so a replay that can't be written is no reason to say that the errand stopped.</summary>
    private async Task KeepReplayOrSayAsync(Dispatcher dispatcher)
    {
        try
        {
            await KeepReplayAsync();
        }
        catch (Exception e)
        {
            // The link still shows the errand as it was shared, and "Try again" writes it once more
            Log.Instance.Warning($"The shared replay of errand {dispatcher.Now.Id} was not written again after the errand ended: {e.Message}");

            if (dispatcher == _dispatcher)
            {
                _trouble.Value = ReplayIsOld;
            }
        }
    }

    private const string ReplayIsOld = "The shared replay still shows the errand as it was before. It couldn't be saved again.";

    /// <summary>Does again what went wrong last: the saving of the replay, or the errand itself.</summary>
    private async Task TryAgainAsync()
    {
        if (_trouble.Value == ReplayIsOld)
        {
            await KeepReplayAsync();
        }

        _trouble.Value = null;
        GoOn();
    }

    private async Task StopRunningAsync()
    {
        await _stopping.CancelAsync();
        await Task.WhenAny(_running, Task.Delay(TimeSpan.FromSeconds(3)));
        await KeepAsync();
    }

    private bool IsMine => _errand.Value?.Owner == Me;

    /// <summary>What somebody wrote or said: an errand, the answer to the question, or a change on the way.</summary>
    private async Task SayAsync(string said)
    {
        said = PageText.Tidy(said);

        if (said.Length == 0 || _isSending.Value)
        {
            return;
        }

        if (said.Length > Limits.LongestWish)
        {
            throw new UserException($"Say it in at most {Limits.LongestWish} letters.");
        }

        using var sending = _isSending.AsToken();
        _problem.Value = null;

        // An errand that is still on its way from the storage must not be written over
        var wasFree = _errand.Value == null;
        await _fetching;

        if (_errand.Value == null && _reach.Value == Reach.Away)
        {
            throw new UserException(Arrival.Unreachable);
        }

        if (wasFree && _errand.Value != null && _replay.Value == null)
        {
            throw new UserException("There is an errand here already. Send your words again to change that errand.");
        }

        var isNew = IsVisiting || _errand.Value is null or { Stage: Stage.Refused };
        var isAnswer = !isNew && _errand.Value!.Stage == Stage.Asking;

        // Checking the words costs something too, so what can't be done today isn't checked either
        Use(a => a.WhyNotSay ?? (isNew ? a.WhyNotSend : isAnswer ? null : a.WhyNotChange), a => a with { Says = a.Says + 1 });
        bool isFit;

        try
        {
            isFit = await _models.IsFitAsync(said, CancellationToken.None);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Something said about errand {_errand.Value?.Id} was not taken, because it could not be checked: {e.Message}");
            throw new UserException("The hares can't go out right now. Try again later.");
        }

        if (!isFit)
        {
            throw new UserException(Dispatcher.Unfit);
        }

        if (IsVisiting || _errand.Value is null or { Stage: Stage.Refused })
        {
            await SendAsync(said);
        }
        else if (_errand.Value.Stage == Stage.Asking)
        {
            _draft.Value = "";
            Out.Reply(said);
            GoOn();
        }
        else
        {
            await SteerAsync(said);
        }
    }

    /// <summary>What the talk button heard. A take with no words in it was written down too, so it counts.</summary>
    private async Task HearAsync(string said)
    {
        if (PageText.Tidy(said).Length == 0)
        {
            Use(a => a.WhyNotSay, a => a with { Says = a.Says + 1 });
            return;
        }

        await SayAsync(said);
    }

    /// <summary>Why the person on this page can't say anything more today, or null.</summary>
    private string? WhyNotSay
    {
        get
        {
            var errand = IsVisiting ? null : _errand.Value;
            var today = Today;
            return today.WhyNotSay ?? errand switch
            {
                null or { Stage: Stage.Refused } => today.WhyNotSend,
                { Stage: Stage.Asking } => null,
                _ => today.WhyNotChange,
            };
        }
    }

    private async Task SendAsync(string wish)
    {
        Use(a => a.WhyNotSend, a => a with { Errands = a.Errands + 1 });
        var userId = ReactiveScope.UserId;
        _draft.Value = "";

        var errand = new Errand(NewId(), HashOf(userId), wish, DateTimeOffset.UtcNow);

        // The page has no room, or somebody else has used the room meanwhile: through a replay's link, or by sending at the same moment
        if (Room.Length == 0 || !_seat.TryTake(() => _errand.Value is null or { Stage: Stage.Refused }))
        {
            await SendElsewhereAsync(errand, userId);
            return;
        }

        try
        {
            await PutAsync(errand, userId);
        }
        finally
        {
            _seat.GiveBack();
        }

        _replay.Value = null;
        _replayReach.Value = null;
    }

    /// <summary>Makes an errand the one of this room in the files and on the page. The seat must be taken.</summary>
    private async Task PutAsync(Errand errand, string userId)
    {
        // Nothing of the errand before is written while the room changes hands
        await _pen.WaitAsync();

        try
        {
            var before = _errand.Value;
            _dispatcher?.Stop();
            await ListAsync(errand, userId, Room, before);
            TakeUp(errand);
        }
        finally
        {
            _pen.Release();
        }
    }

    /// <summary>Leaves the errand in a new room, which runs it when it opens, and takes the person there.</summary>
    private async Task SendElsewhereAsync(Errand errand, string userId)
    {
        var room = NewId()[..10];
        await ListAsync(errand, userId, room);
        await Stored.WriteAsync(errand, room);
        _elsewhere.Value = app.JoinUrl(new { room });
        await ClientFunctions.NavigateToAsync(_elsewhere.Value);
    }

    private async Task SteerAsync(string said)
    {
        if (_isTurning.Value)
        {
            throw new UserException("One change at a time. The hares are still taking in the last one.");
        }

        Use(a => a.WhyNotChange, a => a with { Changes = a.Changes + 1 });
        using var turning = _isTurning.AsToken();
        _draft.Value = "";
        var steered = Out;

        if (await steered.SteerAsync(said, _stopping.Token) is { } refusal)
        {
            throw new UserException(refusal);
        }

        // The change went to an errand that isn't here any more, so it would be lost without a word
        if (steered != _dispatcher)
        {
            throw new UserException("The errand was sent again or deleted meanwhile, so that change wasn't taken. Say it again.");
        }

        GoOn();
    }

    /// <summary>Runs the same errand once more, to see what is different.</summary>
    private async Task SendAgainAsync()
    {
        if (_errand.Value is not { Stage: Stage.Done } errand)
        {
            throw new UserException("Wait until the hares are back.");
        }

        // A change that is still being taken in would go to the errand before, and be lost
        if (_isTurning.Value)
        {
            throw new UserException("The hares are still taking in a change. Wait a moment.");
        }

        var userId = ReactiveScope.UserId;
        await _running;

        // Two friends may have pressed at once
        if (!_seat.TryTake(() => _errand.Value == errand && !_isTurning.Value))
        {
            return;
        }

        try
        {
            Use(a => a.WhyNotSend, a => a with { Errands = a.Errands + 1 });
            await PutAsync(Planner.Again(errand, errand.Id, DateTimeOffset.UtcNow) with { ShareId = errand.ShareId }, userId);
        }
        finally
        {
            _seat.GiveBack();
        }
    }

    private void SendBack(int option)
    {
        Use(a => a.WhyNotChange, a => a with { Changes = a.Changes + 1 });
        Out.SendBack(option);
        GoOn();
    }
}

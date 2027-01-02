/// <summary>What people do on the wall: take a finding, go and look, slow or stop a line, give themselves a name, and delete what they left.</summary>
public partial class TelltaleApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId);

    /// <param name="Name">The name, which has passed its check. Empty when the person took their name back.</param>
    [Ikon.Teleport.Teleport]
    private sealed partial record Named(string UserId, string Name);

    // A person can be on other people's plants, each an instance of its own
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();
    private static readonly GlobalSignal<Named> SomebodyRenamed = new();

    // Every press writes to the database, so there is a limit that nobody who works a wall will reach
    private readonly Allowance _acts = new(most: 20, TimeSpan.FromSeconds(30));
    private readonly Allowance _ends = new(most: 3, TimeSpan.FromMinutes(2));

    // Every name is read by a safety model, so nobody saves one after another: more than this many in ten minutes is no change of mind
    private readonly Allowance _names = new(most: 6, TimeSpan.FromMinutes(10));

    // When each person last took their name back here. A name whose check began before that is not saved after it
    private readonly ConcurrentDictionary<string, DateTimeOffset> _unnamed = new();

    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<bool> _isNaming = new(false);
    private readonly ClientReactive<bool> _isNameBusy = new(false);
    private readonly ClientReactive<bool> _isErased = new(false);

    /// <summary>Somebody takes a finding, goes to look, or slows or stops a line. The watch decides whether it can be done, and its answer is what the person reads.</summary>
    /// <param name="shift">The shift the button was drawn in. A press that arrives in another shift is about a wall that is gone.</param>
    /// <param name="finding">For taking a finding: which one.</param>
    /// <param name="about">The finding whose card the button was on, or 0 for a button of the line itself. When that finding is over, the press is refused: the line may have tripped and started again since.</param>
    private async Task ActAsync(Act act, int line, int shift, int finding = 0, int about = 0)
    {
        var userId = ReactiveScope.UserId;

        if (act == Act.Stop)
        {
            OnlyHumansAct.Require("stop a line");
        }

        if (!_acts.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("That's a lot of presses. Wait a moment.");
        }

        Taken taken;

        lock (_gate)
        {
            if (_watch == null || _wall.Value.Phase != Phase.Running)
            {
                throw new UserException("The plant is not running.");
            }

            if (shift != _shift)
            {
                throw new UserException("A new shift has begun since. Look at the wall again.");
            }

            if (about != 0 && !_watch.Open.Any(f => f.Id == about && f.Line == line))
            {
                throw new UserException("That finding is over.");
            }

            if (_watch.WhyNot(act, line, finding) is { } reason)
            {
                throw new UserException(reason);
            }

            taken = new Taken(_watch.Tick, act, line, finding, userId, _pressed++);
            _watch.Take(taken);
            _taken.Add(taken);
            Show();
        }

        _problem.Value = null;

        // Somebody who deleted their data and now acts again has new data, and gets the button to delete it back
        _isErased.Value = false;
        SaveTakenAsync(shift, taken).ObserveInBackground();
    }

    private bool IsOwner(string userId) => userId.Length > 0 && userId == _owner;

    /// <param name="shift">The shift the button was drawn in, so that a second press ends nothing.</param>
    private async Task EndShiftNowAsync(int shift)
    {
        if (!IsOwner(ReactiveScope.UserId))
        {
            throw new UserException("Only the plant's owner can end the shift.");
        }

        if (!_ends.Take(ReactiveScope.UserId, DateTimeOffset.UtcNow))
        {
            throw new UserException("A shift was ended a moment ago. Give this one a little time.");
        }

        _isNote.Value = true;

        if (!await EndShiftAsync(shift))
        {
            throw new UserException("That shift has ended already.");
        }
    }

    /// <summary>A recording was uploaded: it is read, and when it can be played, the plant begins a shift on it in place of the simulation.</summary>
    private async Task UploadedAsync(string? path)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        string text;

        try
        {
            if (path == null || new FileInfo(path).Length > Csv.LargestBytes)
            {
                throw new UserException("That file is too large. A recording can be 2 MB.");
            }

            text = await File.ReadAllTextAsync(path);
        }
        finally
        {
            if (path != null)
            {
                try
                {
                    File.Delete(path);
                }
                catch (IOException)
                {
                    // The platform clears its upload folder itself
                }
            }
        }

        if (!IsOwner(userId))
        {
            throw new UserException("Only the plant's owner can play a recording here.");
        }

        if (await WhyNotAsync(userId, Costly.Upload) is { } limit)
        {
            throw new UserException(limit);
        }

        var recording = Csv.Read(text, out var whyNot);

        if (recording == null)
        {
            throw new UserException(whyNot ?? "That file can't be read.");
        }

        await SwitchFeedAsync(userId, recording, text);
        _isRecording.SetFor(client, false);
    }

    private async Task BackToSimulationAsync()
    {
        if (!IsOwner(ReactiveScope.UserId))
        {
            throw new UserException("Only the plant's owner can change what the wall shows.");
        }

        await SwitchFeedAsync(ReactiveScope.UserId, null, null);
        _isRecording.Value = false;
    }

    /// <summary>
    /// The plant ends its shift, with its handover note, and begins a new one on another feed. The database is written first: a recording that could not be saved is not played.
    /// </summary>
    private async Task SwitchFeedAsync(string owner, Recording? recording, string? text)
    {
        int shift;

        lock (_gate)
        {
            if (_watch == null || !IsOwner(owner))
            {
                throw new UserException("The plant is not running.");
            }

            shift = _shift;
        }

        bool isSaved;

        try
        {
            // The limit ends the statement itself, so that what is said here is what happened in the database
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(LongestRead);
            isSaved = await WriteRecordingAsync(owner, text, shift + 1, limit.Token);
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Error($"Plant {Tag} could not save its recording: {e.GetType().Name}");
            throw new UserException("The change couldn't be saved, so the wall stays as it was. Try again.");
        }

        // False when the shift ended by itself, or the owner deleted their data, while the database was written
        if (!isSaved || !IsOwner(owner) || !await EndShiftAsync(shift, isSwitching: true, recording))
        {
            throw new UserException("The plant changed meanwhile. Try again.");
        }
    }

    private async Task OpenNamingAsync()
    {
        string? name;

        lock (_gate)
        {
            name = _crew.Find(ReactiveScope.UserId)?.Name;
        }

        _nameDraft.Value = name ?? "";
        _isNaming.Value = true;
    }

    /// <summary>Somebody gives themselves a name. Nobody else sees it before a safety model has passed it, and when it can't be checked it is not saved.</summary>
    private async Task SaveNameAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var name = Names.Tidy(_nameDraft.Value);

        if (Names.WhyNot(name) is { } reason)
        {
            throw new UserException(reason);
        }

        if (_isNameBusy.Value)
        {
            return;
        }

        if (!_names.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("That's a lot of names. Wait a few minutes before you change it again.");
        }

        _isNameBusy.Value = true;
        _isErased.Value = false;
        _problem.Value = null;

        // Not awaited: the check takes a moment, and the page's other presses must not wait behind it
        CheckNameAsync(client, userId, name, DateTimeOffset.UtcNow).ObserveInBackground();
    }

    private async Task CheckNameAsync(int client, string userId, string name, DateTimeOffset asked)
    {
        try
        {
            var passed = await CheckAsync(userId, name);

            if (passed != Checked.Passed)
            {
                _problem.SetFor(client, passed == Checked.Refused ? "That name can't be used here. Try another." : "Names can't be checked right now, so yours was not saved. Try again in a moment.");
                return;
            }

            // They took their name back while this one was checked: the later press counts
            if (_unnamed.TryGetValue(userId, out var removed) && removed >= asked)
            {
                return;
            }

            var since = asked.UtcDateTime + _databaseAhead - TimeSpan.FromSeconds(2);
            var kept = await _keeping.KeepAsync(userId, asked, async () => await WriteNameAsync(userId, name, since) ? "kept" : null);

            if (kept == null)
            {
                // They deleted their data while the name was checked: nothing of it is kept or shown
                return;
            }

            Renamed(userId, name);
            await SomebodyRenamed.PublishAsync(new Named(userId, name));
            _isNaming.SetFor(client, false);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The name of user {userId} could not be saved: {e.GetType().Name}");
            _problem.SetFor(client, "Your name couldn't be saved. Try again.");
        }
        finally
        {
            _isNameBusy.SetFor(client, false);
        }
    }

    private async Task RemoveNameAsync()
    {
        var userId = ReactiveScope.UserId;
        _unnamed[userId] = DateTimeOffset.UtcNow;
        await DeleteNameAsync(userId).WaitAsync(LongestRead);
        Renamed(userId, null);
        await SomebodyRenamed.PublishAsync(new Named(userId, ""));
        _nameDraft.Value = "";
        _isNaming.Value = false;
    }

    /// <summary>Somebody has a name that passed its check, or took theirs back. Every plant they are on shows it from now.</summary>
    private void Renamed(string userId, string? name)
    {
        lock (_gate)
        {
            if (_crew.Find(userId) == null)
            {
                return;
            }

            _crew.Rename(userId, name);
            Show();
        }
    }

    /// <summary>A message about a name may have been lost, so the names of the people here are read again.</summary>
    private async Task ReadNamesAgainAsync()
    {
        List<string> here;

        lock (_gate)
        {
            here = [.. _crew.Here.Select(m => m.UserId)];
        }

        foreach (var userId in here)
        {
            // A name that can't be read now stays as it is
            if (await NameOfAsync(userId) is (true, var name))
            {
                Renamed(userId, name);
            }
        }
    }

    private async Task DeleteMineAsync()
    {
        OnlyHumansAct.Require("delete data");
        _problem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
        _isAbout.Value = false;
        _isNaming.Value = false;
        _isErased.Value = true;
    }

    /// <summary>The platform has deleted the rows with the person's id. A plant that is still open would go on showing their name.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        try
        {
            // The database first: when it can't be reached, nothing is deleted anywhere and the person is told so
            await _keeping.ForgetAsync(userId, DateTimeOffset.UtcNow, () => DeletePersonAsync(userId).WaitAsync(LongestRead));
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The data of user {userId} could not be deleted: {e.GetType().Name}");
            throw new UserException("Nothing was deleted: the database didn't answer. Try again in a moment.");
        }

        Forget(userId);
        await SomebodyForgotten.PublishAsync(new Forgotten(userId));
    }

    /// <summary>
    /// The person leaves this plant, and so does everything that says who they are: their name, their number, that it was they who took a finding or stopped a line.
    /// What they pressed stays, as done by somebody. Their own plant is gone with its link.
    /// </summary>
    private void Forget(string userId)
    {
        lock (_gate)
        {
            if (IsOwner(userId))
            {
                StopRunning();
                _watch = null;
                _owner = "";
                _note = null;
                _recording = null;
                _taken.Clear();
                _toSay.Clear();
                _said.Clear();
                _pages.Clear();
                _wall.Value = WallView.Opening with { Phase = Phase.Gone };
            }
            else
            {
                _watch?.Forget(userId);

                for (var i = 0; i < _taken.Count; i++)
                {
                    if (_taken[i].By == userId)
                    {
                        _taken[i] = _taken[i] with { By = "" };
                    }
                }

                if (_note is { } note && note.Entries.Any(e => e.By == userId))
                {
                    _note = note with { Entries = [.. note.Entries.Select(e => e.By == userId ? e with { By = "" } : e)] };
                }

                _crew.Forget(userId);
                Show();
            }
        }

        // What they asked, and what is still being answered, goes too
        foreach (var page in app.Clients.Where(c => c.UserId == userId).ToList())
        {
            // The page stays open, and so does its microphone: only what it held and asked is dropped
            _answer.SetFor(page.SessionId, null);
            DropPresses(page.SessionId);
        }
    }

    /// <summary>A message about a deletion may have been lost, so this reads whether the plant is still there.</summary>
    private async Task CheckStillHereAsync()
    {
        string owner;

        lock (_gate)
        {
            owner = _owner;
        }

        if (owner.Length == 0)
        {
            return;
        }

        try
        {
            if (!await PlantExistsAsync(Room, owner).WaitAsync(LongestRead))
            {
                Forget(owner);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Plant {Tag} could not read whether it is still there: {e.GetType().Name}");
        }
    }
}

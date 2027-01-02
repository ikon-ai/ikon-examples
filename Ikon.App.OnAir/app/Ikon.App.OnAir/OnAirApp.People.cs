/// <summary>Who may break in, and how a person is forgotten.</summary>
public partial class OnAirApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId);

    // A person can listen in other people's studios, each an instance of its own
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    /// <summary>The host lets a listener break in, or takes that back.</summary>
    private async Task InviteAsync(int listener, bool isInvited)
    {
        lock (_gate)
        {
            if (ReactiveScope.UserId != _owner || _owner.Length == 0)
            {
                throw new UserException("Only the host of this studio can invite listeners.");
            }

            _audience.Invite(listener, isInvited);
            _audienceChanged.Value++;
        }
    }

    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        _problem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A studio that is still open would go on showing their document.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        // This studio first, because the rest takes a moment
        Forget(userId);
        var at = DateTimeOffset.UtcNow;

        try
        {
            await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId));
        }
        finally
        {
            // The other studios are told also when the rows could not be deleted
            await SomebodyForgotten.PublishAsync(new Forgotten(userId));
        }
    }

    /// <summary>
    /// The person leaves this studio, and so does everything of theirs: nothing they asked is shown, written about or answered after this,
    /// and an answer to them that is being said stops. What the others asked stays.
    /// </summary>
    private void Forget(string userId)
    {
        lock (_gate)
        {
            if (userId.Length > 0 && userId == _owner)
            {
                // The host's studio is gone: its document, its programme and its link
                _air.Put(isOn: false);
                _run?.Cancel();
                _run = null;
                _programme = null;
                _onAir = null;
                Silence();
                DropQuestions();
                _ready.Clear();
                _said.Clear();
                _source = Sample.Source;
                _kept = null;
                _owner = "";
                _show.Value = ShowView.Opening with { Number = Number, Stage = Stage.Gone };
                return;
            }

            // A listener: their questions and the hosts' answers to them leave the transcript, an answer that waits is dropped, and one that is being written or said stops
            var theirs = _asked.Where(a => a.Value.UserId == userId).ToList();
            var gone = new HashSet<int>();

            foreach (var (question, asked) in theirs)
            {
                _asked.Remove(question);
                _programme?.Drop(question);
                _ready.Remove(asked.Cue);
                gone.Add(asked.Line);
                gone.UnionWith(asked.Answers);

                if (_onAir?.Number == asked.Cue)
                {
                    Silence();
                    _show.Value = _show.Value with { IsSpeaking = false };
                }

                asked.Stop.Cancel();
            }

            if (gone.Count > 0)
            {
                _show.Value = _show.Value with { Lines = _show.Value.Lines.RemoveAll(l => gone.Contains(l.Id)) };
            }

            // A question of theirs that is still being checked finds its hold gone, and goes nowhere
            if (_air.Forget(userId))
            {
                _show.Value = _show.Value with { IsListening = false };
            }

            _audience.Forget(userId);

            // A page of theirs that is still open is a listener again, with no invitation
            foreach (var page in app.Clients.Where(c => c.UserId == userId && _arrived.Contains(c.SessionId)))
            {
                _audience.Arrive(userId, userId == _owner);
            }

            _audienceChanged.Value++;
        }

        foreach (var key in _presses.Where(p => p.Value.UserId == userId).Select(p => p.Key).ToList())
        {
            EndPress(key, isHeard: false);
        }
    }

    /// <summary>A message about a deletion may have been lost, so this reads whether the studio is still there.</summary>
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
            if (!await StudioExistsAsync(Room, owner).WaitAsync(LongestRead))
            {
                Forget(owner);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Studio {Tag} could not read whether it is still there: {e.GetType().Name}");
        }
    }
}

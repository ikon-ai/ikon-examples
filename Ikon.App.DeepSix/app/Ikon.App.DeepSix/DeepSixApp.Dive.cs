/// <summary>The dives: they run here on the server, and the pages are told what they look like.</summary>
public partial class DeepSixApp
{
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(Dive.Dt);

    // A boat that nobody has touched dives again by itself, so that a big screen never stands still
    private static readonly TimeSpan AgainAfter = TimeSpan.FromSeconds(40);

    private static readonly TimeSpan StillEvery = TimeSpan.FromSeconds(0.5);

    private readonly Allowance _touches = new(most: 400, TimeSpan.FromSeconds(10));

    /// <summary>A page can receive messages now.</summary>
    private async Task PageOpenAsync()
    {
        var boat = BoatOf(ReactiveScope.ClientId);

        if (boat.Dive == null)
        {
            StartDive(boat, boat.Wanted ?? ReadyMissions.All[0], ReactiveScope.UserId);
        }
    }

    /// <param name="starter">The user who began it, or null when it began by itself.</param>
    private void StartDive(Boat boat, Mission mission, string? starter)
    {
        boat.Open(mission, DateTimeOffset.UtcNow, starter);
        Show(boat);
        Log.Instance.Debug($"Dive {boat.Number} in {Place} begins: mission {Short(mission.Id)}");
    }

    private async Task DiveAgainAsync(string? missionId)
    {
        var client = ReactiveScope.ClientId;
        var boat = BoatOf(client);
        var mission = missionId == null ? boat.With(d => d.Mission) ?? ReadyMissions.All[0] : ReadyMissions.All.FirstOrDefault(m => m.Id == missionId) ?? await FindMissionAsync(client, missionId);

        // The page may have been closed while the mission was looked up
        if (mission == null || app.Clients[client] == null)
        {
            return;
        }

        _isMissions.Value = false;
        var userId = ReactiveScope.UserId;
        var aboard = Aboard(boat);
        var isOver = boat.Dive is not { Ending: Ending.None };
        Settle(boat, restart => restart.Ask(userId, mission, aboard, isOver, DateTimeOffset.UtcNow), mission, userId);
    }

    /// <summary>Yes or no to beginning again, from somebody who was asked.</summary>
    private async Task AnswerAsync(bool isYes)
    {
        var boat = BoatOf(ReactiveScope.ClientId);
        var userId = ReactiveScope.UserId;
        var aboard = Aboard(boat);
        Settle(boat, restart => restart.Answer(userId, isYes, aboard, DateTimeOffset.UtcNow));
    }

    /// <summary>Takes a step in deciding whether the dive begins again, and does what comes of it.</summary>
    /// <param name="mission">The mission to begin when no vote was needed.</param>
    private void Settle(Boat boat, Func<Restart, Restart.Outcome> step, Mission? mission = null, string? userId = null)
    {
        var (outcome, asked) = boat.Decide(restart =>
        {
            var result = step(restart);
            return (result, restart.Asked);
        });

        if (outcome == Restart.Outcome.Begin && (asked?.Mission ?? mission) is { } next)
        {
            StartDive(boat, next, asked?.By ?? userId);
        }
        else if (outcome != Restart.Outcome.None)
        {
            Show(boat);
        }
    }

    private async Task RunBoatsAsync()
    {
        using var timer = new PeriodicTimer(Beat);

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            foreach (var boat in _boats.Values.Distinct())
            {
                try
                {
                    await RunAsync(boat, DateTimeOffset.UtcNow);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Instance.Error($"Dive {boat.Number} in {Place} missed a step: {e.GetType().Name}");
                }
            }
        }
    }

    private async Task RunAsync(Boat boat, DateTimeOffset now)
    {
        if (boat.Dive == null)
        {
            return;
        }

        if (boat.EndedAt is { } endedAt)
        {
            if (now - endedAt > AgainAfter && boat.Crew.Count == 0)
            {
                StartDive(boat, boat.With(d => d.Mission)!, null);
            }
            else if (now - boat.ToldAt > StillEvery && boat.State() is { } still)
            {
                // The end stays on every screen, also on one that opens now
                boat.ToldAt = now;
                await app.SendMessageAsync(still, ClientIds(boat));
            }

            return;
        }

        // A vote runs out, or those who had not answered have left
        var aboard = Aboard(boat);
        Settle(boat, restart => restart.Settle(aboard, now));
        var events = boat.Advance(now);

        if (boat.State() is not { } state)
        {
            return;
        }

        var clients = ClientIds(boat);
        await app.SendMessageAsync(state, clients);

        foreach (var e in events)
        {
            Send(boat, new DiveCue { Kind = (int)e.What, Where = e.Where, Value = (float)e.Value, Words = "" });
        }

        if (boat.EndedAt != null)
        {
            Show(boat);
            Log.Instance.Info($"Dive {boat.Number} in {Place} ended {(Ending)state.Ending} after {state.Time:0} s with {boat.Crew.Count} people");
            KeepLogAsync(boat).ObserveInBackground();
            return;
        }

        Command(boat);
    }

    private void Send(Boat boat, DiveCue cue)
    {
        cue.Dive = boat.Number;
        app.SendMessageAsync(cue, ClientIds(boat)).AsTask().ObserveInBackground();
    }

    /// <summary>A hand on a lever.</summary>
    private void Touch(int client, StationInput input)
    {
        if (!_boats.TryGetValue(client, out var boat) || app.Clients[client] is not { } page || IsStage(page.Parameters) || input.Dive != boat.Number || !Enum.IsDefined((Control)input.Control))
        {
            return;
        }

        if (!_touches.Take(client.ToString(CultureInfo.InvariantCulture), DateTimeOffset.UtcNow))
        {
            return;
        }

        if (boat.Move(client, page.UserId, (Control)input.Control, input.Value, MostStations(boat)))
        {
            Show(boat);
        }
    }

    /// <summary>A person steps away from a station, and a computer hand takes it.</summary>
    private async Task LetGoAsync()
    {
        var boat = BoatOf(ReactiveScope.ClientId);

        if (boat.Leave(ReactiveScope.ClientId))
        {
            Show(boat);
        }
    }
}

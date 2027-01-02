/// <summary>The race: starts, what riders do on the way down, and how it ended.</summary>
public partial class PowderApp
{
    private static readonly TimeSpan MarksEvery = TimeSpan.FromMilliseconds(66);

    private async Task TellAsync(string what)
    {
        var client = ReactiveScope.ClientId;
        var hill = HillOf(client);

        switch (what)
        {
            case "open":
                await SendGhostsAsync(hill, client);
                break;

            case "ready":
                hill.Ready(client, DateTimeOffset.UtcNow);
                _problem.Value = null;
                Show(hill);
                await SendStartsAsync(hill);
                break;

            case "stop":
                hill.Stop(client);
                Show(hill);
                break;
        }
    }

    private async Task SendStartsAsync(Hill hill)
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var rider in hill.Race.Riders.Where(r => r.Stage == Stage.Ready && r.StartsAt > now))
        {
            await app.SendMessageAsync(new SlopeStart { Ride = rider.Ride, InMs = (int)(rider.StartsAt - now).TotalMilliseconds }, rider.Client);
        }
    }

    private async Task SendGhostsAsync(Hill hill, int client)
    {
        if (hill.Race.Find(client) is not { } rider)
        {
            return;
        }

        try
        {
            var ghosts = await GhostsAsync(hill.Mountain.Id, rider.UserId);

            // The first ghost takes the place of all earlier ones, so somebody has to come even when there is none
            foreach (var ghost in ghosts.DefaultIfEmpty(new SlopeGhost { Mountain = "", Name = "", Path = [] }))
            {
                await app.SendMessageAsync(ghost, client);
            }
        }
        catch (Exception e)
        {
            // Riding works without ghosts
            Log.Instance.Warning($"The ghosts of mountain {hill.Mountain.Id} did not reach client {client}: {e.Message}");
        }
    }

    private void Ride(int client, SlopeInput input)
    {
        if (!_hills.TryGetValue(client, out var hill))
        {
            return;
        }

        switch (hill.Play(client, input.Ride, input.At, input.Inputs, DateTimeOffset.UtcNow, out var ridden))
        {
            case Hill.Rode.Began:
                Show(hill);
                break;

            case Hill.Rode.Finished:
                Show(hill);

                // Among friends the times stay beside the names, and only a ride alone goes on the public list
                if (!InRoom && ridden != null)
                {
                    Task.Run(() => FinishAsync(hill, ridden.Mountain, ridden.Rider, ridden.Path)).ObserveInBackground();
                }

                break;

            case Hill.Rode.Refused:
                Log.Instance.Debug($"Input {input.At} of ride {input.Ride} by client {client} was refused");
                break;
        }
    }

    private async Task FinishAsync(Hill hill, string mountain, Rider rider, byte[] path)
    {
        try
        {
            var isBest = false;
            await _keeping.SaveAsync(rider.UserId, rider.StartsAt, async () => isBest = await KeepRideAsync(mountain, rider, rider.Last!.Time, path));

            // Somebody may have opened another mountain meanwhile, whose list this ride is not on
            if (!isBest || hill.Mountain.Id != mountain)
            {
                return;
            }

            await LoadBestsAsync(hill);
            var isAmongGhosts = hill.Bests.Take(GhostsRaced).Any(b => b.UserId == rider.UserId);

            foreach (var client in hill.Clients.Where(c => isAmongGhosts || c == rider.Client))
            {
                await SendGhostsAsync(hill, client);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The ride of user {rider.UserId} on mountain {mountain} was not kept: {e}");
            _problem.SetFor(rider.Client, "Your time could not be saved.");
        }
    }

    /// <summary>Tells everybody in a room where the riders are, and stops the rides of those who are gone.</summary>
    private async Task WatchRidesAsync()
    {
        using var timer = new PeriodicTimer(MarksEvery);

        for (var beat = 0; await timer.WaitForNextTickAsync(app.StoppingToken); beat++)
        {
            try
            {
                if (_shared is { IsAnybodyRiding: true } shared && shared.Clients is { Count: > 1 } clients)
                {
                    await app.SendMessageAsync(new SlopeMarks { Riders = shared.Where() }, clients);
                }

                if (beat % 30 == 0)
                {
                    foreach (var hill in _hills.Values.Distinct().Where(h => h.StopSilent(DateTimeOffset.UtcNow)).ToList())
                    {
                        Show(hill);
                    }
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The next beat brings newer places
                Log.Instance.Debug($"The riders' places were not sent: {e.Message}");
            }
        }
    }
}

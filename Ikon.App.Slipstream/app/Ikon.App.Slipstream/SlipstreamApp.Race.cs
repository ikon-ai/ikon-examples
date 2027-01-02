/// <summary>The races: they run here on the server, and the pages are told where the cars are.</summary>
public partial class SlipstreamApp
{
    // Steps of a race between two messages to the pages
    private const int StepsPerState = 3;

    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(1.0 / Road.Rate);

    /// <summary>A page can receive messages now.</summary>
    private async Task PageOpenAsync()
    {
        var client = ReactiveScope.ClientId;
        var paddock = PaddockOf(client);
        await SendGhostAsync(paddock, client);

        // Alone there is nobody to wait for
        if (!InRoom && paddock.Heat.Phase == Phase.Open)
        {
            Start(paddock);
        }
    }

    private void Stop(Paddock paddock)
    {
        paddock.Stop();
        paddock.OpenNext();
        Hush(paddock);
        Show(paddock);
    }

    private void Start(Paddock paddock)
    {
        // Somebody else may press start while a name is still being typed. Of two fields that one person has changed, the newer page's counts
        foreach (var client in Clients(paddock).OrderBy(c => c.SessionId).ToList())
        {
            Rename(client.SessionId, client.UserId);
        }

        paddock.Start(DateTimeOffset.UtcNow);
        Hush(paddock);
        Show(paddock);
    }

    private async Task RunRacesAsync()
    {
        using var timer = new PeriodicTimer(Beat);

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            foreach (var paddock in _paddocks.Values.Distinct())
            {
                try
                {
                    await RunAsync(paddock, DateTimeOffset.UtcNow);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Instance.Error($"The race on track {paddock.Road.Track.Id} in room {app.SessionIdentity.Room} was stopped: {e}");
                    paddock.Stop();
                    paddock.OpenNext();
                    Show(paddock);
                }
            }
        }
    }

    private async Task RunAsync(Paddock paddock, DateTimeOffset now)
    {
        if (paddock.Advance(now) is { } progress)
        {
            paddock.Booth.Caller.Hear(progress.News);

            if (paddock.State() is { } state && (progress.IsOver || state.Step / StepsPerState != paddock.Told / StepsPerState))
            {
                paddock.Told = state.Step;
                await app.SendMessageAsync(state, [.. Clients(paddock).Select(c => c.SessionId)]);
            }

            foreach (var lap in progress.Laps)
            {
                var isBest = ReferenceEquals(lap, progress.BestLap);
                Task.Run(() => KeepLapAsync(paddock, progress.Track, lap, isBest, now.AddSeconds(-lap.Time))).ObserveInBackground();
            }

            if (progress.IsOver)
            {
                Finish(paddock, now);

                // After the results, which name the track they were driven on
                if (paddock.OpenNext())
                {
                    Show(paddock);
                }
            }
        }

        Commentate(paddock, now);
    }

    private void Finish(Paddock paddock, DateTimeOffset now)
    {
        if (InRoom)
        {
            var race = Guid.NewGuid();
            var crashes = paddock.Watch!.Crashes;
            var results = paddock.Heat.Results.Where(r => r.IsPerson && !_keeping.IsForgotten(r.UserId, paddock.StartedAt))
                .Select(r => new PastResult(race, now.UtcDateTime, paddock.Road.Track.Id, r.UserId, r.Name, r.Seat, r.Place, r.Points, crashes.Where(c => c.Key.Seat == r.Seat && c.Key.Turn > 0).ToDictionary(c => c.Key.Turn, c => c.Value))).ToList();
            paddock.Season = new Season([.. paddock.Season.Results, .. results]);
            Task.Run(() => KeepResultsAsync(results, paddock.StartedAt)).ObserveInBackground();
        }

        Show(paddock);
        SumUp(paddock, now);
    }

    private async Task KeepResultsAsync(IReadOnlyList<PastResult> results, DateTimeOffset startedAt)
    {
        foreach (var result in results)
        {
            try
            {
                await _keeping.SaveAsync(result.UserId, startedAt, () => SaveResultAsync(result));
            }
            catch (Exception e)
            {
                Log.Instance.Error($"The result of user {result.UserId} in race {result.RaceId} in room {app.SessionIdentity.Room} was not kept: {e}");
            }
        }
    }

    /// <summary>Keeps a person's best lap, unless it is from a room. The database holds one for each person and track, and takes only a faster one.</summary>
    /// <param name="isBest">It is the best lap on the track, which the pages show.</param>
    private async Task KeepLapAsync(Paddock paddock, string track, BestLap lap, bool isBest, DateTimeOffset begunAt)
    {
        try
        {
            if (lap.IsForEverybody)
            {
                await _keeping.SaveAsync(lap.UserId, begunAt, () => SaveLapAsync(track, lap));
            }

            if (isBest)
            {
                Show(paddock);
                await SendGhostAsync(paddock);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A lap of user {lap.UserId} on track {track} was not kept: {e}");
        }
    }

    /// <summary>Sends the best lap to the pages that race alone. In a room there are enough cars to look at.</summary>
    /// <param name="isGone">The best lap was deleted, so the pages have to drop it even when there is no other.</param>
    private async Task SendGhostAsync(Paddock paddock, int? client = null, bool isGone = false)
    {
        if (InRoom || (paddock.Best == null && !isGone))
        {
            return;
        }

        var ghost = paddock.Best is not { } best ? new RaceGhost { Track = "", Name = "", Path = [] } : new RaceGhost { Track = paddock.Road.Track.Id, Name = best.Name, Color = best.Color, Time = (float)best.Time, Path = best.Path };
        await app.SendMessageAsync(ghost, client is { } one ? [one] : [.. Clients(paddock).Select(c => c.SessionId)]);
    }
}

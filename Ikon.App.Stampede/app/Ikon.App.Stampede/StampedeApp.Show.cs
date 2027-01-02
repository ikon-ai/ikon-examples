/// <summary>The clock of the room: it steps the show 20 times a second and sends its state, the same few bytes to everybody: 10 times a second to the big screens during a show, and less often to the phones.</summary>
public partial class StampedeApp
{
    /// <summary>How often a big screen hears of the whole herd again when nothing changed, in steps. A lost or early message is made up for by the next.</summary>
    private const int RosterEvery = 4 * Show.Rate;

    /// <summary>The fewest steps between two messages about the herd while people pour in.</summary>
    private const int RosterApart = Show.Rate / 2;

    // What the clock measured since the last round ended, for the log
    private double _stepSum;
    private double _stepMost;
    private int _stepCount;
    private int _stateBytes;
    private int _heard;
    private int _tooManyBefore;

    /// <summary>Steps between two states for the big screens while a show is on: 10 a second. A phone gets every fourth of them.</summary>
    private const int StateEvery = Show.Rate / 10;

    /// <summary>Steps between two states while everybody waits, in the lobby and after the show: 2 a second, which keeps the pages' clocks set.</summary>
    private const int StateEveryWaiting = Show.Rate / 2;

    private const int PhonesEvery = 4;

    private int _stateAt;
    private int _statesSent;
    private int _rosterSeen = -1;
    private int _rosterAt;

    private async Task RunAsync()
    {
        var stop = app.StoppingToken;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1000.0 / Show.Rate));
        var began = Stopwatch.GetTimestamp();
        long done = 0;

        while (await timer.WaitForNextTickAsync(stop))
        {
            var due = (long)(Stopwatch.GetElapsedTime(began).TotalSeconds * Show.Rate) - done;

            // A machine that stood still for a while does not play the missed time in one go
            if (due > 4)
            {
                done += due - 4;
                due = 4;
            }

            if (due <= 0)
            {
                continue;
            }

            done += due;

            try
            {
                await StepAsync((int)due);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"A step of room {RoomTag} failed: {e.GetType().Name}");
            }
        }
    }

    private async Task StepAsync(int steps)
    {
        var started = Stopwatch.GetTimestamp();
        HerdState? state = null;
        HerdRoster? roster = null;
        HerdTally? tally = null;
        List<(News News, string? Sheet, Truth? Truth)> news = [];
        Look? look = null;
        string? measured = null;
        int[] everyone;
        int[] screens;
        var isForPhones = false;
        var isCleared = false;
        var isTallyForAll = false;

        lock (_gate)
        {
            (everyone, screens) = (_everyone, _screens);

            // An empty room stands still, and after a minute it forgets its herd. The page without a room keeps its computer herd
            if (everyone.Length == 0)
            {
                if (!InRoom || !_show.Idle(steps))
                {
                    return;
                }

                isCleared = true;
                _isVoiced = false;
                _showNumber++;
            }

            var before = _show.Phase;
            News? result = null;

            for (var i = 0; i < steps && !isCleared; i++)
            {
                _show.Step();

                foreach (var one in _show.News)
                {
                    // A language model writes a line about the round that ended, from what the rules counted
                    var isWritten = one.What == What.Winner || (one.What == What.Standings && one.C > 0);
                    var about = one.What == What.Winner ? one : result ?? one;
                    news.Add((one, isWritten ? Caller.Sheet(_show, about) : null, isWritten ? Caller.TruthOf(_show, about) : null));
                    result = one;
                }

                _show.News.Clear();
            }

            var isNewPhase = _show.Phase != before;

            // Every second step, counted from the last one that was sent, so that a late step does not make the next state late too
            if (_show.Tick - _stateAt >= (_show.Phase is Phase.Lobby or Phase.Final ? StateEveryWaiting : StateEvery) || isNewPhase)
            {
                _stateAt = _show.Tick;

                // A phone draws no herd and keeps the time itself, so a few states a second are enough for it. A new phase goes to everybody at once
                isForPhones = isNewPhase || ++_statesSent % PhonesEvery == 0 || _show.Phase is Phase.Lobby or Phase.Final;
                state = new HerdState { Round = _show.Round, Tick = _show.Tick, Data = Wire.State(_show) };
                _stateBytes = state.Data.Length;
            }

            if (isNewPhase && _show.Phase is Phase.Result or Phase.Final)
            {
                tally = Tally();
                isTallyForAll = true;
            }

            var revision = _show.Herd.Revision;

            if ((revision != _rosterSeen && _show.Tick - _rosterAt >= RosterApart) || _show.Tick - _rosterAt >= RosterEvery)
            {
                (_rosterSeen, _rosterAt) = (revision, _show.Tick);
                roster = new HerdRoster { Data = Wire.Roster(_show.Herd) };

                // The points and the best three are by place, and a place can change hands, so a big screen that shows them hears them again
                // with every herd
                if (_show.Phase is Phase.Result or Phase.Final)
                {
                    tally ??= Tally();
                }
            }

            var bots = _show.Herd.All.Count(a => a.IsBot);

            if (_look.Value is var old && (old.Phase != _show.Phase || old.IsVoiced != _isVoiced || old.Bots != bots))
            {
                look = new Look(_show.Phase, _isVoiced, bots);
            }

            var took = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            _stepSum += took;
            _stepMost = Math.Max(_stepMost, took);
            _stepCount++;

            if (isNewPhase && _show.Phase == Phase.Result && InRoom)
            {
                measured = string.Create(CultureInfo.InvariantCulture, $"round {_show.Index + 1} with {_show.Herd.Here} animals on {everyone.Length} pages: a step took {_stepSum / _stepCount:F3} ms on average and {_stepMost:F2} ms at most, the state is {_stateBytes} bytes, and {_heard} inputs were heard, of which {_show.TooMany - _tooManyBefore} were more than three in a second from one person");
                (_stepSum, _stepMost, _stepCount, _heard, _tooManyBefore) = (0, 0, 0, 0, _show.TooMany);
            }
        }

        if (look != null)
        {
            _look.Value = look;
        }

        if (isCleared)
        {
            Hush();
            _since.Clear();
            _hostNotice.Value = null;
            Log.Instance.Info($"Room {RoomTag} stood empty for a minute and let its herd go");
            return;
        }

        if (measured != null)
        {
            Log.Instance.Info($"Room {RoomTag}, {measured}");
        }

        if (state != null && (isForPhones ? everyone : screens) is { Length: > 0 } hearers)
        {
            await app.SendMessageAsync(state, hearers);
        }

        if (roster != null && screens.Length > 0)
        {
            await app.SendMessageAsync(roster, screens);
        }

        if (tally != null && (isTallyForAll ? everyone : screens) is { Length: > 0 } counters)
        {
            await app.SendMessageAsync(tally, counters);
        }

        foreach (var (one, sheet, truth) in news)
        {
            Call(one, sheet, truth);
        }
    }

    /// <summary>Everybody's points in one message. Call it holding <see cref="_gate"/>.</summary>
    private HerdTally Tally()
    {
        var best = new Packer();

        foreach (var animal in Wire.Best(_show.Herd))
        {
            best.Short(animal.Place);
        }

        return new HerdTally { Round = _show.Round, Points = Wire.Points(_show.Herd), Best = best.ToArray() };
    }

    /// <summary>A page can hear messages now: it gets what the others got before it came.</summary>
    private async Task OpenAsync()
    {
        var page = ReactiveScope.ClientId;
        HerdState state;
        HerdRoster? roster;
        HerdTally tally;

        lock (_gate)
        {
            state = new HerdState { Round = _show.Round, Tick = _show.Tick, Data = Wire.State(_show) };
            roster = _pages.GetValueOrDefault(page) ? new HerdRoster { Data = Wire.Roster(_show.Herd) } : null;
            tally = Tally();
        }

        await app.SendMessageAsync(state, page);
        await app.SendMessageAsync(tally, page);

        if (roster != null)
        {
            await app.SendMessageAsync(roster, page);
        }
    }
}

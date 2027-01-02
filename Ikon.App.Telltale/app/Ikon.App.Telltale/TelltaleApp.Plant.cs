/// <summary>Where a page of a plant is.</summary>
public enum Phase
{
    Opening,
    Running,

    /// <summary>No plant has this id, or its owner deleted it.</summary>
    Gone,

    /// <summary>The plant could not be read. The next page that opens tries again.</summary>
    Unreachable,
}

/// <param name="LookLeft">Seconds until whoever went to look reports back, or 0.</param>
/// <param name="StopLeft">Seconds until a stopped line starts again, or 0.</param>
public sealed record LineView(bool IsSlowed, bool IsStopped, bool IsTripped, int LookLeft, int StopLeft, bool IsLearning);

/// <summary>A finding as the pages show it. Names in it have passed their check, or are "Operator 3".</summary>
/// <param name="Plain">The sentence that code made.</param>
/// <param name="Said">The sentence the shift lead said, once it has been checked. Null until then.</param>
/// <param name="How">"" when the model's first sentence held, "rewritten" when its second did, "plain" when code's sentence was said in its place.</param>
/// <param name="LookBy">Who is looking at it now, or sent somebody who is. Null when nobody is.</param>
/// <param name="IsSent">Whoever <paramref name="LookBy"/> names sent somebody and did not go themselves.</param>
/// <param name="Clarity">How far the reading is from normal, as a word: "clear", "very clear", or "" where that says nothing.</param>
public sealed record FindingView(int Id, int Line, Gauge Gauge, ImmutableList<Gauge> Also, Method Method, Stage Stage, int FromTick, int AtTick, string Clock, string Plain, string? Said, string How, string? Cause, Deed? Suggested,
    string? TakenBy, string? LookBy, bool IsSent, string Clarity, int? ToLimit, double? Expected, double Band);

/// <param name="Tone">What kind of line it is, for its mark: "found", "alarm", "person", "plant" or "ended".</param>
public sealed record LogView(int Number, string Clock, int Line, string Text, string Tone);

/// <param name="IsWriting">The shift lead is still writing it, and what is shown is what code wrote.</param>
/// <param name="IsRecorded">The shift's readings were played from a recording, and not simulated.</param>
public sealed record NoteView(int Shift, string Text, bool IsWriting, bool IsPlain, bool IsRecorded, ImmutableList<LogView> Rows);

/// <param name="Kind">What the readings are, as the feed says it: "Simulation", "Recording", "Live".</param>
/// <param name="Notice">What there is to say about how a recording was read: rows that were sorted or left out, gaps, its own pace. Null when there is nothing.</param>
public sealed record WallView(Phase Phase, int Shift, bool IsRecording, string Kind, string? Notice, bool TakesOrders, ImmutableList<LineView> Lines, ImmutableList<FindingView> Findings, ImmutableList<LogView> Log, NoteView? Note,
    ImmutableList<string> People, int Speaking, int Said, int Rewritten, int Replaced, string Clock)
{
    public static readonly WallView Opening = new(Phase.Opening, 1, false, "Simulation", null, true, [], [], [], null, [], 0, 0, 0, 0, "00:00");
}

/// <summary>The plant of a room: it runs while somebody watches, four times a second, and stands still otherwise.</summary>
public partial class TelltaleApp
{
    private const int Each = Plants.Lines * Plants.PerLine;

    // How much of the past a page gets when it opens: what the largest chart shows
    private const int PastRows = 6 * 60 * Plants.TicksPerSecond;
    private const int RowsAMessage = 60 * Plants.TicksPerSecond;
    private const int LogShown = 80;

    private static readonly TimeSpan Beat = TimeSpan.FromMilliseconds(1000.0 / Plants.TicksPerSecond);

    private Watch? _watch;
    private int _shift = 1;
    private Recording? _recording;
    private readonly List<Taken> _taken = [];
    private readonly Crew _crew = new();

    // The last readings, newest last, as a ring
    private readonly float[] _past = new float[PastRows * Each];
    private int _pastCount;
    private int _pastNext;

    // The pages whose wall has said that it can receive readings
    private readonly ConcurrentDictionary<int, bool> _pages = new();

    private CancellationTokenSource? _running;
    private int _shownLog = -1;

    // The handover note of the shift before this one, and the log it was written from
    private NoteState? _note;

    private sealed record NoteState(int Shift, string Text, bool IsWriting, bool IsPlain, bool IsRecorded, IReadOnlyList<Entry> Entries);

    // The feed of the shift that runs, and how many things were pressed in it, which gives each its place in the order
    private IFeed? _feed;
    private int _pressed;

    // Pages whose wall asked for readings before the page had arrived. They get them once it has
    private readonly ConcurrentDictionary<int, bool> _waiting = new();

    // What the measurements at the end of a shift are made from
    private long _stepTime;
    private long _bytesSent;
    private int _watchedTicks;

    private ulong Seed => Stored.Seed(Room);

    /// <summary>Reads whose plant this is and where it stood. A room id that no plant has shows nothing.</summary>
    private async Task OpenPlantAsync()
    {
        // Never ends before its caller has kept it: a start that fails at once would otherwise clear the field first and be kept as failed afterwards
        await Task.Yield();

        if (!Stored.MayBeId(Room))
        {
            Put(Phase.Gone);
            return;
        }

        try
        {
            await TablesAsync().WaitAsync(LongestRead);
            var plant = await ReadPlantAsync(Room).WaitAsync(LongestRead);

            lock (_gate)
            {
                if (plant == null)
                {
                    Put(Phase.Gone);
                    return;
                }

                _owner = plant.UserId;
                _shift = Math.Max(1, plant.Shift);
                _recording = plant.Recording;
                _note = plant.Note;
                _savedNoteShift = plant.Note?.Shift ?? 0;
                _savedTick = plant.Tick;

                foreach (var by in plant.Taken.Select(t => t.By).Distinct())
                {
                    _crew.Remember(by, plant.Names.GetValueOrDefault(by));
                }

                BuildShift(plant.Tick, plant.Taken);
                Show();
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Plant {Tag} could not be read: {e.GetType().Name}");

            lock (_gate)
            {
                // The next page that opens tries again
                _opening = null;
                Put(Phase.Unreachable);
            }
        }
    }

    private void Put(Phase phase)
    {
        lock (_gate)
        {
            _wall.Value = WallView.Opening with { Phase = phase, Shift = _shift };
        }
    }

    /// <summary>
    /// Makes the shift's plant and plays it to where it stood: the same seed, and the same things pressed at the same ticks, give the same readings and the same log.
    /// A new shift is played through its pre-roll, so the charts are full and the detectors know what is normal. Call it with the gate held.
    /// </summary>
    private void BuildShift(int toTick, IReadOnlyList<Taken> taken)
    {
        _feed = Feeds.Open(Seed, _shift, _recording);
        _taken.Clear();
        _taken.AddRange(Shifts.InOrder(taken));
        _pressed = _taken.Count == 0 ? 0 : _taken.Max(t => t.Order) + 1;
        _pastCount = _pastNext = 0;
        _said.Clear();
        _shownLog = -1;

        // Nothing is being said in a shift that has only just begun
        _speaking = 0;
        _watch = Shifts.Open(_feed, _recording?.FirstTick ?? 0, toTick, _taken, _recording?.EndTick ?? Schedule.LastTick, Remember);
    }

    private void Remember(ReadOnlySpan<float> row)
    {
        row.CopyTo(_past.AsSpan(_pastNext * Each, Each));
        _pastNext = (_pastNext + 1) % PastRows;
        _pastCount = Math.Min(PastRows, _pastCount + 1);
    }

    /// <summary>The plant runs from the first page that opens. Call it with the gate held.</summary>
    private void StartRunning()
    {
        if (_running != null || _watch == null)
        {
            return;
        }

        var running = _running = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        Task.Run(() => RunAsync(running.Token)).ObserveInBackground();
        Task.Run(() => SayAsync(running.Token)).ObserveInBackground();
    }

    /// <summary>And stands still when the last page has left: no reading is made, nothing is said, and no model is asked.</summary>
    private void StopRunning()
    {
        lock (_gate)
        {
            _running?.Cancel();
            _running = null;
            Silence();
        }
    }

    private async Task RunAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(Beat);

        try
        {
            while (await timer.WaitForNextTickAsync(stop))
            {
                try
                {
                    await TickAsync(stop);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Instance.Error($"A tick failed in plant {Tag}: {e.GetType().Name}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The last page left
        }
    }

    private async Task TickAsync(CancellationToken stop)
    {
        PlantBeat? beat = null;
        var isOver = false;
        int tick, shift;

        lock (_gate)
        {
            if (stop.IsCancellationRequested || _watch == null || _wall.Value.Phase != Phase.Running)
            {
                return;
            }

            var began = Stopwatch.GetTimestamp();
            Span<float> row = stackalloc float[Each];

            if (_watch.Step(row))
            {
                Remember(row);
                beat = new PlantBeat { Shift = _shift, Tick = _watch.Tick - 1, Readings = System.Runtime.InteropServices.MemoryMarshal.AsBytes(row).ToArray() };
            }

            tick = _watch.Tick;
            shift = _shift;
            isOver = _watch.IsOver || _recording == null && tick >= Schedule.LastTick;
            var news = _watch.TakeNews();

            foreach (var item in news)
            {
                Announce(item);
            }

            // The pages are drawn again when something happened, and every two seconds while something is going on, for the figures that move
            var isBusy = _watch.Open.Any() || Enumerable.Range(0, Plants.Lines).Any(l => _watch.LineOf(l) is { IsStopped: true } or { LookUntil: >= 0 } || !_watch.IsSteady(l));

            if (news.Count > 0 || _watch.Log.Count != _shownLog || isBusy && tick % (2 * Plants.TicksPerSecond) == 0 || tick % (10 * Plants.TicksPerSecond) == 0)
            {
                Show();
            }

            _watchedTicks++;
            _stepTime += Stopwatch.GetTimestamp() - began;
        }

        if (beat != null && !_pages.IsEmpty)
        {
            int[] pages = [.. _pages.Keys];
            _bytesSent += beat.Readings.Length + 16;
            await app.SendMessageAsync(beat, pages);
        }

        if (isOver)
        {
            // The shift that this tick was of: one that somebody ended in the same moment is not ended again
            await EndShiftAsync(shift);
        }
        else if (tick % (15 * Plants.TicksPerSecond) == 0)
        {
            SaveProgressAsync().ObserveInBackground();
        }
    }

    /// <summary>A page's wall can receive readings now: it gets the past, and every beat from here on. It asks again when it was away.</summary>
    private async Task WallOpenedAsync()
    {
        var client = ReactiveScope.ClientId;

        lock (_gate)
        {
            if (!_arrived.Contains(client))
            {
                // The wall is drawn before its person's name has been read. It gets its readings when the page has arrived
                _waiting[client] = true;
                return;
            }
        }

        // The past is some 200 kB, and a page asks for it when it opens or comes back, not over and over
        if (_pasts.Take(client.ToString(CultureInfo.InvariantCulture), DateTimeOffset.UtcNow))
        {
            await SendPastAsync([client]);
        }
    }

    private readonly Allowance _pasts = new(most: 6, TimeSpan.FromMinutes(1));

    private async Task SendPastAsync(IReadOnlyList<int> clients)
    {
        List<PlantPast> past = [];

        lock (_gate)
        {
            if (_watch == null)
            {
                return;
            }

            var first = _watch.Tick - _pastCount;
            var oldest = (_pastNext - _pastCount + PastRows) % PastRows;

            for (var done = 0; done < _pastCount || done == 0; done += RowsAMessage)
            {
                var rows = Math.Min(RowsAMessage, _pastCount - done);
                var bytes = new byte[rows * Each * sizeof(float)];

                for (var r = 0; r < rows; r++)
                {
                    var at = (oldest + done + r) % PastRows;
                    System.Runtime.InteropServices.MemoryMarshal.AsBytes(_past.AsSpan(at * Each, Each)).CopyTo(bytes.AsSpan(r * Each * sizeof(float)));
                }

                past.Add(new PlantPast { Shift = _shift, First = first + done, IsFirst = done == 0, Readings = bytes });
            }

            // From here on the page gets every beat. One that overtakes the past is placed by its tick
            foreach (var client in clients)
            {
                if (_arrived.Contains(client))
                {
                    _pages[client] = true;
                }
            }
        }

        foreach (var message in past)
        {
            await app.SendMessageAsync(message, clients);
        }
    }

    /// <summary>The shift is over: its handover note is written from its log, and the next shift begins.</summary>
    /// <param name="shift">The shift to end. When the plant is in another one by now (it was ended twice, or ended by itself in the same moment), nothing happens.</param>
    /// <param name="isSwitching">The next shift runs on another feed: <paramref name="recording"/>, or the simulation when that is null.</param>
    /// <returns>Whether that shift was ended.</returns>
    private async Task<bool> EndShiftAsync(int shift, bool isSwitching = false, Recording? recording = null)
    {
        Watch ended;
        string digest;
        Ground.Facts facts;

        lock (_gate)
        {
            if (_watch == null || _wall.Value.Phase != Phase.Running || shift != _shift)
            {
                return false;
            }

            ended = _watch;
            ended.Close();
            (digest, facts) = Handover.Digest(ended);
            _note = new NoteState(shift, Handover.Plain(ended), IsWriting: true, IsPlain: true, _recording != null, [.. ended.Log]);
            Measured(ended);
            Silence();
            _toSay.Clear();

            if (isSwitching)
            {
                _recording = recording;
            }

            _shift++;
            BuildShift(0, []);
            _savedTick = isSwitching ? 0 : -1;
            Show();
        }

        await SendPastAsync([.. _pages.Keys]);

        // Not awaited: the plant runs on while the database is written
        SaveProgressAsync().ObserveInBackground();
        WriteNoteAsync(shift, digest, facts).ObserveInBackground();
        return true;
    }

    /// <summary>One line in the log for each shift: what it cost to run and how the shift lead did. No name, word or room id is in it.</summary>
    private void Measured(Watch ended)
    {
        var minutes = _watchedTicks / (60.0 * Plants.TicksPerSecond);

        if (minutes < 0.5)
        {
            return;
        }

        var stepMs = _stepTime * 1000.0 / Stopwatch.Frequency;
        List<double> delays = [.. _delays.Order()];
        var median = delays.Count == 0 ? "none" : delays[delays.Count / 2].ToString("0.0", CultureInfo.InvariantCulture);
        var wall = _wall.Value;
        Log.Instance.Info(string.Create(CultureInfo.InvariantCulture,
            $"Plant {Tag} shift {_shift}: watched {minutes:0.0} min, {stepMs / minutes:0.0} ms of processor a minute, {_bytesSent / minutes / 1024:0.0} kB a minute to all pages, {ended.Findings.Count} findings, lines said {wall.Said} (rewritten {wall.Rewritten}, plain {wall.Replaced}), seconds from finding to its sentence {median} (of {delays.Count})"));
        _stepTime = _bytesSent = 0;
        _watchedTicks = 0;
        _delays.Clear();
        _counts = default;
    }

    /// <summary>Builds what every page shows. Call it with the gate held.</summary>
    private void Show()
    {
        if (_watch is not { } watch)
        {
            return;
        }

        var second = watch.Second;
        _shownLog = watch.Log.Count;
        var lines = ImmutableList.CreateBuilder<LineView>();

        for (var l = 0; l < Plants.Lines; l++)
        {
            var state = watch.LineOf(l);
            lines.Add(new LineView(state.IsSlowed, state.IsStopped, state.IsTripped, Math.Max(0, state.LookUntil - second), state.IsStopped ? Math.Max(0, state.StoppedUntil - second) : 0, !state.IsStopped && !watch.IsSteady(l)));
        }

        var findings = ImmutableList.CreateBuilder<FindingView>();

        // The worst first, then the newest
        foreach (var finding in watch.Open.OrderByDescending(f => f.Stage).ThenByDescending(f => f.At))
        {
            var brief = Words.Brief(finding, second, watch.LineOf(finding.Line));
            _said.TryGetValue(finding.Id, out var said);
            var sensor = Plants.Of(finding.Gauge);
            List<Gauge> also = [.. finding.Also.Select(a => a.Gauge)];

            if (finding.Method == Method.Twin && sensor.Twin is { } twin)
            {
                also.Add(twin);
            }

            // A sentence that a model wrote is of the moment it was said. Once the line has been slowed or put back since, it says "while line speed is steady" of a line that is not,
            // so code's sentence of now is shown in its place. Code's own sentence is always the one of now
            var isAsSaid = said != null && said.How != "plain" && said.Held == finding.IsHeld;

            findings.Add(new FindingView(finding.Id, finding.Line, finding.Gauge, [.. also], finding.Method, finding.Stage, finding.From * Plants.TicksPerSecond, finding.At * Plants.TicksPerSecond, Words.Clock(finding.At), brief.Plain,
                said == null ? null : isAsSaid ? said.Text : brief.Plain, said == null ? "" : isAsSaid ? said.How : "plain", finding.Cause >= 0 && finding.Cause < brief.Causes.Count ? brief.Causes[finding.Cause] : null, said?.Suggested is { } deed && brief.Deeds.Contains(deed) ? deed : null,
                finding.AckBy == null ? null : _crew.NameOf(finding.AckBy), finding.LookBy == null ? null : _crew.NameOf(finding.LookBy), finding.IsSent, Sentinel.Clarity(finding.Spreads), finding.ToLimit,
                finding.Method is Method.Twin or Method.FlatLine or Method.Limit || finding.IsHeld ? null : finding.Expected, 3 * finding.Scatter));
        }

        var note = _note == null ? null : new NoteView(_note.Shift, _note.Text, _note.IsWriting, _note.IsPlain, _note.IsRecorded, Rows(_note.Entries, int.MaxValue));
        _wall.Value = new WallView(Phase.Running, _shift, _recording != null, _feed?.Kind ?? "Simulation", _recording?.Notice, watch.TakesOrders, lines.ToImmutable(), findings.ToImmutable(), Rows(watch.Log, LogShown), note, [.. _crew.Here.Select(m => m.Shown)],
            _speaking, _counts.Said, _counts.Rewritten, _counts.Replaced, Words.Clock(second));
    }

    private ImmutableList<LogView> Rows(IReadOnlyList<Entry> entries, int most)
    {
        var rows = ImmutableList.CreateBuilder<LogView>();

        for (var i = Math.Max(0, entries.Count - most); i < entries.Count; i++)
        {
            var entry = entries[i];
            var tone = entry.What switch
            {
                Happened.Found or Happened.Rising => "found",
                Happened.Alarm => "alarm",
                Happened.Plant => entry.Told == Told.Tripped ? "alarm" : "plant",
                Happened.Ended => "ended",
                _ => "person",
            };
            rows.Add(new LogView(i, Words.Clock(entry.Second), entry.Line, Words.Entry(entry, _crew.NameOf(entry.By)), tone));
        }

        return rows.ToImmutable();
    }
}

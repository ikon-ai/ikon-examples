public enum Stage
{
    /// <summary>The studio is being read.</summary>
    Opening,

    /// <summary>No studio has this link, or its owner deleted it.</summary>
    Gone,

    /// <summary>The database could not be read.</summary>
    Unreachable,

    /// <summary>The studio is open and nothing has been put on yet.</summary>
    Idle,

    /// <summary>A document is being read, checked and planned.</summary>
    Making,

    /// <summary>The programme that was made last is loaded and waits for its host.</summary>
    Ready,

    OnAir,
    Ended,
}

/// <summary>One line of the transcript.</summary>
/// <param name="Who">"nora", "felix", "host" for the host of the session, or "listener".</param>
/// <param name="Listener">The listener's number when a listener asked.</param>
/// <param name="Passage">The passage the line is about, or 0.</param>
/// <param name="Mark">"" for a line as its host wrote it, "rewritten", "read" for a line read from the document, "answer", "question", or "ready" for a line that needs no model.</param>
/// <param name="IsCut">Somebody broke in while it was said.</param>
public sealed record LineView(int Id, string Who, int Listener, string Words, int Segment, int Passage, string Mark, bool IsCut);

/// <summary>What every page in the studio shows.</summary>
/// <param name="Number">Changes whenever another programme is put on, so that nothing of an earlier one is applied to a later.</param>
/// <param name="Lit">The passage that is being discussed.</param>
/// <param name="IsListening">Somebody has the floor: they hold the button, or what they asked is being read.</param>
/// <param name="HasOwn">The host has a programme of their own that the studio can load, while something else is in it.</param>
public sealed record ShowView(int Number, Stage Stage, bool IsSample, string Title, string Site, bool IsCut, int Minutes, Tone Tone, ImmutableList<Segment> Order, ImmutableList<Passage> Passages,
    int Segment, double Spent, double Elapsed, ImmutableList<LineView> Lines, string Speaker, bool IsSpeaking, bool IsListening, int Lit, string? Notice, string Step, int Turns, int Rewritten, int Replaced, bool IsNotKept, bool HasOwn = false)
{
    public static readonly ShowView Opening = new(0, Stage.Opening, false, "", "", false, 5, Tone.Briefing, [], [], 0, 0, 0, [], "", false, false, 0, null, "", 0, 0, 0, false);
}

/// <summary>What is on the air and how it gets there: one loop for each programme, which says what the programme says is due.</summary>
public partial class OnAirApp
{
    // The page keeps this many lines of the transcript
    private const int MostLines = 60;
    private static readonly TimeSpan Breath = TimeSpan.FromMilliseconds(280);

    /// <summary>A turn that is ready to be said.</summary>
    /// <param name="IsOutOfThoughts">The payer's day is used up, so the programme stops after this line.</param>
    /// <param name="Payer">Whose day the line's voice counts towards, or empty for a line whose voice is kept as a file.</param>
    private sealed record Ready(string Words, int Passage, string Mark, Task<AudioClip?> Voice, bool IsOutOfThoughts = false, string Payer = "");

    /// <summary>A question that passed its check, with everything of it that could still be said or shown.</summary>
    /// <param name="Line">Its line in the transcript.</param>
    /// <param name="Cue">The cue of its answer.</param>
    /// <param name="Answers">The lines in the transcript in which a host answered it.</param>
    /// <param name="Stop">Ends the writing of its answer.</param>
    private sealed record Asked(string UserId, int Line, int Cue, List<int> Answers, CancellationTokenSource Stop);

    // Everything below is read and written with the gate held.
    // Who has the floor and what may play. Every press, question and line carries what this gave it
    private readonly Air _air = new();

    // What ends each line that plays now: a host's turn, or a ready line said to whoever has the floor
    private readonly Dictionary<Air.Sound, CancellationTokenSource> _sounding = [];

    // The host's turn that is being said, which whoever breaks in cuts short
    private Air.Sound? _speaking;
    // Counts the programmes that were put in this studio
    private int Number => _air.Programme;
    private Programme? _programme;
    private Source _source = Sample.Source;
    private Tone _tone = Tone.Briefing;
    private bool _isSample;

    // Who pays for the programme that is on: its host
    private string _payer = "";
    private CancellationTokenSource? _run;
    private Cue? _onAir;
    private int _lineIds;
    private readonly Dictionary<int, Task<Ready>> _ready = [];

    // The questions of the programme that is on, by their numbers
    private readonly Dictionary<int, Asked> _asked = [];

    // The programme the host made last. It stays reachable while the sample or a failed attempt is in the studio
    private Kept? _kept;
    private bool _isStarting;

    // What was said in each segment, for the model that writes the next turn
    private readonly List<(int Segment, Spoken Line)> _said = [];
    private Stopwatch _clock = new();

    private Stage Now => _show.Value.Stage;

    /// <summary>The sample programme. Its lines and voices are ready, so it costs nothing and plays at once.</summary>
    private void PutSample() => Put(new Programme(Sample.Order, Sample.Script), Sample.Source, Sample.Order, isSample: true, minutes: 5, Tone.Briefing, payer: "", Stage.OnAir);

    /// <summary>The programme that the host made last waits for them: it costs money to play, so it does not start by itself.</summary>
    private void PutKept(Kept kept) => Put(null, kept.Source, kept.Order, isSample: false, kept.Minutes, kept.Tone, payer: _owner, Stage.Ready);

    /// <summary>Ends every line that plays, on every page. Call it with the gate held, after <see cref="Air"/> has been told why.</summary>
    private void Silence()
    {
        // A line that is cancelled may clean up after itself before Cancel returns, so the list is emptied first
        CancellationTokenSource[] sounds = [.. _sounding.Values];
        _sounding.Clear();
        _speaking = null;
        Hush();

        foreach (var sound in sounds)
        {
            sound.Cancel();
        }
    }

    /// <summary>Nothing of the questions of the programme that was on is written, said or shown any more. Call it with the gate held.</summary>
    private void DropQuestions()
    {
        Asked[] dropped = [.. _asked.Values];
        _asked.Clear();

        foreach (var asked in dropped)
        {
            asked.Stop.Cancel();
        }
    }

    /// <summary>Puts a programme in the studio in place of whatever was there. Call it with the gate held.</summary>
    private int Put(Programme? programme, Source source, IReadOnlyList<Segment> order, bool isSample, int minutes, Tone tone, string payer, Stage stage)
    {
        var number = _air.Put(isOn: programme != null);
        _run?.Cancel();
        _run = null;
        Silence();
        DropQuestions();
        _programme = programme;
        _source = source;
        _tone = tone;
        _isSample = isSample;
        _payer = payer;
        _onAir = null;
        _ready.Clear();
        _said.Clear();
        Interlocked.Exchange(ref _voicedLetters, 0);
        _show.Value = ShowView.Opening with
        {
            Number = number, Stage = stage, IsSample = isSample, Title = source.Title, Site = source.Site, IsCut = source.IsCut, Minutes = minutes, Tone = tone,
            Order = [.. order], Passages = [.. source.Passages], Lit = order[0].Passages.FirstOrDefault(), HasOwn = _kept != null && (isSample || !ReferenceEquals(source, _kept.Source)),
        };

        if (programme != null)
        {
            var run = _run = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            _clock = Stopwatch.StartNew();
            WarmReadyLines();
            RunAsync(number, run.Token).ObserveInBackground();
        }

        return number;
    }

    /// <summary>Takes the programme off the air. Call it with the gate held.</summary>
    private void End(string? notice)
    {
        _air.Stop();
        _run?.Cancel();
        _run = null;
        _programme = null;
        _onAir = null;
        Silence();
        DropQuestions();
        _show.Value = _show.Value with { Stage = Stage.Ended, Speaker = "", IsSpeaking = false, IsListening = false, Notice = notice };
    }

    private async Task RunAsync(int number, CancellationToken stop)
    {
        try
        {
            while (true)
            {
                await WaitForSomebodyAsync(stop);
                await WaitForTheFloorAsync(stop);
                Cue? cue;
                Task<Ready> making;
                bool isPickedUp;

                lock (_gate)
                {
                    if (Number != number || _programme == null)
                    {
                        return;
                    }

                    if (_air.IsFloorTaken)
                    {
                        continue;
                    }

                    cue = _programme.Next();

                    if (cue == null)
                    {
                        break;
                    }

                    making = ReadyFor(number, cue, null);
                    isPickedUp = _programme.IsPickedUp(cue);
                }

                var ready = await making.WaitAsync(stop);

                lock (_gate)
                {
                    if (Number != number || _programme == null)
                    {
                        return;
                    }

                    // Somebody may have broken in while the turn was written: then the floor is theirs, or an answer is due first
                    if (_air.IsFloorTaken || _programme.Next()?.Number != cue.Number)
                    {
                        continue;
                    }
                }

                if (isPickedUp && !await SayAsync(number, cue, new Ready(Plain.BackToIt, 0, "ready", ClipAsync(Hosts.Of(cue.Who), Plain.BackToIt)), isAside: true, stop))
                {
                    continue;
                }

                var clock = Stopwatch.StartNew();
                var isSaid = await SayAsync(number, cue, ready, isAside: false, stop);

                lock (_gate)
                {
                    if (Number != number || _programme == null)
                    {
                        return;
                    }

                    if (!isSaid)
                    {
                        // Whoever broke in has marked the turn as cut short, and it comes back
                        continue;
                    }

                    _programme.Said(cue, clock.Elapsed.TotalSeconds);
                    _ready.Remove(cue.Number);

                    if (cue.Kind == CueKind.Talk)
                    {
                        _said.Add((cue.Segment, new Spoken(Hosts.Of(cue.Who).Name, ready.Words)));
                    }

                    var segment = _programme.IsOver ? cue.Segment : _programme.Segment;
                    _show.Value = _show.Value with
                    {
                        Segment = segment, Spent = _programme.SpentIn(segment), Elapsed = _programme.Elapsed,
                        Turns = _show.Value.Turns + (cue.Kind == CueKind.Talk && cue.Script == null ? 1 : 0),
                        Rewritten = _show.Value.Rewritten + (cue.Kind == CueKind.Talk && ready.Mark == "rewritten" ? 1 : 0),
                        Replaced = _show.Value.Replaced + (cue.Kind == CueKind.Talk && ready.Mark == "read" ? 1 : 0),
                    };

                    if (ready.IsOutOfThoughts)
                    {
                        End(DailyLimit.WhyNot(Costly.Thought, int.MaxValue));
                        return;
                    }
                }

                await Task.Delay(Breath, stop);
            }

            lock (_gate)
            {
                if (Number != number)
                {
                    return;
                }

                var show = _show.Value;

                if (!_isSample)
                {
                    // One line for each programme that ran to its end: no word of it, only how it went
                    Log.Instance.Info($"A programme of {show.Minutes} min in studio {Tag} ended after {Seconds(_clock.Elapsed.TotalSeconds)} s, {Seconds(show.Elapsed)} s of it in segments: {show.Turns} turns, {show.Rewritten} rewritten, {show.Replaced} read from the document, {Interlocked.Read(ref _voicedLetters)} letters voiced for money");
                }

                End(null);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Another programme was put on, or the studio closed
        }
        catch (Exception e)
        {
            // Also a cancellation that did not come from this programme's own token: something below gave up, and nobody else ends the programme
            Log.Instance.Error($"The programme of studio {Tag} broke off: {e.GetType().Name}");

            lock (_gate)
            {
                // The page must not go on saying "on air" over a programme that has stopped
                if (Number == number)
                {
                    End("The programme broke off. Start it again.");
                }
            }
        }
    }

    private static string Seconds(double seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>While no page is open, nothing is said and nothing is written: nobody is there to hear it.</summary>
    private async Task WaitForSomebodyAsync(CancellationToken stop)
    {
        while (app.Clients.Count == 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), stop);
        }
    }

    private async Task WaitForTheFloorAsync(CancellationToken stop)
    {
        Task? waiting;

        lock (_gate)
        {
            waiting = _air.FloorFree;
        }

        if (waiting == null)
        {
            return;
        }

        try
        {
            await waiting.WaitAsync(LongestWait, stop);
        }
        catch (TimeoutException)
        {
            // A press that never ended, such as a page that lost its button while it was held. The programme goes on without it
            Log.Instance.Warning($"Studio {Tag} stopped waiting for somebody who had the floor");

            lock (_gate)
            {
                _air.GiveUp();
                _show.Value = _show.Value with { IsListening = false };
            }

            // A button that is still held is held for nothing now: its sound is dropped and its person is told
            foreach (var key in _presses.Keys.ToList())
            {
                if (_presses.TryRemove(key, out _))
                {
                    _problem.SetFor(key.Client, "The hosts waited 40 seconds and went on. Let go of the button and ask again.");
                }
            }
        }
    }

    /// <summary>The turn for a cue: the one that is being made or was made, or a new one. Call it with the gate held.</summary>
    /// <param name="before">The turn that is said before this one and is not in the record yet, when this one is written ahead.</param>
    private Task<Ready> ReadyFor(int number, Cue cue, Spoken? before)
    {
        if (_ready.TryGetValue(cue.Number, out var known))
        {
            return known;
        }

        var said = _said.Where(s => s.Segment == cue.Segment).Select(s => s.Line).ToList();

        if (before != null && cue.Turn > 0)
        {
            said.Add(before);
        }

        var stop = _run?.Token ?? app.StoppingToken;
        return _ready[cue.Number] = PrepareAsync(cue, _source, _show.Value.Order, _tone, _payer, _isSample, [.. said.TakeLast(8)], stop);
    }

    /// <summary>Says one line: puts it on every page, plays its voice, and writes the next turn meanwhile.</summary>
    /// <param name="isAside">A short line of the hosts' own that belongs to no cue, such as "Back to where we were".</param>
    /// <returns>False when the line was not said to its end: somebody broke in, or the studio moved on. The cue then stays due.</returns>
    private async Task<bool> SayAsync(int number, Cue cue, Ready ready, bool isAside, CancellationToken stop)
    {
        var host = Hosts.Of(cue.Who);
        Air.Sound sound;
        CancellationTokenSource speech;
        int lineId;

        lock (_gate)
        {
            if (_programme == null || _air.Begin(number) is not { } begun)
            {
                return false;
            }

            sound = begun;
            speech = _sounding[sound] = CancellationTokenSource.CreateLinkedTokenSource(stop);
            _speaking = sound;
            lineId = ++_lineIds;

            if (!isAside)
            {
                _onAir = cue;

                // The next turn is written while this one is said, so the hosts don't fall silent between turns
                if (cue.Kind != CueKind.Answer && _programme.Foresee(Estimate(ready.Words)) is { } next)
                {
                    ReadyFor(number, next, new Spoken(host.Name, ready.Words));
                }

                if (cue.Kind == CueKind.Answer && _asked.TryGetValue(cue.Question, out var asked))
                {
                    asked.Answers.Add(lineId);
                }
            }

            var show = _show.Value;
            var line = new LineView(lineId, host.Key, 0, ready.Words, cue.Segment, ready.Passage, cue.Kind == CueKind.Answer ? "answer" : ready.Mark, false);
            _show.Value = show with
            {
                Lines = Trim(show.Lines.Add(line)), Speaker = host.Key, IsSpeaking = true, Segment = cue.Kind == CueKind.Answer ? show.Segment : cue.Segment,
                Lit = ready.Passage > 0 ? ready.Passage : show.Lit,
            };
        }

        var shown = Stopwatch.StartNew();

        try
        {
            var ears = Ears();
            AudioClip? clip = null;

            if (ears.Length > 0)
            {
                try
                {
                    clip = await ready.Voice.WaitAsync(LongestVoicing, speech.Token);

                    // A line that was written while no page had the sound on has no voice yet
                    if (clip == null && ready.Payer.Length > 0)
                    {
                        clip = await VoiceAsync(host, ready.Words, ready.Payer, speech.Token);

                        if (clip != null && !isAside)
                        {
                            KeepVoice(cue, ready, clip);
                        }
                    }
                }
                catch (TimeoutException)
                {
                    // The voice did not come. The words are on the page, and they get what is left of their time
                }
            }

            var isHeard = false;

            if (clip != null)
            {
                Task<AudioPlaybackOutcome> playing;

                lock (_gate)
                {
                    // Whoever cut this line stopped the sound under this lock, so a sound that starts here starts before any such stop or not at all
                    if (!_air.MayPlay(sound))
                    {
                        return false;
                    }

                    NoteFirstSound(cue);
                    playing = Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace, Analyzers = [_levels] }).Completion;
                }

                var outcome = await playing.WaitAsync(speech.Token);

                if (outcome == AudioPlaybackOutcome.Replaced)
                {
                    // Another sound took its place, so it was not said, and it comes back
                    return false;
                }

                isHeard = outcome == AudioPlaybackOutcome.Finished;
            }

            // Without a voice, with one that failed on the way, or when the last listener turned the sound off, the words stay for what is left of the time it takes to read them
            if (!isHeard)
            {
                NoteFirstSound(cue);
                await Task.Delay(Saying.StillToRead(ready.Words, shown.Elapsed), speech.Token);
            }

            lock (_gate)
            {
                return _air.MayPlay(sound);
            }
        }
        catch (OperationCanceledException)
        {
            // Whoever cancelled it has stopped the sound
            stop.ThrowIfCancellationRequested();
            return false;
        }
        finally
        {
            lock (_gate)
            {
                _air.End(sound);
                _sounding.Remove(sound);

                if (_speaking == sound)
                {
                    _speaking = null;
                }

                if (Number == number)
                {
                    if (_onAir?.Number == cue.Number && !isAside)
                    {
                        _onAir = null;
                    }

                    if (_show.Value.Lines.LastOrDefault()?.Id == lineId)
                    {
                        _show.Value = _show.Value with { IsSpeaking = false };
                    }
                }
            }

            speech.Dispose();
        }
    }

    /// <summary>A voice that was made on the air is kept with its turn, so a turn that is cut short and comes back is not voiced and paid for again.</summary>
    private void KeepVoice(Cue cue, Ready ready, AudioClip clip)
    {
        lock (_gate)
        {
            if (_ready.TryGetValue(cue.Number, out var kept) && kept.IsCompletedSuccessfully && ReferenceEquals(kept.Result, ready))
            {
                _ready[cue.Number] = Task.FromResult(ready with { Voice = Task.FromResult<AudioClip?>(clip) });
            }
        }
    }

    private static ImmutableList<LineView> Trim(ImmutableList<LineView> lines) => lines.Count > MostLines ? lines.RemoveRange(0, lines.Count - MostLines) : lines;

    /// <summary>How long a line takes to say, before its voice is there to measure.</summary>
    private static double Estimate(string words) => Math.Max(2, Lines.WordCount(words) / 2.7);

    /// <summary>Stops a programme that is on the air, or the sample. Only the host of the session may.</summary>
    private async Task StopAsync()
    {
        lock (_gate)
        {
            if (ReactiveScope.UserId != _owner || Now != Stage.OnAir)
            {
                return;
            }

            End(null);
        }
    }

    /// <summary>Plays the sample again, or the host's own programme from its start.</summary>
    private async Task PlayAsync(bool isSample)
    {
        var userId = ReactiveScope.UserId;
        Kept? kept;

        lock (_gate)
        {
            if (userId != _owner || Now is not (Stage.Ready or Stage.Ended or Stage.OnAir or Stage.Idle))
            {
                return;
            }

            if (isSample)
            {
                PutSample();
                return;
            }

            // One start at a time, and none while the host's own programme is on: a second press must not count a second programme
            if (_kept == null || _isStarting || Now == Stage.OnAir && !_isSample)
            {
                return;
            }

            kept = _kept;
            _isStarting = true;
        }

        try
        {
            // Every time a programme goes on the air, its turns are written and voiced anew, so it counts
            if (await WhyNotAsync(userId, Costly.Programme) is { } reason)
            {
                throw new UserException(reason);
            }

            lock (_gate)
            {
                if (userId == _owner && ReferenceEquals(kept, _kept) && Now is Stage.Ready or Stage.Ended or Stage.OnAir or Stage.Idle)
                {
                    Put(new Programme(kept.Order), kept.Source, kept.Order, isSample: false, kept.Minutes, kept.Tone, userId, Stage.OnAir);
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _isStarting = false;
            }
        }
    }

    /// <summary>Puts the host's own programme back in the studio, where it waits for "Go on air". It costs nothing.</summary>
    private async Task LoadOwnAsync()
    {
        lock (_gate)
        {
            if (ReactiveScope.UserId == _owner && _kept is { } kept && Now is Stage.Ended or Stage.OnAir or Stage.Idle && _show.Value.HasOwn)
            {
                PutKept(kept);
            }
        }
    }
}

// Runs a lesson: the teacher talks and draws, waits for the learner, and goes on. Anyone can stop it at any moment.
public partial class ChalkApp
{
    private static readonly TimeSpan UntilHint = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan Breath = TimeSpan.FromMilliseconds(350);

    /// <summary>A step that is ready to be taught, with its voices on their way.</summary>
    /// <param name="Scene">The drawing with the numbers it has when the step begins.</param>
    /// <param name="Before">The parts that are on the board when it begins.</param>
    /// <param name="IsNew">Whether the board is wiped first.</param>
    private sealed record Prepared(Step Step, Scene Scene, IReadOnlySet<string> Before, bool IsNew, Script Script, Task<Voice> Say, Task<Voice>? Hint, Task<Voice>? Praise)
    {
        /// <summary>The drawing as the next step finds it.</summary>
        public Scene After => Steps.After(Step, Scene, Script);

        public string Words => $"{Script.Text} {Step.Ask}".Trim();
    }

    /// <summary>What the teacher says at this moment.</summary>
    private sealed record Playing(int Run, int Board, AudioPlayback? Sound, int From, long Began, IReadOnlyList<Cue> Cues, IReadOnlyList<string> Words, int[] Times)
    {
        public int Now => From + (Sound is { } sound ? (int)sound.Position.TotalMilliseconds : (int)(Environment.TickCount64 - Began));

        public ChalkPlay Message() => new()
        {
            Run = Run,
            Board = Board,
            Playback = Sound?.Id ?? "",
            From = From,
            Now = Now,
            Cues = [.. Cues.Select(c => new ChalkPlay.ChalkCue { At = c.At, Act = (int)c.Act, Target = c.Target, Value = c.Value, Length = c.Length })],
            Words = [.. Words.Select((w, i) => new ChalkPlay.ChalkWord { At = Times[i], Text = w })],
        };
    }

    /// <summary>A lesson that is being taught. Its steps may still be coming in.</summary>
    private sealed class Course
    {
        private readonly Lock _adding = new();
        private readonly List<Prepared> _steps = [];
        private TaskCompletionSource _more = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Exception? _failure;
        private bool _isWhole;

        public required string Language { get; set; }
        public string Simplified { get; set; } = "";
        public int At { get; set; }

        /// <summary>Where in the step's voice to go on, in milliseconds. At its end when the learner's turn has come.</summary>
        public int Ms { get; set; }

        public Prepared? Last
        {
            get
            {
                lock (_adding)
                {
                    return _steps.LastOrDefault();
                }
            }
        }

        public void Add(Prepared step) => Change(() => _steps.Add(step));

        /// <param name="failure">Why no more steps come, when something went wrong.</param>
        public void Finish(Exception? failure = null) => Change(() => (_isWhole, _failure) = (true, failure));

        /// <returns>The step, as soon as it is there, or null after the last one.</returns>
        public async Task<Prepared?> StepAsync(int at, CancellationToken stop)
        {
            while (true)
            {
                Task more;

                lock (_adding)
                {
                    if (at < _steps.Count)
                    {
                        return _steps[at];
                    }

                    if (_isWhole)
                    {
                        return _failure == null ? null : throw new InvalidOperationException("The lesson could not be written", _failure);
                    }

                    more = _more.Task;
                }

                await more.WaitAsync(stop);
            }
        }

        private void Change(Action change)
        {
            lock (_adding)
            {
                change();
                _more.TrySetResult();
                _more = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }

    private readonly VoiceClock _clock = new();
    private CancellationTokenSource _run = new();
    private Task _running = Task.CompletedTask;
    private Course? _course;
    private Playing? _playing;
    private int _runs;
    private bool _isShown;

    /// <summary>Stops what the teacher does and starts something else.</summary>
    private void Begin(Phase phase, Func<CancellationToken, Task> work)
    {
        lock (_gate)
        {
            _run.Cancel();
            _run = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            _phase.Value = phase;
            _goal.Value = "";
            _problem.Value = null;
            var (before, stop) = (_running, _run.Token);
            _running = Task.Run(async () =>
            {
                await before;

                try
                {
                    await work(stop);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    // Somebody interrupted, and what they asked for comes next
                }
                catch (Exception e)
                {
                    Log.Instance.Error($"The lesson at board {Room} stopped: {e}");
                    _problem.Value = "The teacher lost the thread. Try again.";
                    _phase.Value = _drawing.Value.Scene != null ? Phase.Paused : Phase.Home;
                }
            });
        }
    }

    private void Pause()
    {
        if (_phase.Value is Phase.Teaching or Phase.YourTurn)
        {
            Begin(Phase.Paused, _ => Task.CompletedTask);
        }
    }

    private void GoOn()
    {
        if (_course is { } course && _phase.Value == Phase.Paused)
        {
            Begin(Phase.Teaching, stop => TeachAsync(course, stop));
        }
    }

    /// <summary>The learner gives up on a goal, and the teacher's hand does it.</summary>
    private void ShowMe()
    {
        _isShown = true;
        _waiting?.Reached.TrySetResult();
    }

    private void Again()
    {
        if (_course is { } course)
        {
            (course.At, course.Ms) = (0, 0);
            Begin(Phase.Teaching, stop => TeachAsync(course, stop));
        }
    }

    private void GoHome()
    {
        Begin(Phase.Home, _ => Task.CompletedTask);
        _course = null;
        _title.Value = "";
        _note.Value = "";
        _lessonId.Value = null;
        _drawing.Value = new Drawing(_drawing.Value.Number + 1, null, new HashSet<string>());
    }

    /// <summary>Teaches from where the course is to its end, waiting for steps that are still being written.</summary>
    private async Task TeachAsync(Course course, CancellationToken stop)
    {
        await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(20), "teaching a lesson");
        _note.Value = "";

        while (true)
        {
            var coming = course.StepAsync(course.At, stop);

            if (!coming.IsCompleted)
            {
                _phase.Value = Phase.Thinking;
            }

            if (await coming is not { } step)
            {
                _note.Value = course.Simplified;
                _phase.Value = Phase.Done;
                return;
            }

            await TeachStepAsync(course, step, stop);
            (course.At, course.Ms) = (course.At + 1, 0);
            await Task.Delay(Breath, stop);
        }
    }

    private async Task TeachStepAsync(Course course, Prepared step, CancellationToken stop)
    {
        if (!step.Say.IsCompleted)
        {
            _phase.Value = Phase.Thinking;
        }

        var voice = await step.Say.WaitAsync(stop);
        _phase.Value = Phase.Teaching;
        var cues = Timing.Cues(step.Script, voice.Times, voice.Length);
        Restore(step, cues, course.Ms);

        if (course.Ms < voice.Length)
        {
            await PlayAsync(voice, step.Words, cues, course.Ms, stop, onStop: ms => course.Ms = Timing.SentenceStart(Script.WordsOf(step.Words), voice.Times, ms));
            course.Ms = voice.Length;
        }

        if (step.Step.HasGoal)
        {
            await WaitForGoalAsync(step, stop);
        }
    }

    /// <summary>Makes the board what it is at a moment of a step, whatever has been on it meanwhile.</summary>
    private void Restore(Prepared step, IReadOnlyList<Cue> cues, int ms)
    {
        var done = cues.Where(c => c.At + c.Length <= ms).ToList();
        var shown = step.Before.Union(done.Where(c => c.Act == Act.Draw).Select(c => c.Target));

        if (ms == 0 && !step.IsNew && _drawing.Value.Scene is { } there && there.Block == step.Scene.Block && there.Title == step.Scene.Title)
        {
            Show(shown);
            var moved = step.Scene.Start.Where(n => Numbers().GetValueOrDefault(n.Key) != n.Value).ToList();

            // The learner has moved the drawing, and the words that come now are about these numbers
            if (moved.Count > 0)
            {
                lock (_gate)
                {
                    foreach (var (name, value) in moved)
                    {
                        _numbers[name] = value;
                    }
                }

                TellNumbersAsync(app.Clients.Ids.ToList()).ObserveInBackground();
            }

            return;
        }

        var numbers = step.Scene.Start;

        foreach (var cue in done.Where(c => c.Act == Act.Turn))
        {
            numbers[cue.Target] = cue.Value;
        }

        Put(step.Scene.From(numbers), shown);
    }

    /// <summary>Plays a voice, and tells the browsers what the hand does meanwhile.</summary>
    /// <param name="onStop">Gets the moment of the voice at which somebody stopped it.</param>
    private async Task PlayAsync(Voice voice, string words, IReadOnlyList<Cue> cues, int from, CancellationToken stop, Action<int>? onStop = null)
    {
        stop.ThrowIfCancellationRequested();
        AudioPlayback? sound = null;

        if (voice.Clip is { } clip)
        {
            var skipped = (int)((long)from * clip.SampleRate / 1000) * clip.ChannelCount;
            sound = Audio.Play(Listeners(), clip.Samples.Span[Math.Min(skipped, clip.Samples.Length)..], clip.SampleRate, clip.ChannelCount, new PlayOptions { Slot = "speech", Mode = AudioMixMode.Replace, Analyzers = [_clock] });
            await sound.Started;
        }

        var began = Environment.TickCount64 - from;
        var playing = _playing = new Playing(Interlocked.Increment(ref _runs), _drawing.Value.Number, sound, from, began, cues, Script.WordsOf(words), voice.Times);

        try
        {
            await app.SendMessageAsync(playing.Message(), app.Clients.Ids.ToList());

            if (sound != null)
            {
                await sound.Completion.WaitAsync(stop);
            }

            // Without a voice, or with nobody who hears it, the words still take their time
            var left = voice.Length - (Environment.TickCount64 - began);

            if (left > 0)
            {
                await Task.Delay((int)left, stop);
            }

            Finish(cues, began);
            Show(cues.Where(c => c.Act == Act.Draw).Select(c => c.Target));
        }
        catch (OperationCanceledException)
        {
            onStop?.Invoke(playing.Now);
            sound?.Stop();
            Finish(cues.Where(c => c.At + c.Length <= playing.Now), began);
            Show(cues.Where(c => c.Act == Act.Draw && c.At <= playing.Now).Select(c => c.Target));
            await app.SendMessageAsync(new ChalkStop { Run = playing.Run }, app.Clients.Ids.ToList());
            throw;
        }
        finally
        {
            _playing = null;
        }
    }

    private async Task WaitForGoalAsync(Prepared step, CancellationToken stop)
    {
        var goal = Goal.Of(step.Step.Goal, step.Scene.From(step.Script.End));
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            Show(step.Scene.Parts);
            await TellNumbersAsync(app.Clients.Ids.ToList());
            _isShown = false;
            _waiting = (goal, step.Scene, reached);
            _goal.Value = step.Step.Ask;
            _phase.Value = Phase.YourTurn;

            // Somebody may have done it while the teacher was still talking
            CheckGoal(isSettled: true);

            if (await Task.WhenAny(reached.Task, Task.Delay(UntilHint, stop)) != reached.Task)
            {
                stop.ThrowIfCancellationRequested();

                if (step.Hint != null)
                {
                    var hint = await step.Hint.WaitAsync(stop);
                    using var either = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    var hinting = PlayAsync(hint, step.Step.Hint, [], 0, either.Token);
                    await Task.WhenAny(hinting, reached.Task);
                    await either.CancelAsync();
                    await hinting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }

                await reached.Task.WaitAsync(stop);
            }
        }
        finally
        {
            _waiting = null;
        }

        _goal.Value = "";
        _phase.Value = Phase.Teaching;
        var numbers = Numbers();
        Cue[] shown = _isShown ? [.. goal.Solution.Where(n => numbers[n.Key] != n.Value).Select((n, i) => new Cue(200 + (i * 1500), Act.Turn, n.Key, n.Value, 1400))] : [];

        if (!_isShown)
        {
            _cheers.Value++;
        }

        if (step.Praise != null)
        {
            await PlayAsync(await step.Praise.WaitAsync(stop), step.Step.Praise, shown, 0, stop);
        }
    }

    /// <summary>Makes a step ready after the ones before it and starts on its voices.</summary>
    /// <param name="place">Where its voices are kept, or null when they aren't, or not yet.</param>
    /// <param name="name">What its voices are called there.</param>
    private Prepared Prepare(Step step, Prepared? before, string language, Place? place = null, string name = "")
    {
        var isNew = step.Board.Length > 0;
        Scene scene;

        if (isNew)
        {
            scene = Scene.Read(step.Board);
        }
        else
        {
            scene = before!.After;
        }

        IReadOnlySet<string> shown = isNew ? new HashSet<string>() : before!.Step.HasGoal ? before.Scene.Parts.ToHashSet() : before.Script.Shown;
        var script = Script.Read(step.Say, scene, scene.Start, shown);
        return new Prepared(step, scene, shown, isNew, script,
            VoiceAsync($"{script.Text} {step.Ask}".Trim(), language, place, $"{name}-say"),
            step.Hint.Length > 0 ? VoiceAsync(step.Hint, language, place, $"{name}-hint") : null,
            step.Praise.Length > 0 ? VoiceAsync(step.Praise, language, place, $"{name}-praise") : null);
    }

    /// <summary>Keeps the voices of a step that has been checked, in the place where <see cref="Prepare(Lesson)"/> looks for them.</summary>
    private async Task KeepVoicesAsync(Prepared step, Place place, string name)
    {
        await KeepVoiceAsync(await step.Say, place, $"{name}-say");

        if (step.Hint != null)
        {
            await KeepVoiceAsync(await step.Hint, place, $"{name}-hint");
        }

        if (step.Praise != null)
        {
            await KeepVoiceAsync(await step.Praise, place, $"{name}-praise");
        }
    }

    /// <summary>A kept lesson, ready to be taught from its start.</summary>
    private List<Prepared> Prepare(Lesson lesson)
    {
        var steps = new List<Prepared>();
        var place = new Place(lesson.Folder, _library.Now);

        for (var i = 0; i < lesson.Steps.Count; i++)
        {
            steps.Add(Prepare(lesson.Steps[i], steps.LastOrDefault(), lesson.Language, place, $"{i}"));
        }

        return steps;
    }

    private Course Open(Lesson lesson, IEnumerable<Prepared> steps, string simplified)
    {
        var course = new Course { Language = lesson.Language, Simplified = simplified };

        foreach (var step in steps)
        {
            course.Add(step);
        }

        course.Finish();
        (_course, _title.Value, _lessonId.Value, _note.Value) = (course, lesson.Title, lesson.Id, "");
        return course;
    }

    private void Teach(Lesson lesson)
    {
        var course = Open(lesson, Prepare(lesson), lesson.Simplified);
        Begin(Phase.Teaching, stop => TeachAsync(course, stop));
    }

    /// <summary>Some days later: the last goal of the lesson, with the drawing as it was then.</summary>
    private void Remind(Lesson lesson, string userId)
    {
        if (lesson.ToRemember is not { } at)
        {
            Teach(lesson);
            return;
        }

        var asked = Prepare(lesson)[at];
        var scene = asked.Scene.From(asked.Script.End);
        var parts = scene.Parts.ToHashSet();
        var course = Open(lesson, [asked with
        {
            Scene = scene,
            Before = parts,
            IsNew = true,
            Script = new Script(lesson.Later, [], scene.Start, parts),
            Say = VoiceAsync($"{lesson.Later} {asked.Step.Ask}".Trim(), lesson.Language, new Place(lesson.Folder, _library.Now), "later"),
        }], "");
        Begin(Phase.Teaching, async stop =>
        {
            await TeachAsync(course, stop);
            await RememberedAsync(lesson.Id, userId);
        });
    }
}

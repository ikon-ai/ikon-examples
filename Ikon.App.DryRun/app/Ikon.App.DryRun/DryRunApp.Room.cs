public enum Stage
{
    /// <summary>Nobody rehearses: the recorded sample plays.</summary>
    Sample,

    Live,

    /// <summary>The rehearsal is over, its facts are counted, and the comments are being written.</summary>
    Wrapping,

    Debrief,
}

/// <summary>One line of the transcript as a page shows it.</summary>
/// <param name="Note">What the rules made of it, in a few words, or nothing.</param>
/// <param name="Text">What was said. For a line that was cut short, the part that had been said by then.</param>
/// <param name="CanRetry">The person can go back to just before this line and say it differently.</param>
/// <param name="Unheard">For a line that was cut short: the rest of it, which was never said.</param>
public sealed record LineView(int Index, bool IsYou, string Text, bool IsCutShort, bool IsOwn, string Note, bool CanRetry, int StartMs, int EndMs, string Unheard = "");

/// <summary>
/// What every page of the person shows of their room. Of the other side's mind it has only what the table shows anyway: its number, the person's offer and the facts it has told.
/// Its patience, its trust and its limit are not in it while a rehearsal runs.
/// </summary>
/// <param name="Number">Changes whenever another rehearsal, or the sample, takes the room.</param>
/// <param name="ClockMs">Where the rehearsal's clock stood when this was written.</param>
/// <param name="ClockAt">When that was, in milliseconds of Unix time, or 0 while the clock stands still.</param>
/// <param name="ReplyMs">How long the other side took to start its last answer after the person's last word.</param>
public sealed record RoomView(
    Stage Stage, int Number, string Scene, bool IsSpeaking, bool IsListening, bool IsThinking, IReadOnlyList<LineView> Lines, decimal Position, decimal? Offer, IReadOnlyList<string> Revealed,
    int TalkShare, int Pace, int Questions, int ClockMs, long ClockAt, Outcome Outcome, decimal? Terms, string? Notice, DebriefView? Debrief, bool IsHeard, int ReplyMs, int Beat)
{
    public static readonly RoomView Empty = new(Stage.Sample, 0, Sample.Scene.Key, false, false, false, [], Sample.Scene.Opening, null, [], 50, 0, 0, 0, 0, Outcome.Open, null, null, null, false, 0, 0);
}

/// <summary>What was measured in one rehearsal, for the log and for the debrief.</summary>
public sealed class Measured
{
    public int Proposed { get; set; }

    public int Refused { get; set; }

    // Of the refused: moves that the state did not allow, and lines whose words said more than their move
    public int MovesRefused { get; set; }

    public int LinesRefused { get; set; }

    // Lines that were written again and then passed, and turns in which a ready line was said in place of the model's words
    public int Rewritten { get; set; }

    public int Own { get; set; }

    public int Stretches { get; set; }

    public List<int> ReplyMs { get; } = [];

    // Where the time of an answer goes: the recognizer, the model, and the voice
    public List<int> HearMs { get; } = [];

    public List<int> ThinkMs { get; } = [];

    public List<int> VoiceMs { get; } = [];

    public static int Mean(List<int> times) => times.Count == 0 ? 0 : (int)times.Average();
}

/// <summary>A rehearsal: one scene, the person at the open microphone or the keyboard, and the other side answering in its voice.</summary>
public partial class DryRunApp
{
    private const int LongestTyped = 400;
    private static readonly TimeSpan SampleRest = TimeSpan.FromSeconds(6);

    // Everything below is read and written with the gate held
    private readonly Lock _gate = new();

    // Every page of the person draws from it, and no client can ask for it by name: it holds the transcript
    [ServerOnly]
    private readonly Reactive<RoomView> _room = new(RoomView.Empty);
    private int _number;
    private Scene _scene = Sample.Scene;
    private Take _take = Take.Begin(Sample.Scene, 1);
    // Who the person is, and on a second line what they want
    private string _intro = "";
    private readonly Stopwatch _clock = new();
    private int _clockBase;
    private CancellationTokenSource? _run;
    private CancellationTokenSource? _reply;
    private Measured _measured = new();
    private DateTimeOffset _since;
    private bool _isStarting;

    // The saved rehearsal that this one began from, when it began at a moment of an earlier one, and how many lines it had then
    private string? _from;
    private int _fromLines;

    // The rehearsal is ending: what is still being written down is waited for, and nothing new is answered
    private bool _isEnding;

    // Stretches of speech that have ended and are being written down
    private int _writing;

    // How often the other side has spoken in this rehearsal. One that began at a moment of an earlier one starts with the turns of the lines it took over,
    // and a moment tried again while it runs keeps every turn that was used
    private int _turns;

    // When the other side last stopped speaking, for the echo that follows its voice
    private long _quietAt;

    // Stretches of speech that are open or being written down. The other side does not start to speak while there is one
    private int _open;

    // After the other side has broken into a speech, the microphone is not heard until it has said its line
    private bool _isDeaf;

    // When the person's last word was heard, for measuring how long the answer takes
    private long _heardAt;

    private Stage Now => _room.Value.Stage;

    private int ClockMs => _clockBase + (int)_clock.ElapsedMilliseconds;

    private static long Unix => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>Writes the room as the pages see it, from the rehearsal as it stands. Call it with the gate held.</summary>
    private void Draw(Func<RoomView, RoomView>? change = null)
    {
        var (take, scene) = (_take, _scene);
        var isLive = Now == Stage.Live;

        var view = _room.Value with
        {
            Number = _number,
            Scene = scene.Key,
            Lines = LinesOf(scene, take, canRetry: isLive, "you"),
            Position = take.Mind.Position,
            Offer = take.Mind.Offer,
            Revealed = take.Mind.Revealed,
            TalkShare = Debrief.TalkShare(take.Lines),
            Pace = Debrief.Pace(take.Lines, least: 2),
            Questions = take.Lines.Where(l => l.Who == Who.You).Sum(l => Asked(l.Text)),
            ClockMs = ClockMs,
            ClockAt = _clock.IsRunning ? Unix : 0,
            Outcome = take.Mind.Outcome,
            Terms = take.Mind.Terms,
            IsSpeaking = _speech != null || _isDeaf,
            IsListening = _open > 0,
            IsThinking = _reply != null && _speech == null,
        };

        _room.Value = change == null ? view : change(view);
    }

    private static int Asked(string text)
    {
        var (open, closed) = Words.Questions(text);
        return open + closed;
    }

    /// <param name="me">What the person who rehearsed is called in the notes: "you" for the owner, "they" for a reader of a link, a name in the sample.</param>
    private static List<LineView> LinesOf(Scene scene, Take take, bool canRetry, string me)
    {
        var turns = take.Turns.ToHashSet();
        return [.. take.Lines.Select((line, i) => new LineView(i, line.Who == Who.You, line.Heard, line.IsCutShort, line.IsOwn, Notes.Of(scene, line, me), canRetry && turns.Contains(i), line.StartMs, line.EndMs, line.Unheard))];
    }

    /// <summary>Stops whatever the other side is saying, and notes on the record that it was cut short. Call it with the gate held.</summary>
    /// <returns>Whether it was speaking.</returns>
    private bool Interrupt()
    {
        if (_speech is not { } speech)
        {
            return false;
        }

        // The sound stops here and not when the cancelled line notices: by then the next line may already be playing
        speech.Cancel();
        _speech = null;
        Hush();
        _take = _take.CutThemShort(ClockMs);
        return true;
    }

    /// <summary>Starts a rehearsal of a scene.</summary>
    /// <param name="who">Who the person is, in their own words, or nothing for the scene's own.</param>
    /// <param name="want">What they want, likewise.</param>
    private async Task StartAsync(string sceneKey, string who, string want)
    {
        var userId = ReactiveScope.UserId;
        var scene = Scenes.Of(sceneKey) ?? throw new UserException("Pick a scene first.");
        var ready = $"{scene.You}\n{scene.Goal}";
        var intro = $"{(Lines.Bare(who) is { Length: > 0 } me ? me : scene.You)}\n{(Lines.Bare(want) is { Length: > 0 } wish ? wish : scene.Goal)}";
        int room;

        if (Lines.WhyNotIntro(intro) is { } why)
        {
            throw new UserException(why);
        }

        lock (_gate)
        {
            if (Now is Stage.Live or Stage.Wrapping)
            {
                throw new UserException("A rehearsal is going on. End it first.");
            }

            if (_isStarting)
            {
                return;
            }

            _isStarting = true;
            room = _number;
        }

        try
        {
            // The person's own words go to a model, so a safety check reads them first. The scene's ready text needs none
            if (intro != ready)
            {
                if (await WhyNotAsync(userId, Costly.Check) is { } limit)
                {
                    throw new UserException(limit);
                }

                switch (await CheckAsync(intro))
                {
                    case Checked.Refused:
                        throw new UserException("Describe yourself and what you want in other words, please.");
                    case Checked.NotChecked:
                        throw new UserException("Dry Run isn't ready right now. Try again in a moment.");
                }
            }

            if (await WhyNotAsync(userId, Costly.Rehearsal) is { } reason)
            {
                throw new UserException(reason);
            }

            int number;

            lock (_gate)
            {
                // The room has changed while the checks ran: the person deleted their data, or another page started something. What was typed before that starts nothing
                if (_number != room || Now is Stage.Live or Stage.Wrapping)
                {
                    return;
                }

                number = PutOn(scene, Take.Begin(scene, RandomNumberGenerator.GetInt32(3)), intro, 0, 0, null);
            }

            Log.Instance.Info($"User {userId} began a rehearsal of the scene {scene.Key}");
            WatchAsync(number).ObserveInBackground();
            OpenAsync(number).ObserveInBackground();
        }
        finally
        {
            lock (_gate)
            {
                _isStarting = false;
            }
        }
    }

    /// <summary>Puts a rehearsal in the room and starts its clock. Call it with the gate held.</summary>
    /// <param name="turns">How often the other side has spoken in it already.</param>
    /// <param name="from">The saved rehearsal it began from, when it began at a moment of an earlier one.</param>
    /// <returns>The number of the rehearsal that is now in the room.</returns>
    private int PutOn(Scene scene, Take take, string intro, int clockMs, int turns, string? from)
    {
        Interrupt();
        Hush();
        _run?.Cancel();
        _run = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        _reply = null;
        _number++;
        (_scene, _take, _intro, _turns, _from, _fromLines) = (scene, take, intro, turns, from, take.Lines.Count);
        (_open, _isDeaf, _heardAt, _isEnding, _writing, _quietAt) = (0, false, 0, false, 0, 0);
        _voiced = null;
        _measured = new Measured();
        _since = DateTimeOffset.UtcNow;
        _clockBase = clockMs;
        _clock.Restart();
        _room.Value = RoomView.Empty with { Stage = Stage.Live };
        Draw();

        // The lines of the app's own are made ready now, so the other side can break in, or end, without a wait
        foreach (var line in scene.Holds.Append(scene.CutIn).Append(scene.Walk).Append(scene.Deal).Append(TimeUp))
        {
            ClipAsync(scene.VoiceId, scene.Pace, line).ObserveInBackground();
        }

        return _number;
    }

    /// <summary>Where the clock of a rehearsal stands when it begins at a moment of an earlier one: at that moment, and with a minute left at the least.</summary>
    private static int ClockAt(int momentMs) => Math.Min(momentMs, (int)(DailyLimit.LongestRehearsal - TimeSpan.FromMinutes(1)).TotalMilliseconds);

    private async Task OpenAsync(int number)
    {
        Scene scene;
        CancellationToken stop;

        lock (_gate)
        {
            if (_number != number || _run == null)
            {
                return;
            }

            (scene, stop) = (_scene, _run.Token);
        }

        try
        {
            await TheySayOwnAsync(number, scene, scene.Opener, null, stop, isAnswer: false);
        }
        catch (OperationCanceledException)
        {
            // The rehearsal ended before its first line
        }
    }

    private const string TimeUp = "I'm out of time. Let's pick this up another day.";

    // The line that broke into a speech, while it plays. Read and written with the gate held
    private Task _breakIn = Task.CompletedTask;

    /// <summary>
    /// The other side breaks into a long speech: its line plays at once, from its file, and goes on the record. The microphone is not heard until it has been said.
    /// What the person had been saying is written down afterwards and put before it (<see cref="Take.BrokenInto"/>). Call it with the gate held.
    /// </summary>
    private void BreakIn()
    {
        if (_run == null)
        {
            return;
        }

        var scene = _scene;
        var voice = ClipAsync(scene.VoiceId, scene.Pace, scene.CutIn);

        // The file was made ready when the rehearsal began. Without it the line is shown for as long as it takes to read
        var clip = voice.IsCompletedSuccessfully ? voice.Result : null;
        var length = clip != null ? LengthOf(clip) : ReadingTime(scene.CutIn);
        var startMs = ClockMs;
        _isDeaf = true;
        _reply?.Cancel();

        // The line itself is what counts towards the two times it may break in, whether or not the speech it broke into turns out to have words
        _take = _take.TheySay(scene, new Said(Who.Them, startMs, startMs + (int)length.TotalMilliseconds, scene.CutIn, IsOwn: true, BrokeIn: true), new Move(MoveKind.Hold));
        _turns++;
        _breakIn = Play(clip, scene.CutIn, Ears(), _run.Token);
        Draw(v => v with { Notice = null, Beat = v.Beat + 1 });
    }

    /// <summary>When the line that broke in has been said, the microphone is heard again. A speech that used up the other side's patience ends the rehearsal.</summary>
    private async Task AfterBreakInAsync(int number)
    {
        Task playing;

        lock (_gate)
        {
            playing = _breakIn;
        }

        try
        {
            await playing;
        }
        catch (OperationCanceledException)
        {
            // The rehearsal ended while the line played
            return;
        }

        bool isOver;

        lock (_gate)
        {
            if (_number != number || Now != Stage.Live)
            {
                return;
            }

            _isDeaf = false;
            _quietAt = Stopwatch.GetTimestamp();
            isOver = _take.Mind.IsOver;
            Draw();
        }

        if (isOver)
        {
            await AnswerAsync(number, null);
        }
    }

    /// <summary>Ends a rehearsal when its time is up.</summary>
    private async Task WatchAsync(int number)
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), app.StoppingToken);

            lock (_gate)
            {
                if (_number != number || Now != Stage.Live)
                {
                    return;
                }

                if (ClockMs < DailyLimit.LongestRehearsal.TotalMilliseconds)
                {
                    continue;
                }
            }

            await EndAsync(number, "Six minutes are up, so the rehearsal ended here.");

            lock (_gate)
            {
                // The end was put off while the rehearsal was being saved for a moment to be tried again, and that did not happen
                if (_number != number || Now != Stage.Live)
                {
                    return;
                }
            }
        }
    }

    /// <summary>The person typed a line in place of saying it.</summary>
    private async Task TypeAsync(string text)
    {
        var words = Lines.Bare(text);

        if (words.Length == 0 || !words.Any(char.IsLetterOrDigit))
        {
            return;
        }

        if (words.Length > LongestTyped)
        {
            throw new UserException("That line is too long for one turn. Shorten it.");
        }

        int number;
        var paid = Pay(ReactiveScope.UserId);

        lock (_gate)
        {
            if (Now != Stage.Live || _isEnding)
            {
                throw new UserException("Start a rehearsal first.");
            }

            if (_isDeaf)
            {
                throw new UserException($"{_scene.Name.Split(' ')[0]} is speaking. Wait a moment.");
            }

            number = _number;
            var cutThemOff = Interrupt();
            _reply?.Cancel();
            var now = ClockMs;
            _take = _take.Reopened();
            _take = IsJoinable ? _take.YouGoOn(_scene, words, now, now, isTyped: true) : _take.YouSay(_scene, new Said(Who.You, now, now, words, IsTyped: true), cutThemOff);
            _heardAt = Stopwatch.GetTimestamp();
            Draw(v => v with { Notice = null });
        }

        _say.Value = "";
        AnswerAsync(number, paid).ObserveInBackground();
    }

    /// <summary>
    /// The person's last line has not been answered, so what they say next belongs to it, also when that line seemed to end the conversation: "okay, deal" and then "if you pay the shipping"
    /// is one sentence with a pause in it. Read it with the gate held.
    /// </summary>
    private bool IsJoinable => _take.Lines.Count > 0 && _take.Lines[^1].Who == Who.You && !_take.Lines[^1].IsCutShort;

    /// <summary>The other side answers what the person said last: by its move and words when a model's proposal passes the rules, or by a line of the app's own.</summary>
    /// <param name="paid">The day's counts for this answer, when they were asked for ahead of it.</param>
    private async Task AnswerAsync(int number, Paid? paid)
    {
        CancellationTokenSource reply;
        Take take;
        Scene scene;
        string intro;
        var userId = UserId;

        lock (_gate)
        {
            // There is something to answer when the person spoke last, or when what they said ended the conversation under a line that broke into it
            if (_number != number || Now != Stage.Live || _isEnding || _run == null || _open > 0 || _take.Lines.Count == 0 || _take.Lines[^1].Who != Who.You && !_take.Mind.IsOver)
            {
                return;
            }

            _reply?.Cancel();
            reply = _reply = CancellationTokenSource.CreateLinkedTokenSource(_run.Token);
            (take, scene, intro) = (_take, _scene, _intro);
            Draw();
        }

        try
        {
            var stop = reply.Token;
            if (take.Mind.IsOver)
            {
                var last = take.Mind.Outcome == Outcome.Deal ? scene.Deal : scene.Walk;

                if (await TheySayOwnAsync(number, scene, last, null, stop))
                {
                    await EndAsync(number, null);
                }

                return;
            }

            bool isSpent;

            lock (_gate)
            {
                isSpent = _turns >= DailyLimit.MostTurns;
            }

            if (isSpent)
            {
                await TheySayOwnAsync(number, scene, TimeUp, null, stop);
                await EndAsync(number, "This rehearsal has had all its turns, so it ended here.");
                return;
            }

            var clock = Stopwatch.StartNew();
            var (move, words, isOwn, unwritten) = await ProposeAsync(userId, scene, take, intro, paid?.Thought, stop);
            var thought = (int)clock.ElapsedMilliseconds;

            // The first sentence is voiced by itself, so it can be heard while the rest is still being made
            IReadOnlyList<string> parts = isOwn ? [words] : Lines.Parts(words);
            var allowed = isOwn ? Task.FromResult<string?>(null) : paid?.Line ?? WhyNotAsync(userId, Costly.Line);
            var voices = isOwn ? [ClipAsync(scene.VoiceId, scene.Pace, words)] : VoiceAsync(scene.VoiceId, scene.Pace, parts, userId, allowed, stop);
            await ClipOrNothingAsync(voices[0], stop);

            // Why the model did not write this line, or why it has no voice. The rehearsal goes on with ready lines or as text, and the person is told why
            var reason = unwritten ?? await allowed;

            lock (_gate)
            {
                _measured.ThinkMs.Add(thought);
                _measured.VoiceMs.Add((int)clock.ElapsedMilliseconds - thought);
            }

            await TheySayAsync(number, words, move, isOwn, parts, voices, stop);

            if (reason != null)
            {
                ShowIf(number, v => v.Stage == Stage.Live ? v with { Notice = reason } : v);
            }

            bool isOver;

            lock (_gate)
            {
                isOver = _number == number && Now == Stage.Live && _take.Mind.IsOver;
            }

            if (isOver)
            {
                await EndAsync(number, null);
            }
        }
        catch (OperationCanceledException)
        {
            // The person went on speaking, or the rehearsal ended: this answer is dropped, and what they say next gets one
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The other side had no answer in the rehearsal of user {userId}: {e.GetType().Name}");
            ShowIf(number, v => v with { Notice = "The other side's answer didn't come through. Say your line again." });
        }
        finally
        {
            lock (_gate)
            {
                if (_reply == reply)
                {
                    _reply = null;
                }

                // Whatever happened, the microphone is heard again
                if (_number == number)
                {
                    _isDeaf = false;
                    Draw();
                }
            }

            reply.Dispose();
        }
    }

    /// <summary>
    /// Asks a model for the other side's move and words and holds the proposal to the rules. A proposal that fails is written once more with the reason.
    /// When the words fail again, the move stands if the state allows it, and the scene's ready line for that move is said in place of the model's words.
    /// </summary>
    /// <returns>
    /// A move the state allows with words that fit it. Without a model's move that passes, what the state alone says (<see cref="Counterpart.Fallback"/>).
    /// Unwritten is why no model was asked, when the day's count refused it, and null otherwise.
    /// </returns>
    /// <param name="counted">The day's count for the first attempt, when it was asked for ahead. A second attempt is counted when it is made.</param>
    private async Task<(Move Move, string Words, bool IsOwn, string? Unwritten)> ProposeAsync(string userId, Scene scene, Take take, string intro, Task<string?>? counted, CancellationToken stop)
    {
        // Whether the person took the number is asked by code, in words of its own
        if (take.Mind.Unsure)
        {
            var ask = new Move(MoveKind.Confirm);
            return (ask, Lines.Own(scene, take.Mind, ask), true, null);
        }

        string? again = null;
        string? unwritten = null;
        Move? allowed = null;

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            if (await (attempt == 1 && counted != null ? counted : WhyNotAsync(userId, Costly.Thought)) is { } spent)
            {
                unwritten = spent;
                break;
            }

            var form = await ThinkAsync<TurnForm>(userId, Script.Role(scene), Script.Turn(scene, take.Mind, take.Lines, intro, again), stop, counted: Task.FromResult<string?>(null));

            if (form == null)
            {
                unwritten = "The AI that writes the other side's words didn't answer, so the other side said a ready line.";
                break;
            }

            var move = Script.MoveOf(form);
            var words = (form.Say ?? "").Trim();
            var whyMove = move == null ? Why.NoSuchMove : move.Kind == MoveKind.Confirm ? Why.NothingToCheck : Counterpart.WhyNot(scene, take.Mind, move);
            var why = whyMove ?? Lines.WhyNotSay(scene, take.Mind, Counterpart.Make(scene, take.Mind, move!), move!, words);

            lock (_gate)
            {
                _measured.Proposed++;
                _measured.Refused += why == null ? 0 : 1;
                _measured.MovesRefused += whyMove == null ? 0 : 1;
                _measured.LinesRefused += whyMove == null && why != null ? 1 : 0;
                _measured.Rewritten += why == null && attempt == 2 ? 1 : 0;
            }

            if (why == null)
            {
                return (move!, words, false, null);
            }

            if (whyMove == null)
            {
                allowed = move;
            }

            // The reason names a rule and may hold a number that the model wrote. It never holds what a person said
            Log.Instance.Debug($"The rules refused a proposed {move?.Kind.ToString() ?? "move"} in the rehearsal of user {userId}: {why}");
            again = why;
        }

        lock (_gate)
        {
            _measured.Own++;
        }

        // The model's move stands when only its words failed, and the scene's ready line for that move is said. Without such a move, the other side does what the state alone says
        var made = allowed != null && Lines.WhyNotSay(scene, take.Mind, Counterpart.Make(scene, take.Mind, allowed), allowed, Lines.Own(scene, take.Mind, allowed)) == null ? allowed : Counterpart.Fallback(scene, take.Mind);
        return (made, Lines.Own(scene, take.Mind, made), true, unwritten);
    }

    /// <summary>
    /// "Try again" on a line of a rehearsal that is going on. Nothing is lost by it: the rehearsal as it stands is saved first, without comments, and a new one begins
    /// at the moment before that line, with the other side's mind as it was then. The turns already used stay used.
    /// </summary>
    /// <param name="number">The rehearsal the press was made in, and when its line began: a press that comes late, after the room has moved on, does nothing.</param>
    private async Task RetryAsync(int number, int line, int startMs)
    {
        var userId = ReactiveScope.UserId;
        Take take;
        Scene scene;
        string intro;
        Measured measured;
        DateTimeOffset since;
        int turns;
        string? from;

        lock (_gate)
        {
            if (Now != Stage.Live || _number != number || _isEnding || _take.BackTo(line) == null || _take.MsAt(line) != startMs)
            {
                throw new UserException("That moment can't be tried again.");
            }

            if (_turns >= DailyLimit.MostTurns)
            {
                throw new UserException("This rehearsal has had all its turns. Start a new one.");
            }

            // The other side stops and nothing more is heard while the rehearsal as it stands is saved
            _isEnding = true;
            _speech?.Cancel();
            _speech = null;
            Hush();
            _reply?.Cancel();
            _clock.Stop();
            _take = _take.TheyStopped(ClockMs);
            (take, scene, intro, measured, since, turns, from) = (_take, _scene, _intro, _measured, _since, _turns, _from);
            Draw(v => v with { Notice = "Saving the rehearsal as it stands" });
        }

        var id = NewId();
        var kept = new Kept(scene.Key, intro, take, Debrief.Count(scene, take), [], turns, measured.Proposed, measured.Refused, 0, 0, Measured.Mean(measured.ReplyMs), from);
        string? saved = null;
        var isSaved = false;

        try
        {
            saved = await _keeping.KeepAsync(userId, since, async () => await SaveAsync(id, userId, kept, since) ? id : null).WaitAsync(LongestRead);
            isSaved = true;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Rehearsal {Short(id)} of user {userId} was not saved before a moment was tried again: {e.GetType().Name}");
        }

        lock (_gate)
        {
            if (_number != number || Now != Stage.Live)
            {
                return;
            }

            if (!isSaved)
            {
                // Nothing was changed: the rehearsal goes on where it was
                _isEnding = false;
                _clock.Start();
                Draw(v => v with { Notice = null });
                throw new UserException("The rehearsal couldn't be saved, so it goes on as it was. Try again in a moment.");
            }

            if (saved == null)
            {
                // The person has deleted their data in the meantime, and the room is theirs to start anew
                Clear(null);
                return;
            }

            var next = PutOn(scene, take.BackTo(line)!, intro, ClockAt(take.MsAt(line)), turns, id);
            _room.Value = _room.Value with { Notice = "This is a new rehearsal from that moment. The one you left is saved in your list." };
            WatchAsync(next).ObserveInBackground();
        }

        await LoadListAsync(userId);
    }

    /// <summary>The person ends the rehearsal.</summary>
    private async Task StopAsync()
    {
        int number;

        lock (_gate)
        {
            if (Now != Stage.Live)
            {
                return;
            }

            number = _number;
        }

        await EndAsync(number, null);
    }

    /// <summary>Back to the sample, from a debrief or from nothing. A debrief whose comments are still being written is saved all the same.</summary>
    private async Task LeaveAsync()
    {
        lock (_gate)
        {
            if (Now == Stage.Live)
            {
                return;
            }

            Clear(null);
        }
    }

    /// <summary>Empties the room and puts the sample on. Call it with the gate held.</summary>
    private void Clear(string? notice)
    {
        Interrupt();
        Hush();
        _run?.Cancel();
        _run = null;
        _reply = null;
        _number++;
        (_scene, _take, _intro, _turns, _open, _isDeaf, _from, _fromLines, _isEnding, _writing) = (Sample.Scene, Take.Begin(Sample.Scene, 1), "", 0, 0, false, null, 0, false, 0);
        _voiced = null;
        _clock.Reset();
        _clockBase = 0;
        _room.Value = RoomView.Empty with { Number = _number, Notice = notice };
        PlaySampleAsync(_number, isHeard: false).ObserveInBackground();
    }

    private bool ShowIf(int number, Func<RoomView, RoomView> change)
    {
        lock (_gate)
        {
            if (_number != number)
            {
                return false;
            }

            _room.Value = change(_room.Value);
            return true;
        }
    }

    /// <summary>Plays the recorded sample over and over while nobody rehearses. Without sound unless somebody asked to hear it.</summary>
    private async Task PlaySampleAsync(int number, bool isHeard)
    {
        var stop = app.StoppingToken;

        try
        {
            while (true)
            {
                Task<AudioClip?>[] voices = isHeard ? [.. Sample.Cues.Select(SampleVoice)] : [];

                if (isHeard)
                {
                    try
                    {
                        // All of them before the first, so that no line waits for its voice in the middle
                        await Task.WhenAll(voices).WaitAsync(TimeSpan.FromSeconds(25), stop);
                    }
                    catch (TimeoutException)
                    {
                        // The lines whose voices did not come are shown without sound
                    }
                }

                for (var i = 0; i < Sample.Cues.Count; i++)
                {
                    var cue = Sample.Cues[i];
                    await Task.Delay(cue.GapMs, stop);

                    lock (_gate)
                    {
                        if (_number != number || Now != Stage.Sample)
                        {
                            return;
                        }

                        var take = Sample.Steps[i];
                        _take = take;
                        Draw(v => v with { IsSpeaking = true, ClockMs = take.Lines[^1].StartMs, ClockAt = Unix, IsHeard = isHeard, Beat = v.Beat + 1 });

                        if (isHeard && voices[i].IsCompletedSuccessfully && voices[i].Result is { } clip && Ears() is { Length: > 0 } ears)
                        {
                            Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace, Analyzers = [_lips] });
                        }
                    }

                    await Task.Delay(cue.Ms, stop);

                    lock (_gate)
                    {
                        if (_number != number || Now != Stage.Sample)
                        {
                            return;
                        }

                        Draw(v => v with { IsSpeaking = false, ClockMs = Sample.Steps[i].Lines[^1].EndMs, ClockAt = 0 });
                    }
                }

                await Task.Delay(SampleRest, stop);
                isHeard = false;

                lock (_gate)
                {
                    if (_number != number || Now != Stage.Sample)
                    {
                        return;
                    }

                    _take = Take.Begin(Sample.Scene, 1);
                    Draw(v => v with { IsHeard = false, ClockMs = 0, ClockAt = 0 });
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The app is stopping
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The sample stopped in the room of user {UserId}: {e.GetType().Name}");
        }
    }

    /// <summary>Starts the sample again from its first line, with its voices.</summary>
    private async Task HearSampleAsync()
    {
        lock (_gate)
        {
            if (Now != Stage.Sample)
            {
                return;
            }

            _isMuted.Value = false;
            Hush();
            _number++;
            _take = Take.Begin(Sample.Scene, 1);
            _room.Value = RoomView.Empty with { Number = _number, IsHeard = true };
            PlaySampleAsync(_number, isHeard: true).ObserveInBackground();
        }
    }
}

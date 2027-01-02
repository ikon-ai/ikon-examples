/// <summary>
/// One decision from the moment it is put to the table until its memo. The order, the clock, the tally and the end are <see cref="Debate"/>'s.
/// This file only asks a model for each turn, has it said, and lets the person cut in.
/// </summary>
public partial class RoundTableApp
{
    private enum Stage
    {
        Idle,

        /// <summary>The decision is being read, and no adviser has spoken about it yet.</summary>
        Reading,
        Debate,
        Memo,
    }

    /// <summary>A line of the record as the page shows it.</summary>
    /// <param name="Who">The key of the adviser, or "you".</param>
    /// <param name="Moved">Where the adviser moved to in this turn, in words, or null.</param>
    private sealed record Line(int Number, string Who, string Words, bool IsCut, string? Moved);

    /// <summary>Everything a page shows of the table. It belongs to one person, and only that person's pages are in this instance.</summary>
    /// <param name="Speaker">The key of the adviser who has the floor, or nothing.</param>
    /// <param name="To">The key of the adviser who is being answered, or "you".</param>
    /// <param name="MoveBeat">One more for every change of mind, so that a page can mark the moment.</param>
    /// <param name="IsMemoLost">The memo could not be saved, so it is only on the page.</param>
    /// <param name="WhyNotWrapUp">Why "Wrap up" can't be pressed now, or null when it can.</param>
    private sealed record TableView(
        Stage Stage, int Number, string Decision, string Proposal, string Speaker, string To, string Words, bool IsSpeaking, IReadOnlyList<int> Stances, int MoveBeat, string Mover, bool IsListening,
        IReadOnlyList<Line> Record, Memo? Memo, string? MemoId, bool IsShared, bool IsMemoLost, string? Notice, string? WhyNotWrapUp);

    /// <param name="Voice">The line as sound, made while it was checked.</param>
    private sealed record Written(string Say, int Stance, string MovedBy, Seat? Asks, Task<AudioClip?> Voice);

    private static readonly TableView Empty = new(Stage.Idle, 0, "", "", "", "", "", false, [0, 0, 0, 0, 0], 0, "", false, [], null, null, false, false, null, null);

    // A turn that takes longer than this is replaced by one of the table's own lines
    private static readonly TimeSpan LongestTurn = TimeSpan.FromSeconds(11);

    // Somebody who holds the button is waited for at most this long: the longest press, and a moment for the words to be written down
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(28);

    private const string WrappingUp = "The table is already wrapping up.";

    private static readonly TimeSpan Breath = TimeSpan.FromMilliseconds(280);

    // After this many turns in a row that no model could write, the table stops
    private const int MostStockTurns = 3;

    private readonly Lock _gate = new();

    [ServerOnly]
    private readonly Reactive<TableView> _table = new(Empty);

    // Everything below is read and written with the gate held
    private int _number;
    private CancellationTokenSource? _run;
    private Debate? _debate;
    private bool _isWrappingUp;

    // The number of the turn that is being said, or 0
    private int _saying;
    private (Debate Debate, int Version, Seat Seat, Task<Written?> Writing)? _draft;

    // What the person has added is being read and checked, and one thing is read at a time
    private bool _isWeighing;

    // The state of the table for which whoever answers the person has already said a short line of the table's own
    private (Debate Debate, int Version)? _heldFor;

    // Why the last thing a model was asked for was not written: the day is used up, or the count could not be saved. Null when it was allowed
    private string? _whyNoThought;

    private readonly Allowance _starting = new(most: 6, TimeSpan.FromMinutes(1));
    private readonly Allowance _words = new(most: 8, TimeSpan.FromSeconds(40));

    private Stage Now => _table.Value.Stage;

    /// <summary>A number of seconds as the log has it, the same on every machine.</summary>
    private static string Seconds(double seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>Changes what the pages show. Call it with the gate held.</summary>
    private void Show(Func<TableView, TableView> change)
    {
        _table.Value = change(_table.Value);
    }

    private void ShowLocked(Func<TableView, TableView> change)
    {
        lock (_gate)
        {
            Show(change);
        }
    }

    /// <summary>The same as <see cref="ShowLocked"/>, but only while the debate with this number is still the one on the table.</summary>
    private bool ShowIf(int number, Func<TableView, TableView> change)
    {
        lock (_gate)
        {
            if (_number != number)
            {
                return false;
            }

            Show(change);
            return true;
        }
    }

    /// <summary>Stops whatever the table is doing and leaves it empty. Call it with the gate held.</summary>
    private void Clear(string? notice = null)
    {
        _run?.Cancel();
        _run = null;
        _debate = null;
        _draft = null;
        _heldFor = null;
        _saying = 0;
        _isWrappingUp = false;
        _number++;
        Interrupt();
        Hush();
        Show(_ => Empty with { Number = _number, Notice = notice });

        // What a page was told about the table that has just been cleared no longer holds
        foreach (var client in app.Clients)
        {
            _problem.SetFor(client.SessionId, null);
        }
    }

    private static IReadOnlyList<Line> LinesOf(Debate debate) =>
    [
        .. debate.Record.Select(s => new Line(s.Number, s.Who is { } who ? Table.Of(who).Key : Table.You, s.Words, s.IsCut,
            debate.Moves.FirstOrDefault(m => m.Turn == s.Number) is { } move ? Stance.Label(move.To) : null)),
    ];

    private static IReadOnlySet<string> Given(Debate debate) => Numbers.Of(debate.Record.Where(s => s.Who == null).Select(s => s.Words).Append(debate.Decision));

    /// <summary>A decision is put to the table: one that is typed or said, or one of the ready ones.</summary>
    private void Begin(string userId, string? text, string? sampleId)
    {
        var sample = Samples.Of(sampleId);
        var decision = sample?.Decision ?? Topics.Clean(text) ?? throw new UserException(Topics.Say(Kind.Unclear));

        if (!_starting.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("Give the table a moment between decisions.");
        }

        int number;
        CancellationToken stop;

        lock (_gate)
        {
            if (Now is Stage.Reading or Stage.Debate)
            {
                throw new UserException("The table is still busy with a decision. Stop it first.");
            }

            Clear();
            number = _number;
            _run = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            stop = _run.Token;
            Show(v => v with { Stage = Stage.Reading, Decision = decision, Proposal = sample?.Proposal ?? "" });
        }

        RunAsync(number, userId, decision, sample, stop).ObserveInBackground();
    }

    private async Task RunAsync(int number, string userId, string decision, Sample? sample, CancellationToken stop)
    {
        try
        {
            await ArgueAsync(number, userId, decision, sample, stop);
        }
        catch (OperationCanceledException)
        {
            // Stopped by the person, by a new decision, or because nobody was left. Whoever stopped it has cleared the table
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The table of user {userId} stopped in the middle of a decision: {e.GetType().Name}");

            lock (_gate)
            {
                if (_number == number)
                {
                    Clear("The table had to stop. Put the decision to it again.");
                }
            }
        }
    }

    private async Task ArgueAsync(int number, string userId, string decision, Sample? sample, CancellationToken stop)
    {
        var began = DateTimeOffset.UtcNow;
        var seed = Random.Shared.Next();
        var host = (Seat)(Tally.Mix(seed, 1, 1) % Table.Seats);

        if (await WhyNotAsync(userId, Costly.Debate) is { } reason)
        {
            Refuse(number, reason);
            return;
        }

        // Somebody speaks at once, while the decision is read
        var welcome = AsideAsync(number, host, Ready.Welcome(seed), stop);
        var (proposal, opening, refusal) = sample != null ? (sample.Proposal, sample.Opening, null) : await ReadAsync(userId, decision, stop);
        var debate = proposal == null ? null : new Debate(decision, proposal, opening!, seed);

        if (debate != null)
        {
            lock (_gate)
            {
                // The first turn is written while the welcome is still being said
                if (_number == number)
                {
                    DraftFor(debate, debate.Next(), userId, stop);
                }
            }
        }

        await welcome;

        if (refusal is { } kind)
        {
            // The table says so aloud as well, in a line of its own that names nothing the person said
            await AsideAsync(number, host, Topics.Spoken(kind), stop);
            Refuse(number, Topics.Say(kind));
            return;
        }

        if (debate == null)
        {
            // A day that is used up is said as that: the ready decisions would get no written turn either
            Refuse(number, WhyNoThought() ?? "The table can't take a new decision right now. Try again in a moment.");
            return;
        }

        var clock = Stopwatch.StartNew();

        lock (_gate)
        {
            if (_number != number)
            {
                return;
            }

            _debate = debate;
            Show(v => v with { Stage = Stage.Debate, Proposal = debate.Proposal, Stances = [.. debate.Stances], WhyNotWrapUp = debate.WhyNotWrapUp() });
        }

        var stock = 0;
        var silences = new List<double>();
        var quiet = Stopwatch.StartNew();
        double? firstTurn = null;

        while (stock < MostStockTurns)
        {
            stop.ThrowIfCancellationRequested();
            await WaitForThePersonAsync(stop);
            Seat seat;
            int version;
            bool isAnswerToPerson;
            bool isHeld;
            Task<Written?> writing;

            lock (_gate)
            {
                if (_number != number)
                {
                    return;
                }

                if (debate.ShouldEnd(clock.Elapsed) || _isWrappingUp && debate.Phase == Phase.Arguing && !debate.IsPersonWaiting && debate.Owed == null)
                {
                    break;
                }

                seat = debate.Next();
                (version, isAnswerToPerson) = (debate.Version, debate.AnswersPerson(seat));
                isHeld = _heldFor == (debate, version);
                writing = DraftFor(debate, seat, userId, stop);
            }

            if (isAnswerToPerson && !writing.IsCompleted && !isHeld)
            {
                // No dead air while the answer to the person is written
                await AsideAsync(number, seat, Ready.Hold(seat, version), stop);
            }

            Written? written;

            try
            {
                written = await writing.WaitAsync(LongestTurn, stop);
            }
            catch (TimeoutException)
            {
                Log.Instance.Warning($"A turn for {seat} at the table of user {userId} was not written in time");
                written = null;
            }

            Said said;

            lock (_gate)
            {
                // The person has cut in since this was written: it answers a table that has moved on
                if (_number != number || debate.Version != version)
                {
                    continue;
                }

                // The person began to talk while this was written. Nobody starts over them: the turn waits, and it is said after all when they add nothing
                if (_floor.IsThePersons)
                {
                    continue;
                }

                said = written != null
                    ? debate.Take(seat, written.Say, written.Stance, written.MovedBy, written.Asks)
                    : debate.Take(seat, Ready.Line(seat, debate.TurnsOf(seat) + seed), debate.Stances[(int)seat], isStock: true);
                stock = written != null ? 0 : stock + 1;
                _saying = said.Number;
                var isMove = debate.Moves.Count > 0 && debate.Moves[^1].Turn == said.Number;
                Show(v => v with
                {
                    Speaker = Table.Of(seat).Key,
                    To = said.To is { } to ? Table.Of(to).Key : isAnswerToPerson ? Table.You : "",
                    Words = said.Words,
                    IsSpeaking = true,
                    Stances = [.. debate.Stances],
                    MoveBeat = v.MoveBeat + (isMove ? 1 : 0),
                    Mover = isMove ? Table.Of(seat).Key : v.Mover,
                    Record = LinesOf(debate),
                    WhyNotWrapUp = _isWrappingUp ? WrappingUp : debate.WhyNotWrapUp(),
                });

                // The next turn is written while this one is said
                if (!debate.ShouldEnd(clock.Elapsed) && !_isWrappingUp)
                {
                    DraftFor(debate, debate.Next(), userId, stop);
                }
            }

            var voice = written?.Voice ?? ClipAsync(Table.Of(seat), said.Words);
            firstTurn ??= (DateTimeOffset.UtcNow - began).TotalSeconds;
            silences.Add(quiet.Elapsed.TotalSeconds);
            var isFinished = await SayAsync(number, voice, said.Words, stop);
            quiet.Restart();

            lock (_gate)
            {
                if (_number != number)
                {
                    return;
                }

                _saying = 0;

                if (!isFinished)
                {
                    debate.Cut(said.Number);
                    Show(v => v with { Record = LinesOf(debate) });
                }
            }

            await Task.Delay(Breath, stop);
        }

        Memo memo;

        lock (_gate)
        {
            if (_number != number)
            {
                return;
            }

            debate.Close();
            _draft = null;
            Show(v => v with { Speaker = "", To = "", Words = "", IsSpeaking = false, WhyNotWrapUp = debate.WhyNotWrapUp() });
        }

        var closing = AsideAsync(number, host, stock >= MostStockTurns ? Ready.Adjourned : Ready.Memo, stop);
        var form = stock >= MostStockTurns ? null : await WriteMemoAsync(userId, debate, stop);
        memo = MemoRules.Build(debate, form, DateTimeOffset.UtcNow);
        await closing;
        Log.Instance.Info($"The table of user {userId} finished a decision in {Seconds(clock.Elapsed.TotalSeconds)} s with {debate.Turns} turns, {debate.Record.Count(s => s.IsStock)} of them its own lines, {debate.Words} words from the person and {debate.Moves.Count} changes of mind. The first turn came {Seconds(firstTurn ?? 0)} s after the decision, and between turns the table was quiet for {Seconds(silences.Count > 1 ? silences.Skip(1).Average() : 0)} s on average and {Seconds(silences.Count > 1 ? silences.Skip(1).Max() : 0)} s at most");

        if (!ShowIf(number, v => v with { Stage = Stage.Memo, Memo = memo, Notice = stock >= MostStockTurns ? WhyNoThought() ?? "The advisers lost their thread, so the table stopped early." : null }))
        {
            return;
        }

        await KeepMemoAsync(number, userId, memo, began);
    }

    private string? WhyNoThought()
    {
        lock (_gate)
        {
            return _whyNoThought;
        }
    }

    private void Refuse(int number, string notice)
    {
        lock (_gate)
        {
            if (_number == number)
            {
                Clear(notice);
            }
        }
    }

    /// <summary>Reads a decision that somebody typed or said: whether the table takes it, what it is for or against, and where everybody starts.</summary>
    /// <returns>The kind that the table does not take, or a proposal with its stances, or nothing at all when it could not be read or checked.</returns>
    private async Task<(string? Proposal, IReadOnlyList<int>? Opening, Kind? Refusal)> ReadAsync(string userId, string decision, CancellationToken stop)
    {
        if (Topics.Plainly(decision) is { } plain)
        {
            return (null, null, plain);
        }

        var checking = CheckAsync(decision);
        var form = await ThinkAsync<BriefForm>(userId, Script.Brief, $"The decision: «{decision}»", stop);

        switch (await checking)
        {
            case Checked.Refused:
                return (null, null, Kind.Harmful);
            case Checked.NotChecked:
                return (null, null, null);
        }

        if (form == null)
        {
            return (null, null, null);
        }

        var proposal = Regex.Replace(form.Proposal, @"\s+", " ").Trim().TrimEnd('.');

        if (Topics.WhyNot(form.Kind, decision, proposal) is { } kind)
        {
            return (null, null, kind);
        }

        // What the model wrote is on the page before any adviser speaks, so it is checked as well
        return await CheckAsync(proposal) == Checked.Passed ? (proposal, [form.Sceptic, form.Builder, form.Accountant, form.Advocate, form.LongView], null) : (null, null, null);
    }

    /// <summary>The turn that is being written for this seat and this state of the table, or a new one. Call it with the gate held.</summary>
    private Task<Written?> DraftFor(Debate debate, Seat seat, string userId, CancellationToken stop)
    {
        if (_draft is { } draft && draft.Debate == debate && draft.Version == debate.Version && draft.Seat == seat)
        {
            return draft.Writing;
        }

        var writing = WriteTurnAsync(debate, seat, debate.Version, Script.TurnFor(debate, seat), debate.Answering(seat), Given(debate), userId, stop);
        _draft = (debate, debate.Version, seat, writing);
        return writing;
    }

    /// <returns>A turn that keeps to the rules and has passed the safety check, or null. It never throws.</returns>
    private async Task<Written?> WriteTurnAsync(Debate debate, Seat seat, int version, string command, Seat? answering, IReadOnlySet<string> given, string userId, CancellationToken stop)
    {
        try
        {
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                if (await ThinkAsync<TurnForm>(userId, Script.Turn, command, stop) is not { } form)
                {
                    return null;
                }

                var say = Regex.Replace(form.Say ?? "", @"\s+", " ").Trim().Trim('"');
                var asks = Table.OfKey(form.Asks)?.Seat;
                asks = asks == seat ? null : asks;
                var fault = Lines.WhyNotSay(say, seat, answering, asks, given);

                // A question to somebody the line does not name is no question to them
                if (fault != null && asks != null && Lines.WhyNotSay(say, seat, answering, null, given) == null)
                {
                    (asks, fault) = (null, null);
                }

                if (fault != null)
                {
                    Log.Instance.Debug($"Attempt {attempt} at a turn for {seat} at the table of user {userId} was not used: {fault}");
                    command += $"\nYour last attempt could not be used: {fault}. Keep to every rule.";
                    continue;
                }

                lock (_gate)
                {
                    // Nobody will hear it, so it gets no voice and no check
                    if (debate.Version != version)
                    {
                        return null;
                    }

                    // An adviser who says "that changes it for me" while the tally stays where it was would make the table lie
                    if (Stance.Clamp(form.Stance) != debate.Stances[(int)seat] && debate.Stand(seat, form.Stance, form.MovedBy).Stance == debate.Stances[(int)seat])
                    {
                        fault = "a change of stance that does not count";
                    }
                }

                if (fault != null)
                {
                    Log.Instance.Debug($"Attempt {attempt} at a turn for {seat} at the table of user {userId} was not used: {fault}");
                    command += $"\nYour last attempt could not be used: it changed your stance without naming somebody who has spoken since your last turn{(debate.Phase == Phase.Opening ? ", and while the table opens only the person can move you" : "")}. Keep your stance at {Stance.Number(debate.Stances[(int)seat])} and do not say that you have moved.";
                    continue;
                }

                var voice = VoiceAsync(Table.Of(seat), say, userId, stop);
                return await CheckAsync(say) == Checked.Passed ? new Written(say, form.Stance, form.MovedBy ?? "", asks, voice) : null;
            }
        }
        catch (OperationCanceledException)
        {
            // The table was stopped while this was written
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A turn for {seat} at the table of user {userId} was not written: {e.GetType().Name}");
        }

        return null;
    }

    /// <returns>What a model wrote for the memo, or null when nothing could be written or it did not pass the safety check.</returns>
    private async Task<MemoForm?> WriteMemoAsync(string userId, Debate debate, CancellationToken stop)
    {
        string command;

        lock (_gate)
        {
            command = Script.MemoFor(debate);
        }

        if (await ThinkAsync<MemoForm>(userId, Script.Memo, command, stop, LongestMemo) is not { } form)
        {
            return null;
        }

        form.Agree ??= [];
        var everything = string.Join("\n", form.Agree.Append(form.WhyFor).Append(form.WhyAgainst).Append(form.Sceptic).Append(form.Builder).Append(form.Accountant).Append(form.Advocate).Append(form.LongView).Append(form.First).Where(t => !string.IsNullOrWhiteSpace(t)));
        return everything.Length > 0 && await CheckAsync(everything) == Checked.Passed ? form : null;
    }

    /// <summary>The person types or says something: the next decision, or something for the table that is arguing.</summary>
    /// <param name="since">What was on the table when they began to say it. Null for what is typed, which is meant for the table as it is.</param>
    /// <returns>False when it was refused at once, so that the field it was typed in keeps it.</returns>
    private bool Hear(string userId, int client, string? text, Moment? since = null)
    {
        var words = Regex.Replace(text ?? "", @"\s+", " ").Trim().Replace('«', '"').Replace('»', '"');
        words = words.Length > Topics.LongestDecision ? words[..Topics.LongestDecision] : words;

        if (!words.Any(char.IsLetterOrDigit))
        {
            return true;
        }

        lock (_gate)
        {
            if (since is { } began && !began.IsStill(new Moment(_number, Now is Stage.Reading or Stage.Debate)))
            {
                _problem.SetFor(client, "The table had finished before you let go, so it didn't take that.");
                return false;
            }

            if (Now == Stage.Reading)
            {
                _problem.SetFor(client, "The table is still reading your decision. One moment.");
                return false;
            }

            if (Now == Stage.Debate && _debate is { } debate)
            {
                if (debate.Phase == Phase.Closed)
                {
                    _problem.SetFor(client, "The table is writing its memo. One moment.");
                    return false;
                }

                if (debate.WhyNotHear() is { } reason)
                {
                    _problem.SetFor(client, reason);
                    return false;
                }

                if (Topics.Plainly(words) is { } kind)
                {
                    // It is not put to the advisers, and no model gets it
                    _problem.SetFor(client, Topics.SayAdded(kind));
                    return false;
                }

                if (_isWeighing || !_words.Take(userId, DateTimeOffset.UtcNow))
                {
                    _problem.SetFor(client, "Give the table a moment to answer.");
                    return false;
                }

                if (_saying > 0)
                {
                    debate.Cut(_saying);
                }

                // Whoever speaks stops at once. The floor is the person's until what they added has been read and checked
                _isWeighing = true;
                _floor.Take();
                Interrupt();
                Show(v => v with { Record = LinesOf(debate), Speaker = "", To = "", Words = "", IsSpeaking = false, IsListening = false });
                WeighAsync(_number, userId, client, debate, words, debate.WouldAnswer(words), debate.Version, isTyped: since == null, _run?.Token ?? app.StoppingToken).ObserveInBackground();
                return true;
            }
        }

        // With nothing on the table, what the person says is the next decision
        try
        {
            Begin(userId, words, null);
            return true;
        }
        catch (UserException refused)
        {
            _problem.SetFor(client, refused.Message);
            return false;
        }
    }

    /// <summary>
    /// Reads and checks what the person adds before any adviser gets it, as a decision is read: a model says what kind it is, in whatever language,
    /// and a moderation model reads it. Meanwhile the adviser who will answer says a short line of the table's own, so the table is not silent.
    /// </summary>
    /// <param name="seat">Who answers the person when the words are taken.</param>
    private async Task WeighAsync(int number, string userId, int client, Debate debate, string words, Seat seat, int version, bool isTyped, CancellationToken stop)
    {
        try
        {
            var hold = AsideAsync(number, seat, Ready.Hold(seat, version), stop, isOverThePerson: true);
            var checking = CheckAsync(words);
            var form = await ThinkAsync<AddedForm>(userId, Script.Added, Script.AddedFor(debate.Decision, words), stop);
            var check = await checking;
            Kind? kind = check == Checked.Refused ? Kind.Harmful : check == Checked.Passed && form != null ? Topics.WhyNotAdd(form.Kind, words) : null;

            // What nobody could read or check is not put to the advisers either
            var refusal = kind is { } refused ? Topics.SayAdded(refused)
                : check == Checked.NotChecked || form == null ? WhyNoThought() ?? "The table couldn't take that in just now. Say it again in a moment."
                : null;

            lock (_gate)
            {
                if (_number != number)
                {
                    // The table was stopped meanwhile, and nobody waits for an answer
                    return;
                }

                if (refusal == null)
                {
                    refusal = debate.Phase == Phase.Closed ? "The table had finished before it could take that in." : debate.WhyNotHear();
                }

                if (refusal == null)
                {
                    debate.Hear(words);
                    _draft = null;
                    _heldFor = (debate, debate.Version);
                    Show(v => v with { Record = LinesOf(debate) });

                    // The answer is written while the short line is still being said
                    DraftFor(debate, debate.Next(), userId, stop);
                }
            }

            await hold;

            if (refusal == null)
            {
                return;
            }

            if (kind is Kind.Legal or Kind.Medical or Kind.Investment)
            {
                // The table says so aloud as well, in a line of its own that names nothing the person said
                await AsideAsync(number, seat, Topics.Spoken(kind.Value), stop, isOverThePerson: true);
            }

            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, refusal);

                // What was typed goes back into its field, unless the person has typed something else since
                if (isTyped && _say.ValueFor(client).Length == 0)
                {
                    _say.SetFor(client, words);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The table was stopped while this was read
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Something that user {userId} added at the table was not read: {e.GetType().Name}");
        }
        finally
        {
            lock (_gate)
            {
                _isWeighing = false;
            }

            StopListening();
        }
    }

    private async Task WrapUpAsync()
    {
        lock (_gate)
        {
            if (Now != Stage.Debate || _debate is not { } debate)
            {
                throw new UserException("There is nothing on the table to wrap up.");
            }

            if (debate.WhyNotWrapUp() is { } reason)
            {
                throw new UserException(reason);
            }

            _isWrappingUp = true;
            Show(v => v with { WhyNotWrapUp = WrappingUp });
        }
    }

    private async Task StopAsync()
    {
        lock (_gate)
        {
            Clear();
        }

        LoadMemosAsync(ReactiveScope.UserId).ObserveInBackground();
    }
}

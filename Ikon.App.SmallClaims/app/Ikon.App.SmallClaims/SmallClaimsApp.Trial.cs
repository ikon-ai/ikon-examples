/// <summary>Runs a trial from the judge's first word to the certificate. The order and the clock are the rules'; inside each step an AI writes what a lawyer or the judge says, and the court's own lines take over when it is slow, fails a check or has done enough for the day.</summary>
public partial class SmallClaimsApp
{
    // Its provider does not train on what it is sent
    private const LLMModel Writer = LLMModel.Gemini35FlashLite;

    // A lawyer who has not thought of anything by then says one of the court's own lines
    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(4.5);
    private static readonly TimeSpan BetweenDemos = TimeSpan.FromSeconds(7);

    private readonly ConcurrentQueue<Objection> _rulings = new();

    // When the last person's statement went on the record, to measure how long the lawyer takes to reply
    private long _saidAt;

    // When whoever the court waits for let go of the microphone, and the same for the statement that is on the record now
    private long _releasedAt;
    private long _spokenAt;

    // Whether the lawyers of the trial that runs only have the court's own lines. Guarded by the gate
    private bool _isReadyOnly;

    /// <summary>A lawyer's reply that is being written while the statement it replies to is still being checked.</summary>
    private sealed record Drafted(int Number, int At, string Words, Task<string?> Line);

    private Drafted? _draft;

    /// <summary>What a trial took, for the log.</summary>
    private sealed class Measures
    {
        public int Written { get; set; }

        public int Ready { get; set; }

        public List<double> Replies { get; } = [];

        /// <summary>Seconds from the moment a person let go of the microphone to the first sound of the lawyer's reply.</summary>
        public List<double> AfterSpeaking { get; } = [];
    }

    private async Task StartAsync(bool isAlone)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        _problem.Value = null;
        _refusal.Value = null;

        // Somebody who took the other side and has gone need not be waited for: they keep a seat in the jury box
        if (isAlone && OtherSideIsAway(_trial.Value, userId) is { } away)
        {
            Change(t => OtherSideIsAway(t, userId) == away ? Rules.Bench(t, away) : t);
        }

        if (Rules.WhyNotStart(_trial.Value, userId, isAlone) is { } reason)
        {
            throw new UserException(reason);
        }

        // Whoever starts a trial pays for its lawyers. When their trials for the day are used up, the lawyers only have the court's own lines
        var note = await WhyNotAsync(userId, Costly.Trial);
        CancellationToken stop;

        lock (_gate)
        {
            if (Rules.WhyNotStart(_trial.Value, userId, isAlone) is { } late)
            {
                throw new UserException(late);
            }

            EndRun();
            _trial.Value = Rules.Start(_trial.Value, DateTimeOffset.UtcNow, Random.Shared.Next());
            _scene.Value = new Scene(Beat: _scene.Value.Beat);
            _lawyersNote.Value = Notes(note, Tongues.IsBeyond(_trial.Value.Case!.Language) ? TongueNote(_trial.Value.Case) : null);
            _exhibit.Value = null;
            _certificateId.Value = null;
            _isReadyOnly = note != null;
            _draft = null;
            stop = _run.Token;
        }

        _problem.SetFor(client, null);

        // RunAsync catches what goes wrong itself
        _ = Task.Run(() => RunAsync(isReadyOnly: note != null, stop));
    }

    private static string? Notes(params string?[] notes) => string.Join(' ', notes.OfType<string>()) is { Length: > 0 } all ? all : null;

    /// <returns>The side opposite a person's own, when somebody has taken it and has no page open now.</returns>
    private Side? OtherSideIsAway(Trial trial, string userId) =>
        trial.Phase == Phase.Lobby && trial.SideOf(userId) is { } own && trial.PartyOf(Rules.Other(own)) is { IsHouse: false } other && !Present().Contains(other.UserId) ? Rules.Other(own) : null;

    /// <summary>Ends the trial that runs, if any. Call it with the gate held.</summary>
    private void EndRun()
    {
        _run.Cancel();
        _run = new CancellationTokenSource();
        _rulings.Clear();
    }

    /// <summary>A trial between two puppets plays on the front steps for as long as somebody looks in.</summary>
    private void StartDemo()
    {
        lock (_gate)
        {
            if (_isDemoRunning)
            {
                return;
            }

            _isDemoRunning = true;
        }

        // DemoAsync catches what goes wrong itself
        _ = Task.Run(DemoAsync);
    }

    private async Task DemoAsync()
    {
        try
        {
            var scripted = Ready.Cases.Where(c => c.Script != null).ToList();

            for (var round = Random.Shared.Next(scripted.Count); IsSomebodyHere; round++)
            {
                CancellationToken stop;

                lock (_gate)
                {
                    EndRun();
                    var filed = Rules.File(new Trial(_trial.Value.Number), scripted[round % scripted.Count].Case, new Party("", Cast.HouseOf(Side.Claim).Name));
                    _trial.Value = Rules.Start(filed, DateTimeOffset.UtcNow, round * 7919 + 3);
                    _scene.Value = new Scene(Beat: _scene.Value.Beat);
                    stop = _run.Token;
                }

                await RunAsync(isReadyOnly: true, stop);
                await Task.Delay(BetweenDemos);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The trial on the front steps stopped: {e.GetType().Name}");
        }
        finally
        {
            lock (_gate)
            {
                _isDemoRunning = false;
            }
        }
    }

    // A page whose connection has dropped stays among the clients for a few minutes, and nobody plays to an empty house
    private bool IsSomebodyHere => app.Clients.ConnectedIds.Any();

    /// <summary>The user ids of the people whose pages are open now.</summary>
    private HashSet<string> Present()
    {
        var connected = app.Clients.ConnectedIds.ToHashSet();
        return [.. app.Clients.Where(c => connected.Contains(c.SessionId)).Select(c => c.UserId)];
    }

    private static bool IsDemo(Trial trial) => trial.Claimant is { IsHouse: true } && trial.Defendant is { IsHouse: true };

    private async Task RunAsync(bool isReadyOnly, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();
        var measures = new Measures();

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(Rules.Longest + TimeSpan.FromMinutes(1), "running a trial");

            // The court's own lines in the language of the case are nearly always there by now. A trial waits a moment for them, and no longer
            if (_lines is { IsCompleted: false } lines)
            {
                await Task.WhenAny(lines, Task.Delay(TimeSpan.FromSeconds(4), stop));
            }

            lock (_gate)
            {
                // A court that has to say some of its own lines in English says so plainly
                if (!stop.IsCancellationRequested && !HasOwnLines)
                {
                    _lawyersNote.Value = Notes(_lawyersNote.Value, TongueNote(_trial.Value.Case!));
                }
            }

            for (var at = 0; at < Rules.Order.Count; at++)
            {
                var trial = Change(stop, t => Rules.Open(t, at, DateTimeOffset.UtcNow));

                // Nobody is left on the front steps to watch the puppets
                if (IsDemo(trial) && !IsSomebodyHere)
                {
                    return;
                }

                await PlayAsync(trial, trial.Step!, at, isReadyOnly, measures, stop);
                await RuleAsync(stop);
            }

            var done = Change(stop, Rules.Close);
            Show(s => s with { Speaker = "", Words = "", IsSpeaking = false });
            Log.Instance.Info(string.Create(CultureInfo.InvariantCulture, $"A trial in {Place} took {clock.Elapsed.TotalSeconds:0} s: {measures.Written} lines written, {measures.Ready} of the court's own, {done.Objections.Count} objections, replies after {string.Join(", ", measures.Replies.Select(r => r.ToString("0.0", CultureInfo.InvariantCulture)))} s, and {string.Join(", ", measures.AfterSpeaking.Select(r => r.ToString("0.0", CultureInfo.InvariantCulture)))} s after a microphone was let go"));

            // The photos were evidence, and the trial is over
            lock (_gate)
            {
                if (!stop.IsCancellationRequested)
                {
                    _exhibit.Value = null;
                }
            }

            if (!IsDemo(done))
            {
                await KeepAsync(done, stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Another case was brought, or somebody ended the trial
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A trial in {Place} stopped: {e.GetType().Name}");

            lock (_gate)
            {
                if (!stop.IsCancellationRequested)
                {
                    // The puppets leave and the record is cleared, or a puppet would keep a seat that a friend wants
                    _trial.Value = _trial.Value.Phase == Phase.Running ? Rules.Stop(_trial.Value) : _trial.Value;
                    _scene.Value = new Scene(Beat: _scene.Value.Beat);
                    _exhibit.Value = null;
                    _lawyersNote.Value = "The trial stopped. Start it again.";
                }
            }
        }
    }

    private TimeSpan Remaining()
    {
        var left = _trial.Value.Ends - DateTimeOffset.UtcNow;
        return left > TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1);
    }

    private async Task PlayAsync(Trial trial, Step step, int at, bool isReadyOnly, Measures measures, CancellationToken stop)
    {
        var pick = trial.Seed + at;

        switch (step.Kind)
        {
            case StepKind.Call:
                await JudgeSaysAsync(Own(Ready.Call(at, pick)), Remaining(), stop);
                break;

            case StepKind.Summing:
                await PerformAsync(Cast.Judge, isReadyOnly ? null : "Sum up the trial for the jury: one thing that each side said, fairly, and how much you want your lunch. Don't say who should win.", Own(Ready.Summing(pick)),
                    (words, isReady) => Change(stop, t => Rules.Say(t, Speaker.Judge, null, words, isReady)), measures, stop);
                break;

            case StepKind.Vote:
                await JudgeSaysAsync(Own(Ready.Call(at, pick)), Remaining(), stop);
                Show(s => s with { Speaker = "", Words = "" });

                while (DateTimeOffset.UtcNow < _trial.Value.Ends && !Rules.IsVoteIn(_trial.Value, Present()))
                {
                    await Task.Delay(150, stop);
                }

                Change(stop, Rules.CloseVote);
                break;

            case StepKind.Verdict:
                await SentenceAsync(trial, pick, isReadyOnly, measures, stop);
                break;

            case StepKind.Evidence or StepKind.Answer or StepKind.LastWord:
                await HearAsync(trial, step, pick, isReadyOnly, measures, stop);
                break;

            default:
                var lawyer = Cast.LawyerOf(step.Side);
                var ready = IsDemo(trial) && Ready.Of(trial.Case)?.Script?.GetValueOrDefault((step.Kind, step.Side)) is { } scripted ? scripted : Own(Ready.LawyerLine(step.Kind, step.Side, pick));

                // A lawyer can only make something of what a side really said, and of nothing that was struck
                var isHeard = Rules.Objectable(trial) is { By: Speaker.Party, IsStruck: false };
                var isReply = step.Kind is StepKind.Present or StepKind.Retort;
                Drafted? draft;

                lock (_gate)
                {
                    draft = _draft;
                }

                // The reply was begun while the statement was checked, when it is a reply to exactly what is on the record now
                var drafted = isReply && isHeard && draft is { } begun && begun.Number == trial.Number && begun.At == at && Rules.Objectable(trial)!.Words == begun.Words ? begun.Line : null;
                await PerformAsync(lawyer, isReadyOnly || (isReply && !isHeard) ? null : LawyerTask(trial, step), ready,
                    (words, isReady) =>
                    {
                        Change(stop, t => Rules.Say(t, Speaker.Lawyer, step.Side, words, isReady));

                        if (isReply && !isReady && Interlocked.Exchange(ref _saidAt, 0) is var saidAt and not 0)
                        {
                            measures.Replies.Add(Stopwatch.GetElapsedTime(saidAt).TotalSeconds);

                            if (Interlocked.Exchange(ref _spokenAt, 0) is var spokenAt and not 0)
                            {
                                measures.AfterSpeaking.Add(Stopwatch.GetElapsedTime(spokenAt).TotalSeconds);
                            }
                        }
                    }, measures, stop, drafted);
                break;
        }
    }

    private static string LawyerTask(Trial trial, Step step)
    {
        var (own, other) = (trial.PartyOf(step.Side)!.Name, trial.PartyOf(Rules.Other(step.Side))!.Name);
        return $"You speak for {own}. {Script.Brief(step.Kind, own, other)}";
    }

    /// <summary>Has the lawyer begin the reply to a statement while the statement is still being checked, so that the two waits run side by side. The reply is used only if the statement goes on the record as it is, and it is checked like any other line before anybody hears it.</summary>
    /// <param name="trial">The trial as it was when the statement was sent.</param>
    private void Draft(Trial trial, string words)
    {
        lock (_gate)
        {
            var next = trial.At + 1;

            if (_isReadyOnly || trial.Number != _trial.Value.Number || trial.At != _trial.Value.At || next >= Rules.Order.Count || Rules.Order[next].Kind is not (StepKind.Present or StepKind.Retort))
            {
                return;
            }

            var (stop, step) = (_run.Token, Rules.Order[next]);
            var heard = Rules.Submit(trial, words);
            _draft = new Drafted(trial.Number, next, words, Task.Run(async () =>
            {
                try
                {
                    return await WriteAsync(Cast.LawyerOf(step.Side), LawyerTask(heard, step), stop, heard);
                }
                catch (OperationCanceledException)
                {
                    // The trial was ended meanwhile
                    return null;
                }
            }));
        }
    }

    /// <summary>Has a character say a line: one that an AI writes for the moment when it can, and one of the court's own otherwise. Nobody hears or reads a written line before it has passed the rules and the moderation model.</summary>
    /// <param name="task">What the AI is asked for, or null when only the court's own line may be said.</param>
    /// <param name="record">Puts the line on the record, at the moment it is first heard.</param>
    /// <param name="drafted">The line when its writing has begun already.</param>
    private async Task PerformAsync(Character who, string? task, string ready, Action<string, bool> record, Measures measures, CancellationToken stop, Task<string?>? drafted = null)
    {
        // What was said last stays on the screen while this one thinks
        if (task != null && await (drafted ?? WriteAsync(who, task, stop)) is { } written
            && await SpeakWrittenAsync(who, written, MayBeSaidAsync(Said.Line, written, Tongue, stop), () => record(written, false), stop))
        {
            measures.Written++;
            return;
        }

        measures.Ready++;
        record(ready, true);
        await SpeakReadyAsync(who, ready, Remaining(), stop);
    }

    /// <returns>A line that has passed the rules, or null when the AI was slow, failed or wrote something that may not be said.</returns>
    /// <param name="heard">The trial to write from, when it is not the one on the record yet.</param>
    private async Task<string?> WriteAsync(Character who, string task, CancellationToken stop, Trial? heard = null)
    {
        var trial = heard ?? _trial.Value;

        try
        {
            var spoken = await Emerge.Run<Script.Spoken>(Writer, pass =>
            {
                pass.SystemPrompt = $"{Script.CourtIn(Tongues.Of(trial.Case?.Language))}\nYou are {who.Manner}.";
                pass.Command = $"{BriefOf(trial)}\n\n{task}";
                pass.ReasoningEffort = ReasoningEffort.None;
            }, stop).AsTask().WaitAsync(LongestThought, stop);
            var line = Words.Line(spoken.Say);

            if (Decency.WhyNotSay(line) is { } why)
            {
                Log.Instance.Info($"A line written for {who.Key} in {Place} was not said: {why}");
                return null;
            }

            return line;
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"No line was written for {who.Key} in {Place}, so they say one of the court's own: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>The trial as a lawyer or the judge needs to know it. What people said is quoted, and what was struck is left out.</summary>
    private static string BriefOf(Trial trial)
    {
        var tried = trial.Case!;
        var brief = new StringBuilder();
        brief.AppendLine($"The case: {tried.Title}. As it was brought: «{tried.Words}»");
        brief.AppendLine($"{trial.Claimant!.Name} says: {tried.Claim}. Lawyer: {Cast.Puff.Name}.");
        brief.AppendLine($"{trial.Defendant!.Name} says: {tried.Defence}. Lawyer: {Cast.Sly.Name}.");
        var record = trial.Record.Where(e => !e.IsStruck && e.By != Speaker.Judge).ToList();

        if (record.Count > 0)
        {
            brief.AppendLine("The trial so far:");

            foreach (var entry in record)
            {
                var side = entry.Side!.Value;
                brief.AppendLine(entry.By == Speaker.Lawyer ? $"{entry.Id}. {Cast.LawyerOf(side).Name}: {entry.Words}" : $"{entry.Id}. {trial.PartyOf(side)!.Name} ({(entry.Kind == StepKind.Evidence ? "evidence" : entry.Kind == StepKind.Answer ? "answer" : "last word")}): «{entry.Words}»");
            }
        }

        return brief.ToString().TrimEnd();
    }

    /// <summary>The court waits for a side's evidence or answer. A puppet says its own; a person has until the clock runs out.</summary>
    private async Task HearAsync(Trial trial, Step step, int pick, bool isReadyOnly, Measures measures, CancellationToken stop)
    {
        var tried = trial.Case!;

        if (trial.PartyOf(step.Side)!.IsHouse)
        {
            var puppet = Cast.HouseOf(step.Side);
            var ready = Own(step.Kind == StepKind.Evidence ? Ready.Evidence(tried, step.Side, pick) : step.Kind == StepKind.Answer ? Ready.Answer(tried, step.Side, pick) : Ready.LastWord(step.Side, pick));
            var task = isReadyOnly || Ready.Of(tried) != null ? null :
                step.Kind == StepKind.LastWord ? "You are a side in this trial. Say your last word on the quarrel, in one sentence, stubbornly and absurdly, about yourself only." :
                step.Kind == StepKind.Evidence ? $"You are a side in this trial and hold that: {tried.PositionOf(step.Side)}. Put in one piece of evidence for it, in one sentence, made up and plainly absurd, about yourself only." :
                "You are a side in this trial. Answer the question that the other side's lawyer has just asked you, in one sentence, stubbornly and absurdly, about yourself only.";
            await PerformAsync(puppet, task, ready, (words, isReady) => Change(stop, t => Rules.Submit(t, words, isReady: isReady)), measures, stop);
            return;
        }

        Show(s => s with { Speaker = "", Words = "", IsSpeaking = false });
        Interlocked.Exchange(ref _releasedAt, 0);
        Task? hurry = null;

        lock (_gate)
        {
            _closedFor = null;
        }

        while (Rules.Due(_trial.Value, DateTimeOffset.UtcNow) is var due and not Turn.Over)
        {
            if (due == Turn.Cut)
            {
                Change(stop, t => Rules.Cut(t, DateTimeOffset.UtcNow));
                Interlocked.Exchange(ref _releasedAt, Stopwatch.GetTimestamp());
                HearSoFar(trial.PartyOf(step.Side)!.UserId);
            }

            await Task.Delay(150, stop);

            // The judge hurries along a side that has not begun, once, and stops as soon as it does
            if (hurry == null && Rules.IsDawdling(_trial.Value, DateTimeOffset.UtcNow))
            {
                hurry = SpeakReadyAsync(Cast.Judge, Own(Ready.Hurry(pick)), TimeSpan.FromSeconds(Rules.HurrySeconds - 2), stop, isAside: true);
            }
            else if (hurry is { IsCompleted: false } && (_trial.Value.IsDone || _trial.Value.IsHeardOut || !_rulings.IsEmpty))
            {
                lock (_gate)
                {
                    Interrupt();
                }
            }

            if (hurry is null or { IsCompleted: true })
            {
                await RuleAsync(stop);
            }
        }

        if (hurry != null)
        {
            lock (_gate)
            {
                Interrupt();
            }

            await hurry;

            // The trial may have been ended while the judge spoke
            stop.ThrowIfCancellationRequested();
        }

        // Somebody whose turn went by is told so on their own page, and is not left wondering where the field went
        if (!_trial.Value.IsDone && trial.PartyOf(step.Side) is { } late)
        {
            foreach (var client in app.Clients.Where(c => c.UserId == late.UserId))
            {
                _refusal.SetFor(client.SessionId, "The judge has moved on, and your lawyer covers for you.");
            }
        }
    }

    /// <summary>The verdict: the jury's count is the rules', and the judge's words, the sentence and the best line are an AI's when they pass the checks.</summary>
    private async Task SentenceAsync(Trial trial, int pick, bool isReadyOnly, Measures measures, CancellationToken stop)
    {
        var verdict = trial.Verdict!;
        var (winner, loser) = (trial.PartyOf(verdict.Winner)!.Name, trial.PartyOf(Rules.Other(verdict.Winner))!.Name);
        var (say, chore, best) = (Own(Ready.VerdictLine(verdict.Winner, pick)), Own(Ready.Chore(pick)), -1);
        var tongue = Tongues.Of(trial.Case?.Language);
        var isWritten = false;
        Show(s => s with { Speaker = Cast.Judge.Key, Words = "", IsSpeaking = false });

        if (!isReadyOnly)
        {
            try
            {
                var ruling = await Emerge.Run<Script.Ruling>(Writer, pass =>
                {
                    pass.SystemPrompt = $"{Script.CourtIn(tongue)}\nYou are {Cast.Judge.Manner}.\n\n{Script.Verdict}";
                    pass.Command = $"{BriefOf(trial)}\n\nThe jury voted {verdict.ForClaim} for {trial.Claimant!.Name} and {verdict.ForDefence} for {trial.Defendant!.Name}{(verdict.ByJudge ? ", which is a tie, so you decided" : "")}. {winner} wins and {loser} loses. Give the verdict: say who won and what the loser must do.";
                    pass.ReasoningEffort = ReasoningEffort.None;
                }, stop).AsTask().WaitAsync(LongestThought, stop);
                var line = Words.Line(ruling.Say);
                // In English the rules add how long. In another language the judge's AI says it, and a model reads the sentence by the same rules
                var sentence = tongue == Tongues.English ? Decency.Sentence(ruling.Chore, Math.Clamp(ruling.Days, 1, Decency.MostDays)) : Decency.Chore(ruling.Chore);

                if ((Decency.WhyNotSay(line) ?? Decency.WhyNotSentence(ruling.Chore)) is { } why)
                {
                    Log.Instance.Info($"A verdict written in {Place} was not used: {why}");
                }
                else if (await MayBeSaidAsync(Said.Line, line, tongue, stop) && await MayBeSaidAsync(Said.Sentence, $"{loser} {sentence}.", tongue, stop))
                {
                    (say, chore, best, isWritten) = (line, sentence, ruling.BestLine, true);
                }
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"No verdict was written in {Place}, so the judge gives one of the court's own: {e.GetType().Name}");
            }
        }

        _ = isWritten ? measures.Written++ : measures.Ready++;
        Change(stop, t => Rules.Say(Rules.Sentence(t, chore, best), Speaker.Judge, null, say, !isWritten));
        Bang($"{winner} wins", true);
        await SpeakReadyOrWrittenAsync(Cast.Judge, say, !isWritten, stop);
    }

    private Task SpeakReadyOrWrittenAsync(Character who, string words, bool isReady, CancellationToken stop) =>
        isReady ? SpeakReadyAsync(who, words, Remaining(), stop) : SpeakWrittenAsync(who, words, Task.FromResult(true), () => { }, stop);

    private async Task JudgeSaysAsync(string words, TimeSpan longest, CancellationToken stop)
    {
        Change(stop, t => Rules.Say(t, Speaker.Judge, null, words, true));
        await SpeakReadyAsync(Cast.Judge, words, longest, stop);
    }

    /// <summary>Anybody with a seat may object to the last thing said. The rules rule on it at once, and the judge says so as soon as the court is quiet.</summary>
    private void RaiseObjection()
    {
        Objection ruling;

        lock (_gate)
        {
            if (Rules.WhyNotObject(_trial.Value, ReactiveScope.UserId) is { } reason)
            {
                throw new UserException(reason);
            }

            (_trial.Value, ruling) = Rules.Object(_trial.Value, ReactiveScope.UserId);
            _rulings.Enqueue(ruling);
            Interrupt();
        }

        _problem.Value = null;
        Bang(ruling.IsSustained ? "Sustained" : "Overruled", ruling.IsSustained);
    }

    private async Task RuleAsync(CancellationToken stop)
    {
        while (_rulings.TryDequeue(out var ruling))
        {
            await JudgeSaysAsync(Own(Ready.Ruling(ruling.Ground, _trial.Value.Seed + ruling.Entry)), TimeSpan.FromSeconds(Rules.RulingSeconds), stop);
        }
    }

    /// <summary>The names of the two sides as the picture and the pages show them.</summary>
    private static string NameOf(Trial trial, Side side) => trial.PartyOf(side) is { Name.Length: > 0 } party ? party.Name : side == Side.Claim ? "The claim" : "The defence";
}

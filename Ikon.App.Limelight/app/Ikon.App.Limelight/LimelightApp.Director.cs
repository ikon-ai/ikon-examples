/// <summary>Writes the show and runs it from the first word to the winner.</summary>
public partial class LimelightApp
{
    private static readonly TimeSpan ShortestReveal = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestLine = TimeSpan.FromSeconds(25);

    public sealed class Written<T>
    {
        public List<T> Questions { get; set; } = [];
    }

    /// <summary>A question as the AI writes it.</summary>
    public interface IDraft
    {
        /// <returns>The question, or null when something is missing.</returns>
        Question? Finish();
    }

    private static bool IsShort(string text) => text.Trim().Length is > 0 and <= 90;

    public sealed class ChoiceDraft : IDraft
    {
        public string Ask { get; set; } = "";
        public string Right { get; set; } = "";
        public List<string> Wrong { get; set; } = [];
        public string Fact { get; set; } = "";

        public Question? Finish()
        {
            var options = Wrong.Where(IsShort).Distinct().Where(w => w != Right).Take(3).Append(Right).ToArray();
            Random.Shared.Shuffle(options);
            return IsShort(Right) && options.Length == 4 ? new Question(Kind.Choice, Ask, options, Right, Fact: Fact) : null;
        }
    }

    public sealed class NumberDraft : IDraft
    {
        public string Ask { get; set; } = "";
        public double Answer { get; set; }
        public double Worthless { get; set; }

        [Description("The unit in short, such as \"kg\". Empty for years and plain counts")]
        public string Unit { get; set; } = "";
        public string Fact { get; set; } = "";

        public Question? Finish() => double.IsFinite(Answer) && Worthless > 0 ? new Question(Kind.Number, Ask, [], $"{Figure(Answer)} {Unit}".Trim(), Answer, Worthless, Unit, Fact) : null;
    }

    public sealed class BluffDraft : IDraft
    {
        [Description("The story with ___ for what is left out")]
        public string Ask { get; set; } = "";
        public string Truth { get; set; } = "";
        public List<string> Lies { get; set; } = [];
        public string Fact { get; set; } = "";

        public Question? Finish() => IsShort(Truth) ? new Question(Kind.Bluff, Ask, [.. Lies.Where(IsShort)], Truth, Fact: Fact) : null;
    }

    public sealed class WordsDraft : IDraft
    {
        public string Ask { get; set; } = "";

        public Question? Finish() => new(Kind.Words, Ask, [], "");
    }

    public sealed class Checked
    {
        public List<Mistake> Drop { get; set; } = [];
    }

    public sealed class Mistake
    {
        [Description("What is wrong, in at most 12 words")]
        public string Why { get; set; } = "";

        public int Id { get; set; }
    }

    public sealed class Judged
    {
        public List<JudgedAnswer> Answers { get; set; } = [];
    }

    public sealed class JudgedAnswer
    {
        [Description("The number of the answer")]
        public int Id { get; set; }

        [Description("0 to 1000 for wit and fitting the task. The best gets 1000 and an honest try at least 300")]
        public int Points { get; set; }

        [Description("The host's comment, at most 8 words")]
        public string Comment { get; set; } = "";
    }

    public sealed class Spoken
    {
        [Description("What the host says")]
        public string Say { get; set; } = "";
    }

    /// <exception cref="UserException">This page is not the big screen of the person who started the show.</exception>
    private void RequireStage()
    {
        if (!OnStage)
        {
            throw new UserException("Only the big screen can start or end the show.");
        }
    }

    private void PrepareAnother(string topic)
    {
        RequireStage();
        Prepare(topic, ReactiveScope.UserId);
    }

    /// <param name="userId">Whose show it is. It counts as one of theirs for today.</param>
    private void Prepare(string topic, string userId)
    {
        topic = Rules.Clean(topic, LongestTopic);

        lock (_gate)
        {
            if (topic.Length == 0 || _writing.Value)
            {
                return;
            }

            _run.Cancel();
            _run = new CancellationTokenSource();
            _writing.Value = true;
            _trouble.Value = null;
            // The topic goes on the screens only when it has been checked
            _show.Value = Rules.Again(_show.Value, "");
        }

        _said.Value = "";
        Light(new Sign());

        // WriteAsync catches what goes wrong itself
        _ = Task.Run(() => WriteAsync(topic, userId));
    }

    private async Task WriteAsync(string topic, string userId)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(3), "writing a quiz");
            var stop = app.StoppingToken;

            if (await _keeper.WhyNotAsync(userId, Costly.Show) is { } spent)
            {
                _hostSpent.Value = true;
                _trouble.Value = spent;
                return;
            }

            var isFit = (await ScreenAsync([topic], "topics that people want a quiz show about", stop))[0];

            if (isFit != true)
            {
                _trouble.Value = isFit == false ? "Watt won't do a show about that. Try another topic." : "The topic couldn't be checked just now. Try again in a moment.";
                return;
            }

            Change(show => show with { Topic = topic });
            var clock = Stopwatch.StartNew();

            // Four writers at once, so that the questions are there by the time people have joined
            var written = await Task.WhenAll(
                WriteAsync<ChoiceDraft>(topic, "6 choices"),
                WriteAsync<NumberDraft>(topic, "4 numbers"),
                WriteAsync<BluffDraft>(topic, "4 bluffs"),
                WriteAsync<WordsDraft>(topic, "2 words"));
            var drafts = written.SelectMany(kind => kind).ToList();
            var wrote = clock.Elapsed.TotalSeconds;

            // An AI wrote the questions from a topic that somebody typed, so each question is checked for unfit content as well as for its facts
            var fits = Task.WhenAll(drafts.Select(q => ModerateAsync($"{q.Ask} {string.Join(" / ", q.Options)} {q.Truth} {q.Fact}", stop)));
            var check = await Emerge.Run<Checked>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = Script.Checker;
                pass.Command = string.Join("\n", drafts.Select((q, i) => $"{i}. {q.Ask} Answer: {(q.Kind == Kind.Number ? $"{q.Number.ToString(CultureInfo.InvariantCulture)} {q.Unit}" : q.Truth)}. {(q.Kind == Kind.Choice ? $"Options: {string.Join(" / ", q.Options)}. " : "")}Fact: {q.Fact}").Where((_, i) => drafts[i].Kind != Kind.Words));
                pass.ReasoningEffort = ReasoningEffort.Low;
            }).AsTask();
            var fit = await fits;

            var questions = Rules.Arrange(drafts.Where((_, i) => fit[i] == true && check.Drop.All(m => m.Id != i)));
            Log.Instance.Info($"Wrote a show for room {RoomTag} in {wrote:0.0} s and checked it by {clock.Elapsed.TotalSeconds:0.0} s: {drafts.Count} questions, {check.Drop.Count} dropped for their facts, {fit.Count(f => f != true)} not shown to the room, {questions.Count} used");

            if (questions.Count < 4)
            {
                throw new InvalidOperationException($"Only {questions.Count} questions passed the checks");
            }

            Change(show => show with { Questions = questions });
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The show of room {RoomTag} could not be written: {e.GetType().Name}");
            _trouble.Value = "No show came out of that topic. Try another one.";
        }
        finally
        {
            _writing.Value = false;
        }
    }

    private async Task<IReadOnlyList<Question>> WriteAsync<T>(string topic, string what) where T : class, IDraft
    {
        try
        {
            var written = await Emerge.Run<Written<T>>(LLMModel.Gpt63Astra, pass =>
            {
                pass.SystemPrompt = Script.Writer;
                pass.Command = $"The topic: «{topic}»\n\nWrite {what}. Others write the other kinds.";
                pass.ReasoningEffort = ReasoningEffort.Low;
            }).AsTask().WaitAsync(LongestWriting);
            return [.. written.Questions.Select(draft => draft.Finish()).OfType<Question>().Where(q => q.Ask.Trim().Length > 0)];
        }
        catch (Exception e)
        {
            // The other kinds take its places, and WriteAsync fails when too few questions are left
            Log.Instance.Warning($"Could not write {what} for room {RoomTag}: {e.GetType().Name}");
            return [];
        }
    }

    /// <summary>A number as a person writes it. A year has no gap in it.</summary>
    private static string Figure(double number) =>
        Math.Abs(number) < 10_000 ? number.ToString("0.##", CultureInfo.InvariantCulture) : number.ToString("#,0.##", CultureInfo.InvariantCulture).Replace(",", "\u2009");

    private string? WhyNotStart() =>
        _writing.Value ? "The questions are being written." :
        _show.Value.Questions.Count == 0 ? "There are no questions yet." :
        _show.Value.Cast.Count == 0 ? "Somebody has to join first." : null;

    private void Start()
    {
        RequireStage();
        CancellationToken stop;

        lock (_gate)
        {
            if (_show.Value.Phase != Phase.Lobby || WhyNotStart() != null)
            {
                return;
            }

            _show.Value = _show.Value with { Phase = Phase.Intro };
            stop = _run.Token;
        }

        // RunAsync catches what goes wrong itself
        _ = Task.Run(() => RunAsync(stop));
    }

    private async Task RunAsync(CancellationToken stop)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(20), "running a quiz");
            var show = _show.Value;
            await SayAsync(await LineAsync($"The show begins. The topic is «{show.Topic}». Playing: {string.Join(", ", show.Cast.Select(c => $"«{c.Name}»"))}. Welcome them, in the language of the topic and in at most 40 words. Ask no question, because the first one comes right after you.", stop), stop);

            for (var at = 0; at < show.Questions.Count; at++)
            {
                await PlayAsync(at, stop);
            }

            show = Change(stop, s => s with { Phase = Phase.Final });
            Light(new Sign(show.Standings.FirstOrDefault()?.Name ?? "", Sound.Win));
            await SayAsync(await LineAsync($"The show is over. The topic: «{show.Topic}». One of the questions: {show.Questions[0].Ask} The result: {Standings(show)}. Crown the winner and say goodbye, in at most 35 words, in the language that the question is written in.", stop), stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Somebody ended the show or began another one
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The show of room {RoomTag} stopped: {e.GetType().Name}");

            lock (_gate)
            {
                if (!stop.IsCancellationRequested)
                {
                    Change(show => Rules.Again(show, show.Topic) with { Questions = show.Questions });
                    _trouble.Value = "The show stopped. Start it again.";
                }
            }
        }
    }

    private async Task PlayAsync(int at, CancellationToken stop)
    {
        var show = Change(stop, s => Rules.Open(s, at, DateTimeOffset.UtcNow));
        var question = show.Question!;
        Light(new Sign("", Sound.Question));
        // The time runs while the host reads, because everybody can read the question themselves
        var reading = SayAsync(question.Ask.Replace("___", "... something"), stop);
        await WaitForAllAsync(stop);

        IReadOnlyList<Verdict> verdicts = [];

        if (Rules.IsWritten(question.Kind))
        {
            // Nobody answers any more, so everything that was written gets checked before the others see it
            show = Change(stop, s => s with { Phase = Phase.Judge });
            var judging = question.Kind == Kind.Words ? JudgeAsync(show, stop) : Task.FromResult<IReadOnlyList<Verdict>>([]);
            var written = show.Answers.ToList();
            var fits = await ScreenAsync([.. written.Select(a => a.Value.Text)], question.Kind == Kind.Bluff ? "false answers that people wrote to fool each other in a bluffing round" : "answers that people wrote to a playful task", stop);
            Change(stop, s => Rules.Screen(s, written.Select((a, i) => (a.Key, Fit: fits[i])).ToDictionary(a => a.Key, a => a.Fit)));
            verdicts = await judging;
        }

        if (question.Kind == Kind.Bluff)
        {
            Change(stop, s => Rules.Mix(s, DateTimeOffset.UtcNow, Random.Shared));
            Light(new Sign("", Sound.Question));
            await WaitForAllAsync(stop);
        }

        Audio.Stop(MediaTargets.To(StageIds()), "speech");
        await reading;
        show = Change(stop, s => Rules.Reveal(s, verdicts));
        // The wall has room for a short answer only, and a long one is on the board
        Light(new Sign(question.Truth.Length <= 12 ? question.Truth : "", Sound.Reveal));
        var shown = Task.Delay(ShortestReveal, stop);
        await SayAsync(await LineAsync(ReportOf(show), stop), stop);
        await shown;
    }

    private async Task WaitForAllAsync(CancellationToken stop)
    {
        while (DateTimeOffset.UtcNow < _show.Value.Ends && !Rules.IsEveryoneDone(_show.Value, app.Clients.Select(c => c.UserId).ToHashSet()))
        {
            await Task.Delay(150, stop);
        }
    }

    private async Task<IReadOnlyList<Verdict>> JudgeAsync(Show show, CancellationToken stop)
    {
        var answers = show.Answers.ToList();

        if (answers.Count == 0)
        {
            return [];
        }

        try
        {
            var judged = await Emerge.Run<Judged>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = Script.Host;
                pass.Command = $"Judge the answers to this task: {show.Question!.Ask}\n\n{string.Join("\n", answers.Select((a, i) => $"{i}. «{show.Find(a.Key)?.Name}»: «{a.Value.Text}»"))}";
                pass.ReasoningEffort = ReasoningEffort.None;
            }).AsTask().WaitAsync(TimeSpan.FromSeconds(20), stop);
            var verdicts = judged.Answers.Where(a => a.Id >= 0 && a.Id < answers.Count).DistinctBy(a => a.Id).Select(a => new Verdict(answers[a.Id].Key, a.Points, Rules.Clean(a.Comment, 80))).ToList();
            // The comments go on the big screen, so they are checked like everything else an AI wrote. Without them the points still count
            var areFit = await ModerateAsync(string.Join("\n", verdicts.Select(v => v.Comment)), stop) == true;
            return areFit ? verdicts : [.. verdicts.Select(v => v with { Comment = "" })];
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"The answers in room {RoomTag} could not be judged, so everyone got the same: {e.GetType().Name}");
            return [.. answers.Select(a => new Verdict(a.Key, Rules.PointsUnjudged, "The judge blew a fuse. Same for all!"))];
        }
    }

    /// <summary>What happened in the question, for the host to talk about. Each result is spelled out, because a quick model gets it wrong when it has to work it out.</summary>
    private static string ReportOf(Show show)
    {
        var question = show.Question!;
        var report = new StringBuilder($"The question was: {question.Ask}\n");

        if (question.Truth.Length > 0)
        {
            report.AppendLine($"The right answer: {question.Truth}. {question.Fact}");
        }

        foreach (var who in show.Cast)
        {
            report.AppendLine($"- «{who.Name}» {ResultOf(show, question, who)}. {who.Gained} points");
        }

        if (show.Standings.Count > 0)
        {
            report.AppendLine($"In the lead now: {string.Join(" & ", show.Standings.TakeWhile(c => show.PlaceOf(c) == 1).Select(c => $"«{c.Name}»"))} with {show.Standings[0].Score} points.");
        }

        report.Append("Say the right answer, if there is one, and react, in at most 28 words. Don't announce the next question and don't list scores. ");
        report.Append("Every word is in the language that the question is written in, names apart.");
        return report.ToString();
    }

    private static string ResultOf(Show show, Question question, Contestant who)
    {
        string Names(IEnumerable<string> ids) => string.Join(" and ", ids.Select(show.Find).OfType<Contestant>().Select(c => $"«{c.Name}»"));

        if (question.Kind == Kind.Bluff)
        {
            var fooled = show.Claims.SelectMany((c, i) => c.By.Contains(who.Id) ? Rules.FooledBy(show, i) : []).ToList();
            var bluffed = !show.Answers.ContainsKey(who.Id) ? "wrote no bluff" :
                Rules.Shown(show, who.Id) is { } bluff ? $"bluffed «{bluff}», which {(fooled.Count > 0 ? $"fooled {Names(fooled)}" : "fooled nobody")}" : "wrote a bluff that was left out";
            var chose = !show.Picks.TryGetValue(who.Id, out var pick) ? "chose nothing" :
                show.Claims[pick].IsTrue ? "found the truth" :
                show.Claims[pick].By.Count > 0 ? $"was fooled by the bluff of {Names(show.Claims[pick].By)}, «{show.Claims[pick].Text}»" : $"fell for «{show.Claims[pick].Text}»";
            return $"{bluffed}, and {chose}";
        }

        if (!show.Answers.TryGetValue(who.Id, out var answer))
        {
            return "did not answer";
        }

        // The host gets only the number of a guess, and only those written answers that passed the check
        return question.Kind switch
        {
            Kind.Choice => $"answered «{answer.Text}», {(answer.Text == question.Truth ? "right" : "wrong")}",
            Kind.Number => $"answered {Figure(answer.Number)}" + (answer.Number == question.Number ? ", exactly right" : who.Gained > 0 ? $", off by {Figure(Math.Abs(answer.Number - question.Number))}" : ", hopelessly far off"),
            _ => Rules.Shown(show, who.Id) is { } words ? $"answered «{words}»" : "wrote an answer that was left out",
        };
    }

    private static string Winners(Show show) => string.Join(" & ", show.Standings.TakeWhile(c => show.PlaceOf(c) == 1).Select(c => c.Name));

    private static string Standings(Show show) => string.Join(", ", show.Standings.Select(c => $"«{c.Name}» {c.Score}"));

    /// <returns>The host's line, or nothing when none came in time. The show doesn't stop for a joke.</returns>
    private async Task<string> LineAsync(string about, CancellationToken stop)
    {
        try
        {
            var line = await Emerge.Run<Spoken>(LLMModel.Grok420NonReasoning, pass =>
            {
                pass.SystemPrompt = Script.Host;
                pass.Command = about;
            }).AsTask().WaitAsync(TimeSpan.FromSeconds(12), stop);
            var say = line.Say.Trim();

            // The line is said aloud about people in the room, so it is checked first. A line that is unfit or that nobody could check is not said
            if (say.Length > 0 && await ModerateAsync(say, stop) != true)
            {
                Log.Instance.Warning($"A line of the host in room {RoomTag} was left out, because it did not pass the check");
                return "";
            }

            return say;
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"Could not write the host's line for room {RoomTag}: {e.GetType().Name}");
            return "";
        }
    }

    private int[] StageIds() => [.. app.Clients.Where(IsStage).Select(c => c.SessionId)];

    private bool IsStage(IClient<ClientParameters> client) => client.Parameters.Stage is { Length: > 0 } && client.UserId == _host.Value;

    /// <summary>Says a line on the big screens and returns when it has been said.</summary>
    private async Task SayAsync(string words, CancellationToken stop)
    {
        _said.Value = words;
        var stages = StageIds();

        if (words.Length == 0 || stages.Length == 0)
        {
            return;
        }

        var line = Audio.Speak(MediaTargets.To(stages), words, new SpeechOptions
        {
            Model = SpeechGeneratorModel.Gemini38FlashLiteTts,
            Voice = "Puck",
            Instructions = Script.VoiceHow,
        }, new PlayOptions { Analyzers = [_lips] });

        try
        {
            if (await line.Completion.WaitAsync(LongestLine, stop) == AudioPlaybackOutcome.Failed)
            {
                Log.Instance.Warning($"Could not speak the host's line in room {RoomTag}: {line.Error?.GetType().Name}");
                // The words are on the screen, so there has to be time to read them
                await Task.Delay(TimeSpan.FromSeconds(3), stop);
            }
        }
        catch (TimeoutException)
        {
            Log.Instance.Warning($"The host of room {RoomTag} talked too long and was cut off");
            Audio.Stop(MediaTargets.To(stages), "speech");
        }
        catch (OperationCanceledException)
        {
            Audio.Stop(MediaTargets.To(stages), "speech");
            throw;
        }
    }
}

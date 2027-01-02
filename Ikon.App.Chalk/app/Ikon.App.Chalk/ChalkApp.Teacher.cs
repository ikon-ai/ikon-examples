// The AI that writes the lessons and the answers. It writes words and drawings, and plain code decides what is good enough for the board.
public partial class ChalkApp
{
    private const LLMModel Writer = LLMModel.Gpt63Astra;

    // Read the facts of every step before it is taught. The second one, another company's, is asked too when the first is late or fails
    private static readonly LLMModel[] Checkers = [LLMModel.Gemini38Flash, LLMModel.Gpt54Mini];

    // Says something within a few seconds, while the lesson is still being written
    private const LLMModel Opener = LLMModel.Gemini38Flash;

    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LongestOpening = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan LongestChecking = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LateChecking = TimeSpan.FromSeconds(2.5);

    public sealed class Written
    {
        [Description("Empty, unless the subject is not for here: then one kind sentence that says so and names a subject to explain instead")]
        public string Refusal { get; set; } = "";

        [Description("The language of everything you write, as a code such as en, fi or ja")]
        public string Language { get; set; } = "";

        [Description("The question in at most 7 words, as somebody would ask it")]
        public string Title { get; set; } = "";

        [Description("3 or 4 steps")]
        public List<StepDraft> Steps { get; set; } = [];

        [Description("One sentence on the most important thing that is simplified, or empty")]
        public string Simplified { get; set; } = "";

        [Description("What you say some days later, before the learner does the last goal again: one short sentence that reminds of the subject and gives nothing away")]
        public string Later { get; set; } = "";
    }

    public sealed class Opened
    {
        [Description("Empty, unless the subject is not for here")]
        public string Refusal { get; set; } = "";

        [Description("The language of Say, as a code such as en, fi or ja")]
        public string Language { get; set; } = "";

        [Description("What you say, with the marks of the pictures")]
        public string Say { get; set; } = "";
    }

    public sealed class Answered
    {
        [Description("True when this is a new subject that needs a lesson of its own. The steps are then empty")]
        public bool IsNewSubject { get; set; }

        [Description("Empty, unless the subject is not for here: then one kind sentence that says so")]
        public string Refusal { get; set; } = "";

        [Description("The learner's level, when they said their age or level, as one of: 6 to 8, 9 to 12, 13 to 17, Adult. Otherwise empty")]
        public string Level { get; set; } = "";

        [Description("The language of the steps, as a code such as en, fi or ja")]
        public string Language { get; set; } = "";

        [Description("1 or 2 steps without goals")]
        public List<StepDraft> Steps { get; set; } = [];
    }

    public sealed class Verdict
    {
        [Description("Only the sentences that say something false. Empty when everything is right")]
        public List<False> False { get; set; } = [];
    }

    public sealed class False
    {
        [Description("The number of the sentence")]
        public int Number { get; set; }

        [Description("What is false in it, in at most 12 words")]
        public string Why { get; set; } = "";

        [Description("The whole sentence put right in its own language, with its marks kept. Empty when it can't be put right")]
        public string Right { get; set; } = "";
    }

    /// <summary>What somebody types or says. It can come at any moment, and the teacher stops for it.</summary>
    private void Ask(string words)
    {
        words = Steps.Clean(words);

        if (words.Length == 0)
        {
            return;
        }

        var userId = ReactiveScope.UserId;
        var ring = _ring.Value;
        _ring.Value = [];

        if (_course is { } course && _drawing.Value.Scene is { } scene && _phase.Value != Phase.Home)
        {
            Use(userId, a => a.WhyNotQuestion(), a => a with { Questions = a.Questions + 1 });
            var isDone = _phase.Value == Phase.Done;
            Begin(Phase.Thinking, stop => AnswerAsync(course, scene, words, ring, userId, isDone, stop));
        }
        else
        {
            UseLesson(userId);
            Begin(Phase.Thinking, stop => WriteAsync(words, userId, stop));
        }
    }

    private void UseLesson(string userId) => Use(userId, a => a.WhyNotLesson(), a => a with { Lessons = a.Lessons + 1 });

    /// <exception cref="UserException">The person has had enough of it today.</exception>
    private void Use(string userId, Func<Allowance, string?> whyNot, Func<Allowance, Allowance> use)
    {
        var used = _used.ValueFor(userId) ?? new Used(0, 0, 0);
        var now = new Allowance(DateOnly.FromDayNumber(used.Day), used.Lessons, used.Questions).On(DateOnly.FromDateTime(DateTime.UtcNow));

        if (whyNot(now) is { } reason)
        {
            throw new UserException(reason);
        }

        now = use(now);
        _used.SetFor(userId, new Used(now.Day.DayNumber, now.Lessons, now.Questions));
    }

    private async Task WriteAsync(string question, string userId, CancellationToken stop)
    {
        var course = new Course { Language = "en" };
        (_course, _title.Value, _lessonId.Value, _note.Value) = (course, "", null, "");
        _drawing.Value = new Drawing(_drawing.Value.Number + 1, null, new HashSet<string>());
        using var writing = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        var checking = ShowQuestionAsync(course, question);
        WriteLessonAsync(course, question, checking, _level.Value, userId, writing.Token).ObserveInBackground();
        var (opening, refusal) = await OpeningAsync(question, stop);

        if (refusal.Length > 0 || await checking == false)
        {
            await writing.CancelAsync();
            await RefuseAsync(refusal, userId);
            return;
        }

        if (opening != null)
        {
            await TeachStepAsync(new Course { Language = course.Language }, opening, stop);
        }

        await TeachAsync(course, stop);
    }

    /// <summary>Everybody at the board sees the question, so it is shown only after a check.</summary>
    /// <returns>Null when nobody could check it. The lesson goes on without showing the question, because its own words are checked too.</returns>
    private async Task<bool?> ShowQuestionAsync(Course course, string question)
    {
        var isFit = await IsFitAsync(question);

        if (isFit == true && _course == course && _title.Value.Length == 0)
        {
            _title.Value = question;
        }

        return isFit;
    }

    /// <summary>A few words to begin with. A lesson goes well without them, so it never waits for them for long.</summary>
    private async Task<(Prepared? Opening, string Refusal)> OpeningAsync(string question, CancellationToken stop)
    {
        try
        {
            var opened = await Emerge.Run<Opened>(Opener, pass =>
            {
                pass.SystemPrompt = _opener;
                pass.Command = $"The learner's level: {_level.Value}\n\nThe question: «{question}»";
                pass.ReasoningEffort = ReasoningEffort.Minimal;
                pass.MaxWallTime = LongestOpening;
            }, stop);

            if (opened.Refusal.Trim().Length > 0 || opened.Say.Trim().Length == 0)
            {
                return (null, opened.Refusal.Trim());
            }

            var marked = PictureMark().Matches(opened.Say).Select(m => m.Groups[1].Value).Distinct();
            var scene = Scene.Opening(question, marked);
            var opening = Ready(new Step("", opened.Say.Trim()));
            var step = await CheckAsync(opening, "opening");
            return (step == null ? null : step == opening.Step ? opening : Ready(step), "");

            Prepared Ready(Step step)
            {
                var script = Script.Read(step.Say, scene, scene.Start, []);
                return new Prepared(step, scene, new HashSet<string>(), true, script, VoiceAsync(script.Text, opened.Language, null, "opening"), null, null);
            }
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"The opening at board {Room} was left out: {e.Message}");
            return (null, "");
        }
    }

    [GeneratedRegex(@"\[(\w+)\]")]
    private static partial Regex PictureMark();

    /// <summary>Writes a lesson. Each step goes to the teacher as soon as it is written and checked, while the next one is being written.</summary>
    private async Task WriteLessonAsync(Course course, string question, Task<bool?> checking, string level, string userId, CancellationToken stop)
    {
        var id = RandomNumberGenerator.GetString(Letters, 16);
        var place = new Place($"{Library.FolderOf(userId)}/{id}", _library.Now);
        var steps = new List<Step>();

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(3), "writing a lesson");
            var clock = Stopwatch.StartNew();
            var (text, taken, first) = (new StringBuilder(), 0, 0.0);
            Written? written = null;

            await foreach (var happened in Emerge.Run<Written>(Writer, pass =>
            {
                pass.SystemPrompt = _teacher;
                pass.Command = $"The learner's level: {level}\n\nThe question: «{question}»\n\nThe puzzle has been named already, so begin with what is behind it.";
                pass.ReasoningEffort = ReasoningEffort.Low;
                pass.MaxWallTime = LongestWriting;
            }, stop))
            {
                if (happened is ModelText<Written> part)
                {
                    text.Append(part.Text);
                    var drafts = Draft.Whole<StepDraft>(text.ToString(), "Steps");

                    for (; taken < drafts.Count && taken < Steps.Most; taken++)
                    {
                        first = taken == 0 ? clock.Elapsed.TotalSeconds : first;
                        course.Language = Draft.Field(text.ToString(), "Language") is { Length: > 0 } language ? language : "en";
                        await TakeAsync(drafts[taken]);
                    }
                }
                else if (happened is Completed<Written> { HasResult: true } done)
                {
                    written = done.Result;
                }
            }

            foreach (var draft in (written?.Steps ?? []).Skip(taken).Take(Steps.Most - taken))
            {
                await TakeAsync(draft);
            }

            if (written is { Refusal: { Length: > 0 } refusal })
            {
                if (_course == course)
                {
                    await RefuseAsync(refusal, userId);
                }

                return;
            }

            if (written == null || steps.Count == 0)
            {
                throw new InvalidOperationException($"There was no usable step in the answer: {text.Length} characters");
            }

            // These can be done without, so they are left out when anything is wrong with them
            var (title, simplified, later) = (Steps.Clean(written.Title, 80), Steps.Clean(written.Simplified, 200), Steps.Clean(written.Later, 200));
            var isFit = IsFitAsync(title);
            var isRight = $"{simplified} {later}".Trim() is { Length: > 0 } rest && await IsRightAsync(rest, id);
            (simplified, later) = isRight ? (simplified, later) : ("", "");
            title = title.Length > 0 && await isFit == true ? title : await checking == true ? Steps.Clean(question, 80) : "A lesson";
            course.Simplified = simplified;
            var lesson = new Lesson(id, place.Folder, title, course.Language, level, simplified, later, steps);
            Log.Instance.Info($"Wrote lesson {id} for user {userId} in {clock.Elapsed.TotalSeconds:0.0} s, the first step after {first:0.0} s: {steps.Count} steps, {steps.Count(s => s.HasGoal)} goals, drawings {string.Join(", ", steps.Where(s => s.Board.Length > 0).Select(s => s.Board.Split([' ', '\n'])[0]))}");
            course.Finish();

            if (await KeepAsync(lesson, userId, place.Since) && _course == course)
            {
                (_title.Value, _lessonId.Value) = (lesson.Title, lesson.Id);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The question was refused, or the app is closing
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Lesson {id} for user {userId} broke off after {steps.Count} steps: {e}");
            // What has been written can still be taught
            course.Finish(steps.Count == 0 ? e : null);
        }

        async Task TakeAsync(StepDraft draft)
        {
            var before = course.Last;

            if (await AcceptAsync(draft, before?.After, id) is not { } step)
            {
                return;
            }

            var prepared = Prepare(step, before, course.Language);

            if (await CheckAsync(prepared, id) is not { } right)
            {
                return;
            }

            if (right != step)
            {
                prepared = Prepare(right, before, course.Language);
            }

            KeepVoicesAsync(prepared, place, $"{steps.Count}").ObserveInBackground();
            steps.Add(right);
            course.Add(prepared);
        }
    }

    /// <param name="why">What the AI says about it, which is shown only when it has been checked. May be empty.</param>
    private async Task RefuseAsync(string why, string userId)
    {
        why = Steps.Clean(why, 240);
        var isFit = why.Length > 0 && await IsFitAsync(why) == true;
        Log.Instance.Info($"Refused a question of user {userId}");
        GoHome();
        _problem.Value = isFit ? why : "That isn't for this board. Ask about something else.";
    }

    /// <summary>Makes a step out of what the AI wrote. A drawing that can't be made goes back to the AI once.</summary>
    /// <returns>The step, or null when it is no use. The lesson then goes on without it.</returns>
    private async Task<Step?> AcceptAsync(StepDraft draft, Scene? before, string id)
    {
        for (var attempt = 1; ; attempt++)
        {
            string reason;

            try
            {
                var step = Steps.Accept(draft, before, out var problem);

                if (problem != null)
                {
                    Log.Instance.Info($"A goal of lesson {id} was left out, because it can't be used");
                }

                return step;
            }
            catch (FormatException e)
            {
                reason = e.Message;
                Log.Instance.Info($"A step of lesson {id} can't be drawn on try {attempt}");
            }

            if (attempt == 2)
            {
                return null;
            }

            try
            {
                draft = await Emerge.Run<StepDraft>(Writer, pass =>
                {
                    pass.SystemPrompt = _teacher;
                    pass.Command = $"This step of a lesson can't be drawn. {reason}.\nWrite the same step again with that mended.\n\n{JsonSerializer.Serialize(draft)}";
                    pass.ReasoningEffort = ReasoningEffort.Low;
                    pass.MaxWallTime = TimeSpan.FromSeconds(20);
                });
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"A step of lesson {id} could not be mended: {e.Message}");
                return null;
            }
        }
    }

    /// <summary>A second pair of eyes on a step, while its voices are already being made. Nothing is taught before it is through.</summary>
    /// <returns>The step without what is false. Null when nothing of it can be taught.</returns>
    private async Task<Step?> CheckAsync(Prepared step, string id)
    {
        var clock = Stopwatch.StartNew();
        var sentences = Facts.Sentences(step.Step);
        var fitting = IsFitAsync(string.Join('\n', sentences));
        var numbers = string.Join(", ", step.Scene.Work(step.Script.End).Where(n => n.Key != "t").Select(n => $"{n.Key} = {Script.Spoken(n.Value)}"));
        var slips = await SlipsAsync($"The drawing:\n{step.Scene.Block} {step.Scene.Title}, with {numbers} after the words", sentences, id);

        if (await fitting != true)
        {
            Log.Instance.Warning($"A step of lesson {id} was left out, because it isn't fit for everybody or could not be checked");
            return null;
        }

        var right = slips == null ? Facts.Unchecked(step.Step) : Facts.Mend(step.Step, slips);
        Log.Instance.Info($"Checked a step of lesson {id} in {clock.Elapsed.TotalSeconds:0.0} s: {(slips == null ? "nobody could, so it says less" : $"{slips.Count} false of {sentences.Count} sentences")}{(right == null ? ", and nothing of it was left" : "")}");
        return right;
    }

    private async Task<bool> IsRightAsync(string text, string id)
    {
        var fitting = IsFitAsync(text);
        return await SlipsAsync("", Facts.Sentences(new Step("", text)), id) is { Count: 0 } && await fitting == true;
    }

    /// <returns>The false sentences, or null when nobody could check them.</returns>
    private static async Task<IReadOnlyList<Slip>?> SlipsAsync(string drawing, IReadOnlyList<string> sentences, string id)
    {
        var first = FindSlipsAsync(Checkers[0], drawing, sentences);
        await Task.WhenAny(first, Task.Delay(LateChecking));
        var asked = first.IsCompletedSuccessfully ? [first] : new[] { first, FindSlipsAsync(Checkers[1], drawing, sentences) };

        await foreach (var done in Task.WhenEach(asked))
        {
            try
            {
                return await done;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"A model could not check something of lesson {id}: {e.Message}");
            }
        }

        return null;
    }

    private static async Task<IReadOnlyList<Slip>> FindSlipsAsync(LLMModel checker, string drawing, IReadOnlyList<string> sentences)
    {
        var verdict = await Emerge.Run<Verdict>(checker, pass =>
        {
            pass.SystemPrompt = """
                You check what a teacher is about to say in front of a class. Report only sentences that say something false about the world: a wrong fact, number, date or cause.
                A simplification that a good teacher would make for this age is right. So is a missing detail, and so is the style. The drawing is right too, and so is everything that is said about it. When in doubt, it is right.
                When you put a sentence right, change only the words that are wrong. Marks in square brackets and names in curly brackets belong to the drawing: keep every one of them where it is.
                """;
            pass.Command = $"{drawing}\n\nWhat the teacher says, sentence by sentence:\n{string.Join('\n', sentences.Select((s, i) => $"{i + 1}. {s}"))}".Trim();
            pass.ReasoningEffort = ReasoningEffort.Minimal;
            pass.MaxWallTime = LongestChecking;
        }).AsTask().WaitAsync(LongestChecking);
        return [.. verdict.False.Select(f => new Slip(f.Number, f.Right))];
    }

    /// <returns>Whether something is fit for everybody, or null when nobody could check it.</returns>
    private static async Task<bool?> IsFitAsync(string text)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(TimeSpan.FromSeconds(4));
                return Facts.IsFit(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check some words failed: {e.Message}");
            }
        }

        return null;
    }

    /// <summary>Answers on the same board and then goes on with the lesson.</summary>
    private async Task AnswerAsync(Course course, Scene scene, string words, IReadOnlyList<string> ring, string userId, bool isDone, CancellationToken stop)
    {
        var here = scene.From(Numbers());
        var step = isDone ? course.Last : await course.StepAsync(course.At, stop);
        Answered answer;

        try
        {
            answer = await Emerge.Run<Answered>(Writer, pass =>
            {
                pass.SystemPrompt = _teacher;
                pass.Command = $"""
                    The learner interrupts your lesson. Answer them in one short step, or two when it needs another drawing. At most 45 words in a step, no goals. Then the lesson goes on by itself, so don't announce that.
                    Leave "Board" empty to use the drawing that is on the board, and point at its parts and change its numbers with marks. When they don't understand, explain it in quite another way, with another example or another drawing and simpler words.
                    A question that has nothing to do with this lesson is a new subject.

                    The learner's level: {_level.Value}
                    The lesson's language: {course.Language}. Answer in the language of the learner's words.
                    The lesson: {_title.Value}
                    On the board: {here.Block} "{here.Title}" with the parts {string.Join(", ", here.Parts)} and {string.Join(", ", here.Work(here.Start).Where(n => n.Key != "t").Select(n => $"{n.Key} = {Script.Spoken(n.Value)}"))}
                    You were saying: {step?.Words}
                    {(ring.Count > 0 ? $"The learner has drawn a ring round: {string.Join(", ", ring)}" : "")}

                    The learner says: «{words}»
                    """;
                pass.ReasoningEffort = ReasoningEffort.Low;
                pass.MaxWallTime = TimeSpan.FromSeconds(25);
            }, stop);
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"A question at board {Room} could not be answered: {e}");
            _problem.Value = "The teacher didn't catch that. Ask again.";
            _phase.Value = isDone ? Phase.Done : Phase.Paused;
            return;
        }

        if (Steps.Levels.Contains(answer.Level))
        {
            _level.Value = answer.Level;
        }

        if (answer.Refusal.Trim().Length > 0)
        {
            var refusal = Steps.Clean(answer.Refusal, 240);
            _problem.Value = await IsFitAsync(refusal) == true ? refusal : "That isn't for this board. Ask about something else.";
        }
        else if (answer.IsNewSubject)
        {
            try
            {
                UseLesson(userId);
                await WriteAsync(words, userId, stop);
                return;
            }
            catch (UserException refused)
            {
                // The lesson on the board goes on
                _problem.Value = refused.Message;
            }
        }

        var id = RandomNumberGenerator.GetString(Letters, 8);
        var before = new Prepared(new Step("", ""), here, _drawing.Value.Shown, false, new Script("", [], here.Start, _drawing.Value.Shown), Task.FromResult(new Voice(null, [], 0)), null, null);

        var language = answer.Language.Trim() is { Length: > 0 } spoken ? spoken : course.Language;

        foreach (var draft in answer.Steps.Take(2))
        {
            draft.Goal = "";

            if (await AcceptAsync(draft, before.After, id) is not { } accepted)
            {
                continue;
            }

            var prepared = Prepare(accepted, before, language);

            if (await CheckAsync(prepared, id) is not { } right)
            {
                _problem.Value = "The teacher isn't sure about that. Ask in another way.";
                continue;
            }

            prepared = right == accepted ? prepared : Prepare(right, before, language);
            await TeachStepAsync(new Course { Language = language }, prepared, stop);
            before = prepared;
        }

        await Task.Delay(Breath, stop);

        if (isDone)
        {
            _phase.Value = Phase.Done;
            return;
        }

        await TeachAsync(course, stop);
    }
}

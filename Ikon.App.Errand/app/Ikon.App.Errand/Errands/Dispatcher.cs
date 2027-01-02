using System.Collections.Immutable;

/// <summary>Sends the runners out and takes in what they bring. One of these runs one errand, and it can take up an errand that was cut off.</summary>
/// <param name="changed">Called with every new state, one at a time.</param>
/// <param name="log">Called with a message about each problem that didn't stop the errand.</param>
public sealed class Dispatcher(Errand start, IMind mind, IWeb web, IKeep keep, TimeProvider clock, Action<Errand> changed, Action<string> log)
{
    /// <summary>What is said to somebody whose words can't be shown to others.</summary>
    public const string Unfit = "That isn't fit to show to others, so the hares can't take it.";

    /// <summary>Why nobody sets out on an errand that was stopped before it was understood.</summary>
    public const string CalledOff = "The errand was called off before the hares set out.";

    private static readonly TimeSpan LongestJob = TimeSpan.FromSeconds(38);

    private readonly Lock _gate = new();
    private readonly List<Task> _secondLooks = [];
    private readonly Dictionary<int, CancellationTokenSource> _jobs = [];
    private Errand _now = start;

    // Ends what the run that is going on now still waits for. Stop cancels it, so nothing of a stopped errand goes on to searches or models
    private CancellationTokenSource? _run;
    private long _mark = clock.GetTimestamp();
    private TaskCompletionSource _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Errand Now
    {
        get
        {
            lock (_gate)
            {
                return _now;
            }
        }
    }

    private Errand Update(Func<Errand, Errand> change)
    {
        lock (_gate)
        {
            // Time only counts while somebody is out
            var spent = _now.Stage is Stage.Running or Stage.Wrapping ? (int)clock.GetElapsedTime(_mark).TotalMilliseconds : 0;
            _mark = clock.GetTimestamp();
            var before = _now with { Spent = _now.Spent + spent };
            _now = change(before);

            // Looking for work and finding none is no news, or RunAsync would never rest
            if (ReferenceEquals(_now, before))
            {
                return _now;
            }

            changed(_now);
            _signal.TrySetResult();
            return _now;
        }
    }

    // ---------- the whole errand ----------

    /// <summary>Goes on until the errand is done, needs an answer or is refused. A cancelled run leaves the errand so that another one can take it up.</summary>
    public async Task RunAsync(CancellationToken stop)
    {
        using var run = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var busy = new Dictionary<int, Task>();

        lock (_gate)
        {
            _run = run;
        }

        try
        {
            await RunAsync(busy, run.Token);
        }
        catch (OperationCanceledException) when (run.IsCancellationRequested && !stop.IsCancellationRequested)
        {
            // Stop has already written how the errand ended
        }
        finally
        {
            lock (_gate)
            {
                _run = null;
            }
        }

        // Nobody may still be writing when the errand is deleted or sent again
        await Task.WhenAll(busy.Values);
        await Task.WhenAll(TakeSecondLooks());
    }

    private async Task RunAsync(Dictionary<int, Task> busy, CancellationToken stop)
    {
        if (Now.Stage == Stage.Briefing)
        {
            await UnderstandAsync(stop);
        }

        if (Now.Stage is not (Stage.Running or Stage.Paused or Stage.Wrapping))
        {
            return;
        }

        Update(Planner.TakeUp);

        while (Now.Stage != Stage.Done)
        {
            stop.ThrowIfCancellationRequested();
            Task news;

            lock (_gate)
            {
                _signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                news = _signal.Task;
            }

            foreach (var runner in busy.Where(b => b.Value.IsCompleted).Select(b => b.Key).ToList())
            {
                busy.Remove(runner);
            }

            if (Now.Stage != Stage.Paused)
            {
                SendOut(busy, stop);
            }

            if (busy.Count == 0 && Now.Stage != Stage.Paused)
            {
                await FinishSecondLooksAsync();

                // What the second looks took away may have to be found again
                if (!HasMoreToDo())
                {
                    await WrapUpAsync(stop);
                }

                continue;
            }

            await Task.WhenAny([.. busy.Values, news]).WaitAsync(stop);
        }
    }

    private void SendOut(Dictionary<int, Task> busy, CancellationToken stop)
    {
        for (var runner = 0; runner < Now.Brief!.Trails.Count; runner++)
        {
            if (busy.ContainsKey(runner))
            {
                continue;
            }

            if (Take(runner) is not { } job && (busy.Count > 0 && !HasEnough() || !HasMoreToDo() || (job = Take(runner)) == null))
            {
                continue;
            }

            busy[runner] = DoAsync(job, stop);
        }
    }

    private bool HasEnough() => Now is { Brief: { } brief } now && now.Options.Count(o => o.Dropped.Length == 0 && Judge.Against(brief, o) == null) >= brief.Wants;

    private bool HasMoreToDo()
    {
        var before = Now.Jobs.Count;
        return Update(e => e.Stage == Stage.Running ? Planner.LookCloser(e) : e).Jobs.Count > before && Planner.NextFor(Now, 0) != null;
    }

    private Job? Take(int runner)
    {
        Job? taken = null;

        Update(e =>
        {
            if (Planner.NextFor(e, runner) is not { } job)
            {
                return e;
            }

            taken = job with { Runner = runner, State = JobState.Doing };
            return e.With(taken);
        });
        return taken;
    }

    private async Task UnderstandAsync(CancellationToken stop)
    {
        var errand = Now;
        var understood = await mind.UnderstandAsync(errand.Wish, errand.Question, errand.Answer, stop);

        if (!await mind.IsFitAsync(WordsOf(understood), stop))
        {
            understood = new Understood(null, Refusal: Unfit);
        }

        // Stopped at the last moment, it stays stopped
        Update(e => e.Stage != Stage.Briefing ? e : understood switch
        {
            { Refusal.Length: > 0 } => e with { Stage = Stage.Refused, Refusal = understood.Refusal },

            // One question at most
            { Question.Length: > 0 } when e.Question.Length == 0 => e with { Stage = Stage.Asking, Question = understood.Question },
            { Brief: { } brief } => Planner.SetOut(e, brief, LinksIn(e.Wish)),
            _ => throw new InvalidOperationException("The errand was not understood"),
        });
    }

    // Friends and whoever gets the replay see these too
    private static string WordsOf(Understood understood) => string.Join('\n', [understood.Refusal, understood.Question, .. understood.Brief is { } brief ? brief.Trails.SelectMany(t => t.Searches.Prepend(t.Task)).Prepend(brief.Title).Concat(WordsOf(brief.Conditions)) : []]);

    private static IEnumerable<string> WordsOf(IEnumerable<Condition> conditions) => conditions.SelectMany(c => new[] { c.Label, c.Ask, c.Words });

    private static IEnumerable<string> LinksIn(string wish) => wish.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(w => w.StartsWith("http", StringComparison.OrdinalIgnoreCase)).Take(4);

    // ---------- what runners do ----------

    private async Task DoAsync(Job job, CancellationToken stop)
    {
        using var timer = new CancellationTokenSource(LongestJob, clock);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop, timer.Token);

        lock (_gate)
        {
            _jobs[job.Id] = end;
        }

        try
        {
            await (job.Kind switch
            {
                JobKind.Search => SearchAsync(job, end.Token),
                JobKind.LookAgain => LookAgainAsync(job, end.Token),
                _ => VisitAsync(job, end.Token),
            });
        }
        catch (Exception) when (stop.IsCancellationRequested)
        {
            // The job stays as it is, and whoever takes up the errand does it again
            return;
        }
        catch (Exception e)
        {
            log($"A runner came back from job {job.Id} ({job.Kind}) of errand {Now.Id} without anything: {e.Message}");

            // Whether its name is fit to show was never found out
            Update(e => e with { Pages = [.. e.Pages.Select(p => p.State == PageState.Visiting && p.Runner == job.Runner ? p with { State = PageState.Closed, Reason = "No answer", IsBarred = true } : p)] });
        }
        finally
        {
            lock (_gate)
            {
                _jobs.Remove(job.Id);
            }
        }

        Update(e => e.With(job with { State = JobState.Done }));
    }

    private async Task SearchAsync(Job job, CancellationToken stop)
    {
        var errand = Update(e => e.Log(StepKind.Search, job.Runner, text: job.What));
        var brief = errand.Brief!;
        var hits = (await web.SearchAsync(job.What, brief.Country, brief.SearchLanguage, stop))
            .Select(h => Address.Clean(h.Url) is { } url ? h with { Url = url } : null).OfType<Hit>()
            .Where(h => Address.IsReadable(h.Url) && !Planner.IsKnown(Now, h.Url)).DistinctBy(h => h.Url).ToList();

        if (hits.Count == 0)
        {
            return;
        }

        var chosen = await mind.ChooseAsync(Now, job, hits, stop);
        var most = job.For.Length > 0 ? 1 : Limits.PagesPerSearch;

        Update(e =>
        {
            var added = 0;

            foreach (var hit in chosen.Where(i => i >= 0 && i < hits.Count).Distinct().Select(i => hits[i]))
            {
                // Another runner may have found the same page meanwhile
                if (added < most && !Planner.IsKnown(e, hit.Url))
                {
                    e = Planner.Add(e, JobKind.Read, job.Runner, hit.Url, job.Focus, job.For, PageText.Clip(PageText.Tidy(hit.Title), 90));
                    added++;
                }
            }

            return e.Log(StepKind.Found, job.Runner, text: $"{added}");
        });
    }

    private async Task VisitAsync(Job job, CancellationToken stop)
    {
        Page? page = null;
        Update(e =>
        {
            page = new Page(e.Pages.Count == 0 ? 1 : e.Pages.Max(p => p.Id) + 1, job.What, "", job.Runner, clock.GetUtcNow());
            return e.With(page).Log(StepKind.Go, job.Runner, page.Id);
        });

        PageText text;

        try
        {
            text = await web.OpenAsync(job.What, stop);
        }
        catch (ClosedException e)
        {
            // Nobody read it, so only its name can be unfit to show
            var closed = page! with { State = PageState.Closed, Reason = e.Message, IsBarred = !await mind.IsFitAsync(NameWords(page!), stop) };
            Update(errand => errand.With(closed).Log(StepKind.Closed, job.Runner, closed.Id, e.Message));
            return;
        }

        // The address that the words came from is the one to show, wherever the runner was sent
        var asked = page!.Url;
        var led = Address.Clean(text.Url) ?? asked;
        page = page with { Url = led, Asked = Address.IsSame(led, asked) ? "" : asked, ReadAt = clock.GetUtcNow() };

        // Hidden words are never read as content, but a page that hides orders isn't one to rely on either
        if (Orders.AreIn(text.Text) || Orders.AreIn(text.Title) || Orders.AreIn(text.Hidden) || text.Links.Any(l => Orders.AreIn(l.Text)))
        {
            Bar(page, job.Runner, "This page gives orders to AI assistants");
            return;
        }

        // A page of an errand that was stopped meanwhile would be written after its files were deleted
        stop.ThrowIfCancellationRequested();
        await keep.WritePageAsync(Now.Id, page.Id, text);
        await LookThroughAsync(job, page, text, stop);
    }

    private async Task LookAgainAsync(Job job, CancellationToken stop)
    {
        if (int.TryParse(job.What, out var id) && Now.PageOf(id) is { } page && await keep.ReadPageAsync(Now.Id, id) is { } text)
        {
            Update(e => e.Log(StepKind.Again, job.Runner, id));
            await LookThroughAsync(job, page, text, stop);
        }
    }

    /// <summary>Throws a page away so that nobody is told its name or sent to it.</summary>
    private void Bar(Page page, int runner, string reason) =>
        Update(e => e.With(page with { State = PageState.Thrown, Reason = reason, Title = "", IsBarred = true }).Log(StepKind.Toss, runner, page.Id, reason));

    // A name like "bad-words.example" is read as words
    private static string NameWords(Page page) => $"{Address.Shown(page.Host)} {Address.Shown(page.Host).Replace('.', ' ').Replace('-', ' ')}";

    private async Task LookThroughAsync(Job job, Page page, PageText text, CancellationToken stop)
    {
        var before = Now;
        var notes = await mind.ReadAsync(before, job, text, stop);

        if (notes.GivesOrders)
        {
            Bar(page, job.Runner, "This page gives orders to AI assistants");
            return;
        }

        // The name of the site is shown on its house, so it is checked with everything else
        var words = string.Join('\n', notes.Found.SelectMany(f => f.Facts.Select(x => $"{x.Label}: {x.Value}. {Around(text, x.Quote)}").Prepend($"{f.Name}. {f.What}. {f.Against}")).Prepend(text.Title).Prepend(NameWords(page)).Append(notes.Useless));

        if (!await mind.IsFitAsync(words, stop))
        {
            Bar(page, job.Runner, "Not fit to show");
            return;
        }

        page = page with { Title = PageText.Clip(text.Title, 120) };

        IReadOnlyList<int> touched = [];
        Update(e =>
        {
            var result = Intake.Take(e, page, text, notes);
            touched = result.Touched;
            e = result.Errand;
            var isAgain = job.Kind == JobKind.LookAgain;

            if (result.Refused > 0)
            {
                log($"{result.Refused} facts from {page.Host} were dropped, because their words aren't on the page");
            }

            foreach (var id in touched)
            {
                var option = e.Options.Find(o => o.Id == id)!;
                e = Judge.Against(e.Brief!, option) is { } against
                    ? e.Log(StepKind.Toss, job.Runner, page.Id, $"{option.Name}: {Judge.Say(against.Condition, against.Verdict)}")
                    : e.Log(StepKind.Note, job.Runner, page.Id, NoteOf(e.Brief!, option, page.Id));
            }

            foreach (var (name, why) in result.Tossed.Take(isAgain ? 0 : 2))
            {
                e = e.Log(StepKind.Toss, job.Runner, page.Id, $"{name}: {why}");
            }

            if (isAgain)
            {
                return e;
            }

            var isUseless = touched.Count == 0;
            var reason = notes.Useless.Length > 0 ? PageText.Clip(PageText.Tidy(notes.Useless), 70) : "Nothing for this errand";

            if (isUseless && result.Tossed.Count == 0)
            {
                e = e.Log(StepKind.Toss, job.Runner, page.Id, reason);
            }

            e = e.With(page with { State = isUseless ? PageState.Thrown : PageState.Read, Reason = isUseless ? reason : "" });

            // The course changed while this page was read
            return e.Turn != before.Turn && !isUseless ? Planner.Add(e, JobKind.LookAgain, job.Runner, $"{page.Id}") : e;
        });

        if (touched.Count > 0)
        {
            lock (_gate)
            {
                _secondLooks.Add(LookTwiceAsync(page.Id, text, CalledHome()));
            }
        }
    }

    private static string Around(PageText text, string quote)
    {
        var (before, words, after) = Quote.Around(text.Text, quote);
        return $"{before} {words} {after}";
    }

    /// <summary>The thing on the slip of paper: the name and what counts most about it.</summary>
    private static string NoteOf(Brief brief, Option option, int page)
    {
        var fact = brief.Conditions.Select(c => Judge.Look(c, option)).Where(v => v is { Met: Met.Yes, Fact: { } f } && f.Page == page).Select(v => v.Fact!).OrderBy(f => f.Number == null).FirstOrDefault()
            ?? option.Facts.Find(f => f.Page == page && f.About == Topic.Price);
        return fact == null ? option.Name : $"{option.Name}: {fact.Value}";
    }

    // ---------- second looks ----------

    /// <summary>Has another model look whether the quotes from a page mean what they were taken for.</summary>
    private async Task LookTwiceAsync(int page, PageText text, CancellationToken stop)
    {
        try
        {
            var errand = Now;
            var open = errand.Options.SelectMany(o => o.Facts.Where(f => f.Page == page && f.Trust == Trust.Quoted).Select(f => (Option: o, Fact: f))).ToList();

            if (open.Count == 0)
            {
                return;
            }

            var claims = open.Select(x =>
            {
                var (before, quote, after) = Quote.Around(text.Text, x.Fact.Quote, 280);
                var condition = errand.Brief!.Conditions.Find(c => c.Id == x.Fact.About);
                return new Claim(x.Option.Name, Intake.KnownBy(errand, x.Option, page), condition?.Ask ?? x.Fact.Label, ValueOf(x.Fact), text.Title, before, quote, after);
            }).ToList();
            var meanings = await mind.CheckAsync(claims, stop);

            Update(e =>
            {
                for (var i = 0; i < open.Count; i++)
                {
                    var meaning = i < meanings.Count ? meanings[i] : Meaning.Unsure;
                    var id = open[i].Fact.Id;

                    if (e.Options.Find(o => o.Facts.Any(f => f.Id == id)) is { } option)
                    {
                        e = e.With(option with
                        {
                            Facts = meaning == Meaning.Other
                                ? option.Facts.RemoveAll(f => f.Id == id)
                                : [.. option.Facts.Select(f => f.Id == id ? f with { Trust = meaning == Meaning.Same ? Trust.Checked : Trust.Guess } : f)],
                        });
                    }
                }

                return e;
            });
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Stop has made guesses of everything that nobody checked
        }
        catch (Exception e)
        {
            // FinishSecondLooksAsync looks at what is left
            log($"The quotes of page {page} of errand {Now.Id} were not checked: {e.Message}");
        }
    }

    /// <summary>Cancelled when the run that is going on now is stopped. Second looks outlive the job that started them, so they can't use its token.</summary>
    private CancellationToken CalledHome()
    {
        lock (_gate)
        {
            return _run?.Token ?? new CancellationToken(canceled: true);
        }
    }

    private Task[] TakeSecondLooks()
    {
        lock (_gate)
        {
            Task[] looks = [.. _secondLooks];
            _secondLooks.Clear();
            return looks;
        }
    }

    private static string ValueOf(Fact fact) => $"{fact.Value}{(fact.Per.Length > 0 ? $" per {fact.Per}" : "")}{(fact.Answer == Answer.Unclear ? "" : fact.Answer == Answer.Yes ? " (yes)" : " (no)")}";

    private async Task FinishSecondLooksAsync()
    {
        await Task.WhenAll(TakeSecondLooks());

        foreach (var page in Judge.Pick(Now).SelectMany(o => o.Facts).Where(f => f.Trust == Trust.Quoted).Select(f => f.Page).Distinct().ToList())
        {
            if (await keep.ReadPageAsync(Now.Id, page) is { } text)
            {
                await LookTwiceAsync(page, text, CalledHome());
            }
        }

        // What nobody could check is a guess
        Update(e => e with { Options = [.. e.Options.Select(o => o with { Facts = [.. o.Facts.Select(f => f.Trust == Trust.Quoted ? f with { Trust = Trust.Guess } : f)] })] });
    }

    // ---------- the end ----------

    private async Task WrapUpAsync(CancellationToken stop)
    {
        var errand = Update(e => e.Stage == Stage.Running ? (e with { Stage = Stage.Wrapping }).Log(StepKind.Home) : e);

        if (errand.Stage != Stage.Wrapping)
        {
            return;
        }

        var picks = Judge.Pick(errand);
        Words? words = null;

        if (picks.Count > 0)
        {
            try
            {
                words = await LastWordsAsync(errand, picks, stop);

                if (!await mind.IsFitAsync($"{words.Summary}\n{string.Join('\n', words.Whys.Values)}\n{words.Message}", stop))
                {
                    words = null;
                }
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                // The choices and their facts speak for themselves
                log($"Errand {errand.Id} was finished without a summary: {e.Message}");
            }
        }

        Update(e => e.Stage != Stage.Wrapping ? e : (e with
        {
            Stage = Stage.Done,
            Handover = new Handover(words?.Summary ?? "", words?.Message ?? ""),
            Options = [.. e.Options.Select(o => o with { Why = words?.Whys.GetValueOrDefault(o.Id) ?? "" })],
        }).Log(StepKind.Done));
    }

    /// <summary>Has the last words written, and once more when the summary was wrong.</summary>
    private async Task<Words> LastWordsAsync(Errand errand, ImmutableList<Option> picks, CancellationToken stop)
    {
        var (words, wrong) = await TryWordsAsync(errand, picks, [], stop);

        if (words.Summary.Length == 0 && wrong.Count > 0)
        {
            (words, _) = await TryWordsAsync(errand, picks, wrong, stop);
        }

        return words;
    }

    /// <summary>Keeps the sentences that have only figures from the facts, and that another model finds to follow from them.</summary>
    private async Task<(Words Words, IReadOnlyList<string> Wrong)> TryWordsAsync(Errand errand, ImmutableList<Option> picks, IReadOnlyList<string> before, CancellationToken stop)
    {
        var written = await mind.WriteAsync(errand, picks, before, stop);
        var words = Sober(errand, picks, written);
        var wrong = written.Summary.Length > 0 && words.Summary.Length == 0 ? new List<string> { $"{written.Summary} (It has a figure that no fact has)" } : [];
        var sentences = words.Whys.Where(w => w.Value.Length > 0).Select(w => (Option: w.Key, Text: w.Value)).Prepend((Option: 0, Text: words.Summary)).Where(s => s.Text.Length > 0).ToList();

        if (sentences.Count == 0)
        {
            return (words, wrong);
        }

        var doubts = await mind.HoldAsync(errand, picks, [.. sentences.Select(s => $"{(picks.Find(p => p.Id == s.Option) ?? picks[0]).Name}: {s.Text}")], stop);
        var kept = sentences.Where((_, i) => i < doubts.Count && doubts[i].Length == 0).ToList();
        wrong.AddRange(sentences.Zip(doubts).Where(s => s.Second.Length > 0).Select(s => $"{s.First.Text} ({s.Second})"));
        return (words with { Summary = kept.Find(s => s.Option == 0).Text ?? "", Whys = kept.Where(s => s.Option != 0).ToDictionary(s => s.Option, s => s.Text) }, wrong);
    }

    /// <summary>Takes out what has a figure that nobody read anywhere, or an address to go to.</summary>
    private static Words Sober(Errand errand, ImmutableList<Option> picks, Words words)
    {
        var asked = $"{errand.Wish} {errand.Answer} {string.Join(' ', errand.Steps.Where(s => s.Kind == StepKind.Steer).Select(s => s.Text))} {string.Join(' ', errand.Brief!.Conditions.Select(c => c.Label))}";
        string Known(Option o) => $"{asked} {o.Name} {string.Join(' ', o.Facts.Select(f => $"{f.Value} {f.Quote}"))} {string.Join(' ', errand.Brief.Conditions.Select(c => Judge.Look(c, o).Working))}";
        var all = string.Join(' ', picks.Select(Known));
        bool IsSober(string text, string known) => Quote.Carries(known, text) && !text.Contains("://", StringComparison.Ordinal) && !text.Contains("www.", StringComparison.OrdinalIgnoreCase);

        return new Words(
            IsSober(words.Summary, Known(picks[0])) ? words.Summary : "",
            words.Whys.Where(w => picks.Find(p => p.Id == w.Key) is { } pick && IsSober(w.Value, Known(pick))).ToDictionary(),
            IsSober(words.Message, all) && !words.Message.Contains('@', StringComparison.Ordinal) ? words.Message : "");
    }

    // ---------- what people do on the way ----------

    /// <summary>The answer to the one question. Run the errand after it.</summary>
    public void Reply(string answer) => Update(e => e.Stage == Stage.Asking ? e with { Answer = answer, Stage = Stage.Briefing } : e);

    public void Pause() => Update(e => e.Stage == Stage.Running ? (e with { Stage = Stage.Paused }).Log(StepKind.Pause) : e);

    public void Resume() => Update(e => e.Stage == Stage.Paused ? (e with { Stage = Stage.Running }).Log(StepKind.Resume) : e);

    /// <summary>Calls everybody home. What was found stays, and nothing more is asked of anybody: no search, no page and no model. An errand that nobody has set out on yet is called off.</summary>
    public void Stop()
    {
        Update(e => e.Stage switch
        {
            Stage.Running or Stage.Paused or Stage.Wrapping => (e with
            {
                Stage = Stage.Done,
                Handover = new Handover("", ""),
                Jobs = [.. e.Jobs.Select(j => j with { State = JobState.Done })],
                Pages = e.Pages.RemoveAll(p => p.State == PageState.Visiting),
                Options = [.. e.Options.Select(o => o with { Facts = [.. o.Facts.Select(f => f.Trust == Trust.Quoted ? f with { Trust = Trust.Guess } : f)] })],
            }).Log(StepKind.Home).Log(StepKind.Done),
            Stage.Briefing or Stage.Asking => e with { Stage = Stage.Refused, Refusal = CalledOff },
            _ => e,
        });

        CancellationTokenSource? run;

        lock (_gate)
        {
            run = _run;
        }

        try
        {
            run?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run has just ended by itself
        }
    }

    private void CancelJobs(Func<int, bool> which)
    {
        List<CancellationTokenSource> all;

        lock (_gate)
        {
            all = [.. _jobs.Where(j => which(j.Key)).Select(j => j.Value)];
        }

        foreach (var job in all)
        {
            try
            {
                job.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // It has just come back by itself
            }
        }
    }

    /// <summary>Changes the course while runners are out, or sends them out again. What was found is judged again and what was read is looked through again.</summary>
    /// <returns>Why it wasn't done, or null.</returns>
    public async Task<string?> SteerAsync(string said, CancellationToken stop)
    {
        var errand = Update(e => e.Log(StepKind.Steer, text: said));
        var change = await mind.ChangeAsync(errand, said, stop);

        if (change.Refusal.Length > 0)
        {
            return change.Refusal;
        }

        if (!await mind.IsFitAsync(string.Join('\n', WordsOf(change.Conditions).Concat(change.Drop.Values).Concat(change.Searches)), stop))
        {
            return Unfit;
        }

        Update(e => Turn(e, change));
        CancelJobs(change.SkipJobs.Contains);
        return null;
    }

    /// <summary>The errand after a change of course.</summary>
    public static Errand Turn(Errand e, Change change)
    {
        var old = e.Brief!.Conditions;
        var isNew = change.Conditions.Where(c => old.Find(o => o.Id == c.Id) is not { } o || o.Ask != c.Ask).ToList();
        var skip = change.SkipJobs.ToHashSet();

        e = e with
        {
            Turn = e.Turn + 1,
            Until = Math.Max(e.Until, e.Spent) + Limits.MoreAfterChange,
            Stage = e.Stage == Stage.Paused ? Stage.Paused : Stage.Running,
            Handover = null,
            Brief = e.Brief with { Conditions = change.Conditions, Avoid = change.Avoid },
            Jobs = [.. e.Jobs.Select(j => skip.Contains(j.Id) ? j with { State = JobState.Done } : j)],
            Options = [.. e.Options.Select(o => change.Drop.TryGetValue(o.Id, out var why) ? o with { Dropped = why } : change.TakeBack.Contains(o.Id) ? o with { Dropped = "" } : o)],
        };

        foreach (var option in e.Options.Where(o => change.Drop.ContainsKey(o.Id)))
        {
            var page = option.Facts.Select(f => f.Page).DefaultIfEmpty(-1).First();
            e = e.Log(StepKind.Toss, e.PageOf(page)?.Runner ?? 0, page, $"{option.Name}: {option.Dropped}");
        }

        var runners = e.Brief!.Trails.Count;
        var next = 0;

        if (isNew.Count > 0)
        {
            var focus = string.Join("; ", isNew.Select(c => c.Ask));
            var pages = Judge.Pick(e with { Brief = e.Brief with { Wants = 6 } }).SelectMany(o => o.Facts).Select(f => f.Page).Distinct().Take(8).ToList();

            foreach (var page in pages)
            {
                e = Planner.Add(e, JobKind.LookAgain, next++ % runners, $"{page}", focus);
            }
        }

        foreach (var option in change.LookCloser.Select(id => e.Options.Find(o => o.Id == id)).OfType<Option>().Take(3))
        {
            e = Planner.LookCloserAt(e, option, [.. e.Brief!.Conditions.Where(c => Judge.Look(c, option).Met == Met.CantTell)], next++ % runners);
        }

        foreach (var words in change.Searches.Take(2))
        {
            e = Planner.Add(e, JobKind.Search, next++ % runners, words);
        }

        return e;
    }

    public Errand Share(string id) => Update(e => e with { ShareId = id });

    /// <summary>The person doesn't want an option, or wants it after all.</summary>
    public void Drop(int optionId, string why) => Update(e => e.Options.Find(o => o.Id == optionId) is not { } option
        ? e
        : why.Length == 0 || option.Facts.IsEmpty
            ? e.With(option with { Dropped = why })
            : e.With(option with { Dropped = why }).Log(StepKind.Toss, e.PageOf(option.Facts[0].Page)?.Runner ?? 0, option.Facts[0].Page, option.Name));

    /// <summary>Sends one runner back to look closer at an option.</summary>
    public void SendBack(int optionId, string focus = "") => Update(e =>
    {
        if (e.Stage is not (Stage.Running or Stage.Paused or Stage.Done) || e.Brief is not { } brief || e.Options.Find(o => o.Id == optionId) is not { } option)
        {
            return e;
        }

        var free = Enumerable.Range(0, brief.Trails.Count).OrderBy(r => e.Jobs.Count(j => j.Runner == r && j.State != JobState.Done)).First();
        var open = brief.Conditions.Where(c => Judge.Look(c, option).Met == Met.CantTell).ToList();
        var after = Planner.LookCloserAt(e, option, open, free, focus);

        // Its own page and a search were tried, so what was read of it is read again with this in mind
        if (after.Jobs.Count == e.Jobs.Count && option.Facts.Count > 0)
        {
            after = Planner.Add(e, JobKind.LookAgain, free, $"{option.Facts[^1].Page}", focus, option.Name);
        }

        return after with
        {
            Turn = e.Turn + 1,
            Until = Math.Max(e.Until, e.Spent + Limits.MoreAfterChange),
            Stage = e.Stage == Stage.Done ? Stage.Running : e.Stage,
        };
    });
}

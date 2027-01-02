/// <summary>What a model writes: a sentence or two about each change, and answers to questions about one change. Code checks every sentence before it is shown.</summary>
public partial class RedlineApp
{
    // Each of these keeps nothing of what it is sent and trains on nothing, on the route named here ('ikon model show <model>', data/ai/ai_models.json in the platform's repository).
    // Never put a model here whose route trains on what people send
    private const LLMModel Reader = LLMModel.Claude45Haiku;
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;

    // Claude on Amazon Bedrock keeps nothing. Claude at Anthropic itself keeps what it is sent for a while, so that route is left out
    private static readonly ModelRegion[] ReaderRegions = [ModelRegion.Eu, ModelRegion.Us];

    private const int LongestQuestion = 300;
    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestHearing = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestTake = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShortestTake = TimeSpan.FromSeconds(0.4);

    /// <summary>A question that is being answered.</summary>
    /// <param name="Token">Which question this is. An answer for an earlier one is dropped.</param>
    private sealed record Asking(object Token, int Change, string Question);

    /// <summary>An answer as the page shows it.</summary>
    /// <param name="Sentences">The sentences that passed the check.</param>
    /// <param name="Refused">How many sentences did not pass, or were more than an answer has.</param>
    /// <param name="IsNone">The model said that the two versions do not answer the question.</param>
    private sealed record Answered(int Change, string Question, IReadOnlyList<string> Sentences, int Refused, bool IsNone);

    /// <summary>One press of the microphone.</summary>
    private sealed class Take(string stream, int rate, int channels)
    {
        public string Stream => stream;
        public int Rate => rate;
        public int Channels => channels;
        public List<float> Samples { get; } = [];
    }

    // The change that the page has picked, by its number, or 0
    private readonly ClientReactive<int> _picked = new(0);
    private readonly ClientReactive<Asking?> _asking = new(null);
    private readonly ClientReactive<Answered?> _answer = new(null);
    private readonly ClientReactive<string> _question = new("");
    private readonly ClientReactive<bool> _isHearing = new(false);

    // One question at a time is answered for a person, and one comparison at a time is explained, whichever of their pages asked
    private readonly Reactive<bool> _isAnswering = new(false);
    private readonly Reactive<bool> _isExplainingAny = new(false);
    private int _answerBusy;
    private int _explainBusy;

    // The comparison that is being explained, by its key, or null
    private volatile string? _explaining;

    private readonly ConcurrentDictionary<int, Take> _takes = new();

    /// <summary>Puts what was written so far on every page of the person that shows this comparison.</summary>
    private void Push(Loaded loaded, Explanations notes, bool isExplaining)
    {
        var json = Sheet.Notes(loaded.Changes, notes);
        var missing = isExplaining ? 0 : Unexplained(loaded, notes);

        foreach (var page in app.Clients)
        {
            if (_shown.ValueFor(page.SessionId) is { IsReader: false, IsSample: false } shown && shown.Key == loaded.Key)
            {
                _shown.SetFor(page.SessionId, shown with { Notes = json, IsExplaining = isExplaining, Missing = missing });
            }
        }
    }

    /// <summary>Has a model write about the changes that have nothing written about them yet, and keeps what passes the check.</summary>
    /// <param name="since">When the comparison began. A deletion after that keeps the result from being saved or shown.</param>
    private async Task ExplainAsync(string userId, Loaded loaded, DateTimeOffset since, Stopwatch clock)
    {
        var have = _notes.GetValueOrDefault(loaded.Key) ?? new Explanations([], false);
        var explainer = new Explainer(loaded.Changes, loaded.Parties) { Left = Math.Max(0, loaded.Changes.Count - Sheet.MostExplained) };

        foreach (var explained in have.All)
        {
            explainer.Keep(explained);
        }

        // "Delete my data" was pressed after the comparison began: nothing of it is counted or sent to the model
        if (_keeping.IsForgottenSince(userId, since) || !_loaded.ContainsKey(loaded.Key))
        {
            return;
        }

        // One thing at a time writes to a comparison: while its link is being made it is not explained, and the other way round
        var hold = _works.Take(loaded.Key);

        if (hold == null || Interlocked.CompareExchange(ref _explainBusy, 1, 0) != 0)
        {
            // Another comparison of this person is being explained. This one says how many changes are waiting, and offers to try again
            _works.Release(loaded.Key, hold);
            Push(loaded, have, isExplaining: false);
            return;
        }

        _explaining = loaded.Key;
        _isExplainingAny.Value = true;

        try
        {
            var todo = loaded.Changes.Take(Sheet.MostExplained).Where(c => !have.All.Any(e => e.Id == c.Id && e.Mark == c.Mark)).ToList();

            if (todo.Count > 0 && await WhyNotAsync(userId, Costly.Comparison) is { } reason)
            {
                foreach (var page in app.Clients.Where(p => _shown.ValueFor(p.SessionId) is { IsReader: false } shown && shown.Key == loaded.Key))
                {
                    _problem.SetFor(page.SessionId, reason);
                }

                todo = [];
            }

            double? first = null;
            var gate = new object();

            // The count took a moment, and the person may have deleted their data in it
            if (_keeping.IsForgottenSince(userId, since))
            {
                return;
            }

            // A few calls side by side, each with some of the changes, so that a long contract is not one long wait
            await Task.WhenAll(Brief.Calls(todo).Select(async call =>
            {
                try
                {
                    await WriteAsync(call, loaded.Parties, claim =>
                    {
                        lock (gate)
                        {
                            if (!_keeping.IsForgottenSince(userId, since) && explainer.Take(claim) is { } taken)
                            {
                                first ??= taken.Refused == null ? clock.Elapsed.TotalSeconds : null;
                                Push(loaded, explainer.Result(false), isExplaining: true);
                            }
                        }
                    });
                }
                catch (Exception e)
                {
                    // The changes of this call stay without a sentence. The page says how many, and offers to try again
                    Log.Instance.Warning($"A call that explains {call.Count} changes for user {userId} failed: {e.GetType().Name}");
                }
            }));

            var notes = explainer.Result(true);

            // "Delete my data" was pressed while the model wrote, so nothing of it is kept or shown
            if (_keeping.IsForgottenSince(userId, since) || !_loaded.ContainsKey(loaded.Key))
            {
                return;
            }

            _notes[loaded.Key] = notes;

            if (loaded.Id.Length > 0)
            {
                try
                {
                    // False when the comparison was deleted in the meantime, here or on another page
                    if (!await SaveNotesAsync(loaded.Id, userId, notes, since).WaitAsync(LongestRead))
                    {
                        _loaded.TryRemove(loaded.Key, out _);
                        _notes.TryRemove(loaded.Key, out _);
                        return;
                    }
                }
                catch (Exception e)
                {
                    // They stay on the page. A page that opens the comparison later is offered to have it explained again
                    Log.Instance.Warning($"The explanations of comparison {Short(loaded.Id)} of user {userId} could not be saved: {e.GetType().Name}");
                }
            }

            Push(loaded, notes, isExplaining: false);

            // Numbers only: how long it took and how much was refused, never a word of a contract or an explanation
            Log.Instance.Debug(FormattableString.Invariant(
                $"Explanations for user {userId}: {todo.Count} changes in {Brief.Calls(todo).Count} calls, first after {first ?? -1:0.00} s, done after {clock.Elapsed.TotalSeconds:0.00} s, {notes.All.Count(e => e.Refused == null)} shown, {notes.RefusedCount} refused"));
        }
        finally
        {
            _explaining = null;
            Interlocked.Exchange(ref _explainBusy, 0);
            _works.Release(loaded.Key, hold);
            _isExplainingAny.Value = false;
            DropUnsaved();

            // Whatever went wrong, no page goes on saying that a model is writing
            if (_loaded.ContainsKey(loaded.Key))
            {
                Push(loaded, _notes.GetValueOrDefault(loaded.Key) ?? explainer.Result(true), isExplaining: false);
            }
        }
    }

    /// <summary>One call to the model. Each change is handed on the moment its lines are whole.</summary>
    private async Task WriteAsync(IReadOnlyList<Change> call, IReadOnlyList<string> parties, Action<Claim> take)
    {
        var (text, taken) = (new StringBuilder(), 0);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        stop.CancelAfter(LongestWriting);

        void Read(bool isEnded)
        {
            foreach (var claim in Draft.Read(text.ToString(), isEnded).Skip(taken))
            {
                taken++;
                take(claim);
            }
        }

        await foreach (var happened in Emerge.Run<string>(Reader, pass =>
        {
            pass.SystemPrompt = Brief.Guide;
            pass.Command = Brief.Of(call, parties);
            pass.ReasoningEffort = ReasoningEffort.None;
            pass.Regions = ReaderRegions;
            pass.MaxWallTime = LongestWriting;
        }, stop.Token))
        {
            switch (happened)
            {
                case ModelText<string> part:
                    text.Append(part.Text);
                    Read(isEnded: false);
                    break;
                case Retry<string>:
                    // The model begins again. What it wrote about a change before stays: each change is taken once
                    taken = 0;
                    text.Clear();
                    break;
                case Completed<string> { HasResult: true } done when text.Length == 0:
                    text.Append(done.Result);
                    break;
            }
        }

        Read(isEnded: true);
    }

    private string? WhyNotExplainAgain(Shown shown) =>
        shown.IsShared ? "Stop sharing first. What a link shows stays as it was checked."
        : shown.IsExplaining || _isExplainingAny.Value ? "The changes are being explained."
        : _works.IsTaken(shown.Key) ? "A link is being made for this comparison."
        : null;

    /// <summary>Asks the model again about the changes that got nothing the first time.</summary>
    private async Task ExplainAgainAsync()
    {
        var userId = ReactiveScope.UserId;

        if (_shown.Value is not { IsReader: false, IsSample: false, Missing: > 0 } shown || !_loaded.TryGetValue(shown.Key, out var loaded))
        {
            return;
        }

        if (WhyNotExplainAgain(shown) is { } whyNot)
        {
            throw new UserException(whyNot);
        }

        _problem.Value = null;
        Push(loaded, _notes.GetValueOrDefault(loaded.Key) ?? new Explanations([], false), isExplaining: true);
        ExplainAsync(userId, loaded, DateTimeOffset.UtcNow, Stopwatch.StartNew()).ObserveInBackground(e => Log.Instance.Error($"Explaining again for user {userId} failed: {e.GetType().Name}"));
    }

    /// <summary>The comparison that a page shows, as the app has it in memory.</summary>
    private Loaded? Find(Shown shown) => shown.Key == SampleKey ? _sample.IsCompletedSuccessfully ? _sample.Result?.Loaded : null : _loaded.GetValueOrDefault(shown.Key);

    private bool TryBeginAnswering()
    {
        if (Interlocked.CompareExchange(ref _answerBusy, 1, 0) != 0)
        {
            return false;
        }

        _isAnswering.Value = true;
        return true;
    }

    private void EndAnswering()
    {
        Interlocked.Exchange(ref _answerBusy, 0);
        _isAnswering.Value = false;
    }

    private static string Tidy(string question)
    {
        var tidy = Regex.Replace(question, @"[\p{C}\s]+", " ").Trim();
        return tidy.Length > LongestQuestion ? tidy[..LongestQuestion] : tidy;
    }

    /// <summary>Picks a change on a page. A question is always about the picked change.</summary>
    private async Task PickAsync(int change)
    {
        if (_picked.Value == change)
        {
            return;
        }

        // A comparison that is still being opened no longer takes the page
        _turns.Begin(ReactiveScope.ClientId);
        (_picked.Value, _asking.Value, _answer.Value, _opening.Value) = (change, null, null, null);
    }

    /// <summary>Asks about the change that the page has picked. The page is free again at once.</summary>
    /// <param name="about">For a question that was spoken: the showing and the change that the page had when the last of its sound arrived. A page that has turned or picked another change since is asked nothing.</param>
    private void Ask(int client, string userId, string question, (object Token, int Change)? about = null)
    {
        question = Tidy(question);

        if (question.Count(char.IsLetter) < 3)
        {
            throw new UserException("Ask a question first.");
        }

        if (_shown.ValueFor(client) is not { IsReader: false } shown || Find(shown) is not { } loaded || (about is { } then && (!ReferenceEquals(then.Token, shown.Token) || then.Change != _picked.ValueFor(client))))
        {
            return;
        }

        if (loaded.Changes.FirstOrDefault(c => c.Id == _picked.ValueFor(client)) is not { } change)
        {
            throw new UserException("Pick a change first.");
        }

        if (!TryBeginAnswering())
        {
            throw new UserException("A question is being answered. Ask the next one when it is done.");
        }

        var asking = new Asking(new object(), change.Id, question);
        _asking.SetFor(client, asking);
        _answer.SetFor(client, null);
        _question.SetFor(client, "");
        _problem.SetFor(client, null);
        AnswerAsync(client, userId, asking, change, shown.Token).ObserveInBackground(e => Log.Instance.Error($"Answering a question of user {userId} failed: {e.GetType().Name}"));
    }

    private bool IsStillAsking(int client, Asking asking) => app.Clients[client] != null && ReferenceEquals(_asking.ValueFor(client), asking);

    /// <param name="showing">The showing that the question was asked on. When the page has turned to another comparison, or the person has deleted their data, nothing goes to the model.</param>
    private async Task AnswerAsync(int client, string userId, Asking asking, Change change, object showing)
    {
        try
        {
            if (await WhyNotAsync(userId, Costly.Question) is { } reason)
            {
                throw new UserException(reason);
            }

            if (!IsStillAsking(client, asking) || !ReferenceEquals(_shown.ValueFor(client)?.Token, showing))
            {
                return;
            }

            var text = new StringBuilder();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            stop.CancelAfter(LongestAnswer);

            await foreach (var happened in Emerge.Run<string>(Reader, pass =>
            {
                pass.SystemPrompt = Brief.AskGuide;
                pass.Command = Brief.Ask(change, asking.Question);
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.Regions = ReaderRegions;
                pass.MaxWallTime = LongestAnswer;
            }, stop.Token))
            {
                switch (happened)
                {
                    case ModelText<string> part:
                        text.Append(part.Text);
                        break;
                    case Retry<string>:
                        text.Clear();
                        break;
                    case Completed<string> { HasResult: true } done when text.Length == 0:
                        text.Append(done.Result);
                        break;
                }
            }

            // Every line is checked like an explanation: against the two versions of this clause, and nothing else. Lines after the third count as refused
            var written = Draft.Sentences(text.ToString());
            var passed = written.Take(3).Where(s => Check.Sentence(s, change.Ground) == null).ToList();
            var isNone = Draft.IsNone(text.ToString());

            // Only the word NONE says that the clause is silent. An empty reply, or one that is not written as asked, is an answer that failed
            if (written.Count == 0 && !isNone)
            {
                throw new UserException("The answer didn't come. Ask again.");
            }

            // The answer belongs to the question that the page is waiting for. A page that has picked another change since gets nothing
            if (IsStillAsking(client, asking))
            {
                _answer.SetFor(client, new Answered(change.Id, asking.Question, passed, written.Count - passed.Count, isNone));
            }
        }
        catch (Exception e)
        {
            if (e is not UserException)
            {
                Log.Instance.Error($"Answering a question of user {userId} failed: {e.GetType().Name}");
            }

            if (IsStillAsking(client, asking))
            {
                _problem.SetFor(client, e is UserException ? e.Message : "The answer didn't come. Ask again.");
            }
        }
        finally
        {
            EndAnswering();

            if (IsStillAsking(client, asking))
            {
                _asking.SetFor(client, null);
            }
        }
    }

    private void ListenToMicrophone()
    {
        Audio.AudioInputStreamBeginAsync += async begun => _takes[begun.ClientSessionId] = new Take(begun.StreamId, begun.SampleRate, begun.ChannelCount);

        Audio.AudioInputFrameAsync += async frame =>
        {
            if (!_takes.TryGetValue(frame.ClientSessionId, out var take) || take.Stream != frame.StreamId)
            {
                return;
            }

            if (frame.IsFirst)
            {
                take.Samples.Clear();
            }

            // A press is heard for half a minute at most. What is said after that is dropped
            if (take.Samples.Count < LongestTake.TotalSeconds * take.Rate * take.Channels)
            {
                take.Samples.AddRange(frame.Samples);
            }

            if (frame.IsLast)
            {
                float[] samples = [.. take.Samples];
                take.Samples.Clear();
                var (client, userId) = (frame.ClientSessionId, frame.UserId);

                // What the question is about is decided now, when the last of its sound is in: the showing and the picked change. Hearing takes a second or two, and the page may turn in it
                var about = (_shown.ValueFor(client)?.Token, _picked.ValueFor(client), DateTimeOffset.UtcNow);

                // The frames have to go on arriving meanwhile
                Task.Run(() => HearAsync(client, userId, samples, take.Rate, take.Channels, about)).ObserveInBackground(e => Log.Instance.Error($"Hearing a question of user {userId} failed: {e.GetType().Name}"));
            }
        };
    }

    /// <summary>Turns one press into words and asks them about the picked change. The sound is not kept.</summary>
    /// <param name="about">The showing, the picked change and the time when the last of the sound arrived.</param>
    private async Task HearAsync(int client, string userId, float[] samples, int rate, int channels, (object? Token, int Change, DateTimeOffset At) about)
    {
        bool IsStillAbout() => app.Clients[client] != null && about.Token != null && _shown.ValueFor(client) is { IsReader: false } shown && ReferenceEquals(shown.Token, about.Token)
            && about.Change != 0 && _picked.ValueFor(client) == about.Change && !_keeping.IsForgottenSince(userId, about.At);

        if (samples.Length < ShortestTake.TotalSeconds * rate * channels || !IsStillAbout())
        {
            return;
        }

        if (_isAnswering.Value)
        {
            _problem.SetFor(client, "A question is being answered. Ask the next one when it is done.");
            return;
        }

        // A recognizer makes words out of silence ("Thank you."). A press without a voice in it is not sent, and not counted
        if (Hearing.IsSilent(samples, rate * channels))
        {
            _problem.SetFor(client, "I didn't hear a question. Hold the button while you talk.");
            return;
        }

        _isHearing.SetFor(client, true);

        try
        {
            if (await WhyNotAsync(userId, Costly.Talk) is { } reason)
            {
                _problem.SetFor(client, reason);
                return;
            }

            var heard = await SpeechRecognizer.RecognizeAsync(samples, rate, Ears, channels, app.StoppingToken).WaitAsync(LongestHearing);

            // The page has turned to another comparison or another change while the question was heard, or the person has deleted their data: the question is about nothing that is there any more
            if (!IsStillAbout())
            {
                return;
            }

            if (heard.Count(char.IsLetter) < 3)
            {
                _problem.SetFor(client, "I didn't hear a question. Hold the button while you talk.");
                return;
            }

            Ask(client, userId, heard, (about.Token!, about.Change));
        }
        catch (UserException e)
        {
            _problem.SetFor(client, e.Message);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A spoken question of user {userId} was not heard: {e.GetType().Name}");
            _problem.SetFor(client, "I couldn't hear that. Try again, or type your question.");
        }
        finally
        {
            if (app.Clients[client] != null)
            {
                _isHearing.SetFor(client, false);
            }
        }
    }
}

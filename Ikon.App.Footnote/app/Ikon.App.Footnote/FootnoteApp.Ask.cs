/// <summary>From a question to an answer: the search, the model, the check of every sentence, the microphone and the voice.</summary>
public partial class FootnoteApp
{
    // Each of these keeps nothing of what it is sent and trains on nothing, on the route named here ('ikon model show <model>', data/ai/ai_models.json in the platform's repository).
    // Never put a model here whose route trains on what people send
    private const LLMModel Reader = LLMModel.Claude45Haiku;
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;
    private const SpeechGeneratorModel Speaker = SpeechGeneratorModel.GoogleChirp3;
    private const string SpeakerVoice = "Aoede";

    // Claude on Amazon Bedrock keeps nothing. Claude at Anthropic itself keeps what it is sent for a while, so that route is left out
    private static readonly ModelRegion[] ReaderRegions = [ModelRegion.Eu, ModelRegion.Us];

    private const int LongestQuestion = Stored.LongestQuestion;
    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan LongestHearing = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestTake = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShortestTake = TimeSpan.FromSeconds(0.4);

    /// <summary>The answer that a page shows.</summary>
    /// <param name="Token">Which question this is. What arrives for an earlier one is dropped.</param>
    /// <param name="Json">The answer as the browser draws it.</param>
    /// <param name="Id">Under which it is saved, or null when it is not: the ready answer, an answer without a sentence, one that is still being written.</param>
    /// <param name="IsReader">The page came by somebody else's link, and shows the quoted words and no document.</param>
    /// <param name="IsNamed">A reader of the link sees the names of the documents, because they passed their check.</param>
    /// <param name="IsUnsaved">The answer could not be saved, so it can't be given a link, and the page says so.</param>
    private sealed record Shown(object Token, Answer Answer, string Json, string? Id, bool IsShared, bool IsReader, bool IsNamed = false, bool IsUnsaved = false);

    /// <summary>One reading aloud. Each press of "Read aloud" is its own, so the end of one does not take the "Stop" of the next away.</summary>
    /// <param name="Answer">The token of the answer that is read.</param>
    private sealed record Reading(object Answer);

    /// <summary>The model's reply could not be read as sentences with quotes, and did not say NONE either.</summary>
    private sealed class NoReplyException() : Exception("The reply of the model could not be read");

    private sealed record Asking(object Token, string Question);

    /// <summary>One press of the microphone.</summary>
    private sealed class Take(string stream, int rate, int channels)
    {
        public string Stream => stream;
        public int Rate => rate;
        public int Channels => channels;
        public List<float> Samples { get; } = [];
    }

    private readonly ClientReactive<Shown?> _answer = new(null);
    private readonly ClientReactive<Asking?> _asking = new(null);
    private readonly ClientReactive<string> _question = new("");

    // The page whose question was heard and is being turned into words
    private readonly ClientReactive<bool> _isHearing = new(false);

    // What is being read aloud to this page
    private readonly ClientReactive<Reading?> _reading = new(null);

    // One question at a time is answered for a person, whichever of their pages asked
    private readonly Reactive<bool> _isAnswering = new(false);
    private int _answerBusy;

    private readonly ConcurrentDictionary<int, Take> _takes = new();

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

    /// <summary>Asks the documents that the page is on. The page is free again at once, and the answer comes sentence by sentence.</summary>
    /// <param name="since">When the question began: now for a typed one, and the end of the press for a spoken one. An answer is not saved when the person deleted their data after that.</param>
    private void Ask(int client, string userId, string question, DateTimeOffset? since = null)
    {
        question = Stored.Question(question);

        if (question.Count(char.IsLetter) < 3)
        {
            throw new UserException("Ask a question first.");
        }

        if (_answer.ValueFor(client) is { IsReader: true })
        {
            return;
        }

        if (!TryBeginAnswering())
        {
            throw new UserException("A question is being answered. Ask the next one when it is done.");
        }

        var asking = new Asking(new object(), question);
        Turn(client);
        _asking.SetFor(client, asking);
        _question.SetFor(client, "");
        _problem.SetFor(client, null);
        Hush(client);
        AnswerAsync(client, userId, asking, _isMine.ValueFor(client), since ?? DateTimeOffset.UtcNow).ObserveInBackground(e => Log.Instance.Error($"Answering a question of user {userId} failed: {e.GetType().Name}"));
    }

    private bool IsStillAsking(int client, Asking asking) => app.Clients[client] != null && ReferenceEquals(_asking.ValueFor(client), asking);

    private void Show(int client, Asking asking, Answer answer, string? id, bool isUnsaved = false)
    {
        if (IsStillAsking(client, asking))
        {
            _answer.SetFor(client, new Shown(asking.Token, answer, JsonSerializer.Serialize(answer, Stored.Json), id, false, false, IsUnsaved: isUnsaved));
        }
    }

    private async Task AnswerAsync(int client, string userId, Asking asking, bool isMine, DateTimeOffset since)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            var shelf = await ShelfAsync(userId, isMine);

            if (shelf.Count == 0)
            {
                throw new UserException("The documents can't be read right now. Try again in a moment.");
            }

            var passages = await Task.Run(() => Search.For(asking.Question, shelf));

            // Nothing in the documents shares a word with the question, so there is nothing to ask a model about. The page says that nothing was found, not that the documents are silent
            if (passages.Count == 0)
            {
                Show(client, asking, Answer.Empty(asking.Question, isUnread: true), null);
                return;
            }

            if (await WhyNotAsync(userId, Costly.Question) is { } reason)
            {
                throw new UserException(reason);
            }

            Show(client, asking, Answer.Empty(asking.Question, isDone: false), null);
            var answer = await WriteAsync(client, userId, asking, passages, shelf, clock);

            // "Delete my data" was pressed while the answer was written, so nothing of it is kept or shown
            if (_keeping.IsForgottenSince(userId, since))
            {
                return;
            }

            string? id = null;

            if (answer.Sentences.Count > 0)
            {
                var own = answer.Notes.Select(n => n.Doc).Where(d => Samples.Of(d) == null).Distinct(StringComparer.Ordinal).ToArray();
                id = NewId();
                var saved = await KeepAsync(userId, since, () => SaveAnswerAsync(id, userId, answer, own, since), $"answer {Short(id)}");

                if (saved is Saved.Forgotten or Saved.Refused)
                {
                    // A document that the answer quotes was deleted meanwhile, or all of the person's data was. Its words are not left on the page either
                    if (IsStillAsking(client, asking) && ReferenceEquals(_answer.ValueFor(client)?.Token, asking.Token))
                    {
                        _answer.SetFor(client, null);
                    }

                    return;
                }

                // An answer that could not be saved is still shown, without the button that gives it a link. The page says so
                id = saved == Saved.Kept ? id : null;
            }

            Show(client, asking, answer, id, isUnsaved: answer.Sentences.Count > 0 && id == null);
        }
        catch (Exception e)
        {
            if (e is NoReplyException or OperationCanceledException)
            {
                // The person is told to ask again, and the next reply is usually whole
                Log.Instance.Warning($"A question of user {userId} got no answer that could be read: {e.GetType().Name}");
            }
            else if (e is not UserException)
            {
                Log.Instance.Error($"Answering a question of user {userId} failed: {e.GetType().Name}");
            }

            if (IsStillAsking(client, asking))
            {
                // What the model had written so far is not left standing as if it were the whole answer. An earlier answer stays
                if (ReferenceEquals(_answer.ValueFor(client)?.Token, asking.Token))
                {
                    _answer.SetFor(client, null);
                }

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

    /// <summary>Has the model write, and checks each sentence as soon as its quote is there. The page gets a sentence the moment it has passed.</summary>
    private async Task<Answer> WriteAsync(int client, string userId, Asking asking, IReadOnlyList<Passage> passages, IReadOnlyList<Indexed> shelf, Stopwatch clock)
    {
        var (checker, text, taken) = (new Checker(asking.Question, passages, shelf), new StringBuilder(), 0);
        double? first = null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        stop.CancelAfter(LongestAnswer);

        void Check(bool isEnded)
        {
            var claims = Draft.Read(text.ToString(), isEnded);

            foreach (var claim in claims.Skip(taken))
            {
                taken++;

                if (checker.Take(claim) == null)
                {
                    first ??= clock.Elapsed.TotalSeconds;
                    Show(client, asking, checker.Answer(isDone: false), null);
                }
            }
        }

        await foreach (var happened in Emerge.Run<string>(Reader, pass =>
        {
            pass.SystemPrompt = Brief.Guide;
            pass.Command = Brief.Of(asking.Question, passages);
            pass.ReasoningEffort = ReasoningEffort.None;
            pass.Regions = ReaderRegions;
            pass.MaxWallTime = LongestAnswer;
        }, stop.Token))
        {
            switch (happened)
            {
                case ModelText<string> part:
                    text.Append(part.Text);
                    Check(isEnded: false);
                    break;
                case Retry<string>:
                    // The model begins again, and what it wrote before does not count
                    (checker, taken, first) = (new Checker(asking.Question, passages, shelf), 0, null);
                    text.Clear();
                    Show(client, asking, Answer.Empty(asking.Question, isDone: false), null);
                    break;
                case Completed<string> { HasResult: true } done when text.Length == 0:
                    text.Append(done.Result);
                    break;
            }
        }

        Check(isEnded: true);

        // Prose, a refusal, an empty reply or one that was cut off before its first quote is no answer. "The documents don't say" is only said when the model said so, or when its sentences were refused
        if (!Draft.IsReadable(text.ToString()))
        {
            throw new NoReplyException();
        }

        var answer = checker.Answer(isDone: true);

        // Numbers only: how long it took and how much was refused, never a word of the question or the answer
        Log.Instance.Debug(FormattableString.Invariant(
            $"An answer for user {userId}: {passages.Count} passages of {passages.Sum(p => p.Chars)} characters, first sentence after {first ?? -1:0.00} s, done after {clock.Elapsed.TotalSeconds:0.00} s, {answer.Sentences.Count} sentences shown, {answer.RefusedCount} refused"));
        return answer;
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

                // The question began when the press ended. Data that is deleted while it is being heard takes the question with it
                var (client, userId, since) = (frame.ClientSessionId, frame.UserId, DateTimeOffset.UtcNow);

                // Hearing takes a second or two, and the frames have to go on arriving
                Task.Run(() => HearAsync(client, userId, samples, take.Rate, take.Channels, since)).ObserveInBackground(e => Log.Instance.Error($"Hearing a question of user {userId} failed: {e.GetType().Name}"));
            }
        };
    }

    /// <summary>Turns one press into words and asks them. The sound is not kept.</summary>
    private async Task HearAsync(int client, string userId, float[] samples, int rate, int channels, DateTimeOffset since)
    {
        if (samples.Length < ShortestTake.TotalSeconds * rate * channels || app.Clients[client] == null || _answer.ValueFor(client) is { IsReader: true })
        {
            return;
        }

        if (_isAnswering.Value)
        {
            _problem.SetFor(client, "A question is being answered. Ask the next one when it is done.");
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

            // Nothing of a question that was spoken before the person deleted their data is asked, shown or saved
            if (app.Clients[client] == null || _keeping.IsForgottenSince(userId, since))
            {
                return;
            }

            if (heard.Count(char.IsLetter) < 3)
            {
                _problem.SetFor(client, "No question was heard. Hold the button while you talk.");
                return;
            }

            Ask(client, userId, heard, since);
        }
        catch (UserException e)
        {
            _problem.SetFor(client, e.Message);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A spoken question of user {userId} was not heard: {e.GetType().Name}");
            _problem.SetFor(client, "Your question couldn't be heard. Try again, or type it.");
        }
        finally
        {
            if (app.Clients[client] != null)
            {
                _isHearing.SetFor(client, false);
            }
        }
    }

    /// <summary>Reads the answer on the page aloud, to that page only. One reading at a time: a second press while one begins does nothing.</summary>
    private async Task ReadAloudAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (_answer.Value is not { Answer: { IsDone: true, Sentences.Count: > 0 } answer } shown || _reading.Value != null)
        {
            return;
        }

        var reading = new Reading(shown.Token);
        _reading.SetFor(client, reading);

        if (await WhyNotAsync(userId, Costly.Voice) is { } reason)
        {
            End(client, reading);
            throw new UserException(reason);
        }

        // The count took a moment. An answer that has left the page meanwhile is not read over the next one, and "Stop" during the count stops it
        if (app.Clients[client] == null || !ReferenceEquals(_reading.ValueFor(client), reading) || !ReferenceEquals(_answer.ValueFor(client)?.Token, shown.Token))
        {
            End(client, reading);
            return;
        }

        SpeakAsync(client, userId, reading, string.Join(" ", answer.Sentences.Select(s => s.Text))).ObserveInBackground(e => Log.Instance.Error($"Reading aloud for user {userId} failed: {e.GetType().Name}"));
    }

    private void End(int client, Reading reading)
    {
        if (app.Clients[client] != null && ReferenceEquals(_reading.ValueFor(client), reading))
        {
            _reading.SetFor(client, null);
        }
    }

    private async Task SpeakAsync(int client, string userId, Reading reading, string words)
    {
        var spoken = Audio.Speak(MediaTargets.To(client), words, new SpeechOptions { Model = Speaker, Voice = SpeakerVoice, Language = "en-US" }, new PlayOptions { Slot = "answer", Mode = AudioMixMode.Replace });
        await spoken.Completion;

        if (app.Clients[client] == null)
        {
            return;
        }

        if (spoken.Error is { } error)
        {
            Log.Instance.Warning($"An answer was not read aloud for user {userId}: {error.GetType().Name}");
            _problem.SetFor(client, "The answer couldn't be read aloud. Try again in a moment.");
        }

        End(client, reading);
    }

    /// <summary>Ends the reading aloud on a page. Whatever takes an answer off a page calls this, so no voice reads on without a "Stop".</summary>
    private void Hush(int client)
    {
        if (_reading.ValueFor(client) != null)
        {
            _reading.SetFor(client, null);
            Audio.Stop(MediaTargets.To(client), "answer");
        }
    }
}

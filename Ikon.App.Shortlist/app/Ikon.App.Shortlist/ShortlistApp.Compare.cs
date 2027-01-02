/// <summary>The comparison: what the person needs, what a model finds in each offer, what the code proves of it, and the questions for suppliers.</summary>
public partial class ShortlistApp
{
    // Each of these keeps nothing of what it is sent and trains on nothing, on the route named here ('ikon model show <model>', data/ai/ai_models.json in the platform's repository).
    // Never put a model here whose route trains on what people send
    private const LLMModel Finder = LLMModel.Claude55Haiku;
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;

    // Claude on Amazon Bedrock keeps nothing. Claude at Anthropic itself keeps what it is sent for a while, so that route is left out
    private static readonly ModelRegion[] FinderRegions = [ModelRegion.Eu, ModelRegion.Us];

    private static readonly TimeSpan LongestFinding = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan LongestDrafting = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan LongestHearing = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestTake = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ShortestTake = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan SaveAfter = TimeSpan.FromSeconds(0.8);

    /// <summary>This many offers are read by the model at the same time.</summary>
    private const int ReadAtOnce = 3;

    /// <summary>The model's reply could not be read as findings.</summary>
    private sealed class NoReplyException() : Exception("The reply of the model could not be read");

    /// <summary>One press of the microphone.</summary>
    private sealed class Take(string stream, int rate, int channels)
    {
        public string Stream => stream;
        public int Rate => rate;
        public int Channels => channels;
        public List<float> Samples { get; } = [];

        /// <summary>When the press began. What was said belongs to that moment: a deletion after it takes the words with it.</summary>
        public DateTimeOffset Since { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>The questions for one supplier.</summary>
    private sealed record Ask(string Offer, IReadOnlyList<string> Questions);

    // The person's comparison. Every change goes through Change or Weigh, gets a number, and is saved a moment later under that number (Rules/Keeping.cs)
    private readonly Latest<Board> _latest = new(Board.Empty, DateTimeOffset.UtcNow);

    // The number of the last change that is known to be in the database
    private long _savedVersion;

    [ServerOnly]
    private readonly Reactive<Drawn?> _mine = new(null);

    // The comparison could not be saved, so the page says so and offers to try again
    private readonly Reactive<bool> _isUnsaved = new(false);

    // The offers that a model is reading now, by id
    private readonly Reactive<IReadOnlyList<string>> _reading = new([]);
    private int _compareBusy;

    // The weights of a page that looks at the ready comparison or at a shared one. They are that page's alone and are never saved
    private readonly ClientReactive<IReadOnlyList<int>?> _weights = new(null);

    // The questions for suppliers that a page asked for, until the table changes
    private readonly ClientReactive<IReadOnlyList<Ask>?> _asked = new(null);
    private readonly ClientReactive<bool> _isAsking = new(false);

    // Whether the model worded the questions that the page has. When it failed, the code's own plain ones are shown, and the page says so
    private readonly ClientReactive<bool> _isAskedByAi = new(true);

    // The reading of each offer by the model, so that deleting the offer or the person's data ends it
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _readingStops = new();

    // What each page said into the microphone is heard one press after the other, so the words arrive in the order they were said
    private readonly ConcurrentDictionary<int, Task> _hearings = new();

    private readonly ConcurrentDictionary<int, Take> _takes = new();

    private Board BoardNow() => _latest.Value;

    /// <summary>Puts a board in memory that was read from the database, or an empty one after a deletion. Nothing is saved.</summary>
    /// <param name="version">The number that the board has in the database. The next change gets a higher one.</param>
    private void Reset(Board board, DateTimeOffset since, long version = 0)
    {
        var now = _latest.Reset(board.Pruned([.. _offers.Value.Select(o => o.Id)]), version, since, next => _mine.Value = Draw(Table.Of(next, _offers.Value)));
        Volatile.Write(ref _savedVersion, now);
    }

    /// <summary>The one way the person's comparison changes. The cells are proven again from the offers, the pages get the new table, and the board is saved a moment later.
    /// The table is made before anything is replaced: a change whose table can't be made changes nothing.</summary>
    /// <param name="since">When what causes the change began. A change that began before the person deleted their data is dropped.</param>
    /// <returns>False when the change was dropped.</returns>
    private bool Change(Func<Board, Board> change, DateTimeOffset since)
    {
        // A comparison that has not been read from the database yet, or could not be, is never written over: the empty board in memory is not the person's comparison
        if (_mineState.Value.Length > 0 || _keeping.IsForgottenSince(UserId, since))
        {
            return false;
        }

        var version = _latest.Change(board => change(board).Pruned([.. _offers.Value.Select(o => o.Id)]), next => _mine.Value = Draw(Table.Of(next, _offers.Value)));
        ClearQuestions();
        SaveSoon(version);
        return true;
    }

    /// <summary>Another weight for one requirement of the person's own comparison. Nothing is proven again: the same cells are ranked under the new weights.</summary>
    private void Weigh(string requirement, int weight)
    {
        if (_mineState.Value.Length > 0 || _mine.Value == null || BoardNow().Requirements.All(r => r.Id != requirement))
        {
            return;
        }

        var version = _latest.Change(
            board => board with { Requirements = [.. board.Requirements.Select(r => r.Id == requirement ? r with { Weight = Math.Clamp(weight, 0, Requirements.MostWeight) } : r)] },
            next =>
            {
                if (_mine.Value is { } drawn)
                {
                    _mine.Value = drawn with { Table = drawn.Table.Weighed([.. next.Requirements.Select(r => r.Weight)]) };
                }
            });
        SaveSoon(version);
    }

    private void SaveSoon(long version) => SaveSoonAsync(version).ObserveInBackground(e => Log.Instance.Error($"The comparison of user {UserId} was not saved: {e.GetType().Name}"));

    /// <summary>Saves the board once it has been still for a moment, so a weight that is dragged is one write and not sixty.</summary>
    private async Task SaveSoonAsync(long version)
    {
        try
        {
            await Task.Delay(SaveAfter, app.StoppingToken);
        }
        catch (OperationCanceledException)
        {
            // The app is stopping: there is no moment to wait for, so the change is saved now
        }

        await SaveNowAsync(version);
    }

    /// <summary>Saves the board for the number of a change, unless a newer change exists, which saves itself and carries this one.</summary>
    private async Task SaveNowAsync(long version)
    {
        var userId = UserId;
        var kept = await _latest.SaveAsync(version, _keeping, userId, (board, number, since) => SaveBoardAsync(userId, board, number, since),
            async attempt =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
                }
                catch (OperationCanceledException)
                {
                    // The app is stopping, so the next attempt is made at once
                }
            }, SaveAttempts,
            (attempt, e) => Log.Instance.Warning($"Attempt {attempt} to save the comparison of user {userId} failed: {e.GetType().Name}"));

        if (kept == Kept.Saved)
        {
            Volatile.Write(ref _savedVersion, version);
        }
        else if (kept == Kept.Failed)
        {
            Log.Instance.Error($"The comparison of user {userId} was not saved after {SaveAttempts} attempts");
        }

        // Not saved, and still the newest: the page says so. "Forgotten" for a comparison that is still on the page means that the database holds a deletion this instance did not hear of,
        // and the page must not look saved then either. The next change, or "Try again", saves the whole board
        if (kept != Kept.Superseded && _latest.Version == version)
        {
            _isUnsaved.Value = kept != Kept.Saved;
        }
    }

    private void SaveAgain() => SaveSoon(_latest.Touch());

    /// <summary>Saves at once what is still waiting to be saved: when the person's last page leaves, and when the app stops.</summary>
    private async Task FlushAsync()
    {
        var version = _latest.Version;

        if (_mineState.Value.Length == 0 && version != Volatile.Read(ref _savedVersion))
        {
            await SaveNowAsync(version);
        }
    }

    private void ClearQuestions()
    {
        foreach (var page in app.Clients)
        {
            if (_view.ValueFor(page.SessionId) == "mine" && _asked.ValueFor(page.SessionId) != null)
            {
                _asked.SetFor(page.SessionId, null);
            }
        }
    }

    /// <summary>A weight was moved on a page: of the person's own comparison, or of a table that is only looked at.</summary>
    private async Task SetWeightAsync(string requirement, int weight)
    {
        if (_view.Value == "mine")
        {
            Weigh(requirement, weight);
            return;
        }

        if (Shown() is { } shown && shown.Table.Requirements.ToList().FindIndex(r => r.Id == requirement) is >= 0 and var index)
        {
            var weights = (_weights.Value ?? [.. shown.Table.Requirements.Select(r => r.Weight)]).ToList();
            weights[index] = Math.Clamp(weight, 0, Requirements.MostWeight);
            _weights.Value = weights;
        }
    }

    /// <summary>The buyer says which of its readings a number has.</summary>
    private async Task PickAsync(string offer, string requirement, int line, int pick)
    {
        if (_view.Value == "mine" && pick is >= 0 and < Prover.MostReadings && line is >= 0 and < Draft.MostClaims)
        {
            Change(board => board.Requirements.Any(r => r.Id == requirement) ? board.WithPick(offer, Prover.PickKey(requirement, line), pick) : board, DateTimeOffset.UtcNow);
        }
    }

    private string? WhyNotCompare()
    {
        var board = BoardNow();
        return _mineState.Value == "failed" ? "Your offers can't be read right now. Press \u201CTry again\u201D first."
            : _mineState.Value.Length > 0 ? "Your offers are still being read."
            : _reading.Value.Count > 0 || Volatile.Read(ref _compareBusy) != 0 ? "The offers are being read."
            : board.Requirements.Count == 0 ? "Say what you need first."
            : _offers.Value.Count < 2 ? "Add at least two offers."
            : _offers.Value.All(o => board.Missing(o.Id).Count == 0) ? "Every offer has been read to its end. Change a requirement or add an offer to compare again."
            : null;
    }

    /// <summary>Has a model look in each offer for the requirements that nobody has looked for there yet. The person can go on using the page at once, and each cell is filled when it is proven.</summary>
    private async Task CompareAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (WhyNotCompare() is { } whyNot)
        {
            throw new UserException(whyNot);
        }

        if (Interlocked.CompareExchange(ref _compareBusy, 1, 0) != 0)
        {
            throw new UserException("The offers are being read.");
        }

        _problem.Value = null;
        FindAsync(client, userId, DateTimeOffset.UtcNow).ObserveInBackground(e => Log.Instance.Error($"Comparing the offers of user {userId} failed: {e.GetType().Name}"));
    }

    private async Task FindAsync(int client, string userId, DateTimeOffset since)
    {
        using var stopAll = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);

        try
        {
            var clock = Stopwatch.StartNew();
            var board = BoardNow();

            // Every offer is read whole. A long one is read in parts, a call for each, and each call is counted
            var work = _offers.Value.Select(o => (Offer: o, Parts: Brief.Parts(o.Indexed))).Select(w => (w.Offer, w.Parts, ToRead: board.ToRead(w.Offer.Id, w.Parts.Count))).Where(w => w.ToRead.Count > 0).ToList();
            var left = new ConcurrentDictionary<string, int>(work.ToDictionary(w => w.Offer.Id, w => w.ToRead.Count));

            foreach (var (offer, parts, toRead) in work)
            {
                _readingStops[offer.Id] = CancellationTokenSource.CreateLinkedTokenSource(stopAll.Token);
                Change(now => now.Asking(offer.Id, toRead.Values.SelectMany(r => r).DistinctBy(r => r.Id), parts.Count), since);
            }

            _findStop = stopAll;
            _reading.Value = [.. work.Select(w => w.Offer.Id)];
            using var room = new SemaphoreSlim(ReadAtOnce, ReadAtOnce);
            string? problem = null;
            var calls = 0;

            await Task.WhenAll(work.SelectMany(w => w.ToRead.Select(p => (w.Offer, w.Parts, Part: p.Key, Asked: p.Value))).Select(async call =>
            {
                var stop = _readingStops.TryGetValue(call.Offer.Id, out var own) ? own.Token : stopAll.Token;

                try
                {
                    await room.WaitAsync(stop);

                    try
                    {
                        // An offer that was deleted meanwhile, or whose owner deleted their data, is not sent to the model and not counted
                        if (problem != null || _keeping.IsForgottenSince(userId, since) || _offers.Value.All(o => o.Id != call.Offer.Id))
                        {
                            return;
                        }

                        // Counted and checked in one statement, before the model is called. A part that is not counted is not read
                        if (await WhyNotAsync(userId, Costly.Reading) is { } reason)
                        {
                            problem ??= reason;
                            return;
                        }

                        Interlocked.Increment(ref calls);
                        await FindInAsync(userId, call.Offer, call.Parts, call.Part, call.Asked, since, stop);
                    }
                    finally
                    {
                        room.Release();
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested && !app.StoppingToken.IsCancellationRequested)
                {
                    // The offer or the person's data was deleted while the model read. Nothing of the reply is kept, and there is nothing to tell
                }
                catch (Exception e)
                {
                    // Only the kind of failure: its text can hold words of an offer
                    Log.Instance.Warning($"Offer {Short(call.Offer.Id)} of user {userId} was not read by the model: {e.GetType().Name}");
                    problem ??= "An offer could not be read by the AI to its end. Press Compare to read the rest.";
                }
                finally
                {
                    if (left.AddOrUpdate(call.Offer.Id, 0, (_, n) => n - 1) <= 0)
                    {
                        _reading.Value = [.. _reading.Value.Where(id => id != call.Offer.Id)];
                    }
                }
            }));

            // Numbers only: how long it took and how the cells came out, never a word of an offer or a requirement
            var count = _mine.Value?.Table.Count() ?? new Dictionary<State, int>();
            Log.Instance.Info(FormattableString.Invariant(
                $"A comparison for user {userId}: {work.Count} offers read in {calls} calls and {clock.Elapsed.TotalSeconds:0.0} s, cells stated {count.GetValueOrDefault(State.Stated)}, not stated {count.GetValueOrDefault(State.NotStated)}, not proven {count.GetValueOrDefault(State.NotProven)}, two readings {count.GetValueOrDefault(State.TwoReadings)}, read in part {count.GetValueOrDefault(State.PartRead)}, pending {count.GetValueOrDefault(State.Pending)}"));

            if (problem != null && app.Clients[client] != null && !_keeping.IsForgottenSince(userId, since))
            {
                _problem.SetFor(client, problem);
            }
        }
        finally
        {
            _findStop = null;

            foreach (var id in _readingStops.Keys)
            {
                if (_readingStops.TryRemove(id, out var stop))
                {
                    stop.Dispose();
                }
            }

            _reading.Value = [];
            Interlocked.Exchange(ref _compareBusy, 0);
        }
    }

    // The comparison that is running, so that "Delete my data" ends every call of it
    private CancellationTokenSource? _findStop;

    /// <summary>Ends the model's reading of one offer, or of all of them.</summary>
    private void StopReading(string? offer = null)
    {
        try
        {
            if (offer == null)
            {
                _findStop?.Cancel();
            }
            else if (_readingStops.TryGetValue(offer, out var stop))
            {
                stop.Cancel();
            }
        }
        catch (ObjectDisposedException)
        {
            // The comparison ended in the same moment, so there is nothing left to end
        }
    }

    /// <summary>One part of one offer, read by the model for the requirements that are missing in it. Each finding is put on the board, and proven there, as soon as the model has written it.</summary>
    private async Task FindInAsync(string userId, Offer offer, IReadOnlyList<IReadOnlyList<Passage>> parts, int part, IReadOnlyList<Requirement> asked, DateTimeOffset since, CancellationToken stopped)
    {
        var (text, taken, terms) = (new StringBuilder(), 0, BoardNow().Terms);
        var passages = parts[part];
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopped);
        stop.CancelAfter(LongestFinding);

        void Put(bool isEnded)
        {
            var whole = Draft.Settled(text.ToString(), isEnded);

            if (whole.Count != taken || isEnded)
            {
                taken = whole.Count;
                Change(board => board.With(offer.Id, asked, whole, part, isEnded), since);
            }
        }

        await foreach (var happened in Emerge.Run<string>(Finder, pass =>
        {
            pass.SystemPrompt = Brief.Guide;
            pass.Command = Brief.Of(asked, terms, passages, part, parts.Count);
            pass.ReasoningEffort = ReasoningEffort.None;
            pass.Regions = FinderRegions;
            pass.MaxWallTime = LongestFinding;
        }, stop.Token))
        {
            switch (happened)
            {
                case ModelText<string> piece:
                    text.Append(piece.Text);
                    Put(isEnded: false);
                    break;
                case Retry<string>:
                    // The model begins again, and what it wrote before does not count
                    text.Clear();
                    taken = -1;
                    Put(isEnded: false);
                    break;
                case Completed<string> { HasResult: true } done when text.Length == 0:
                    text.Append(done.Result);
                    break;
            }
        }

        stopped.ThrowIfCancellationRequested();

        // Prose, a refusal or an empty reply is no finding. The cells stay as they were, "not looked for" or "read in part", and are not turned into "not stated"
        if (!Draft.IsReadable(text.ToString()))
        {
            throw new NoReplyException();
        }

        Put(isEnded: true);
        Log.Instance.Debug(FormattableString.Invariant($"Offer {Short(offer.Id)} of user {userId}: part {part + 1} of {parts.Count}, {passages.Sum(p => p.Chars)} characters sent, {taken} findings"));
    }

    /// <summary>Saves the requirements and the terms that the person confirmed in the dialog.</summary>
    private void SetNeeds(IReadOnlyList<Requirement> requirements, Terms terms)
    {
        var tidy = Requirements.Tidy(requirements);

        if (_mineState.Value.Length > 0)
        {
            throw new UserException("Your comparison has not been read yet, so nothing can be saved over it. Try again in a moment.");
        }

        if (tidy.Count(r => r.Kind == Kind.Price) > 1)
        {
            throw new UserException("Keep one line for the price. The code adds up every amount of an offer in that line.");
        }

        Change(board => (board with { Terms = terms.Tidy() }).WithRequirements(tidy), DateTimeOffset.UtcNow);
    }

    /// <summary>Has a model draft requirements from a request for quotation or from what the person said. The draft goes into the dialog, where the person changes and confirms it. Nothing is saved here.</summary>
    private async Task<Drafted> DraftAsync(string userId, string request)
    {
        if (request.Count(char.IsLetter) < 12)
        {
            throw new UserException("Paste the request you sent to suppliers, or say what you need.");
        }

        if (await WhyNotAsync(userId, Costly.Draft) is { } reason)
        {
            throw new UserException(reason);
        }

        try
        {
            var reply = await WriteAsync(Drafting.Guide, Drafting.Brief(request));

            return Drafting.Read(reply) is { Requirements.Count: > 0 } drafted ? drafted : throw new NoReplyException();
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Warning($"Requirements were not drafted for user {userId}: {e.GetType().Name}");
            throw new UserException("The draft didn't come. Try again, or type the requirements.");
        }
    }

    /// <summary>One short reply of the model, whole.</summary>
    private async Task<string> WriteAsync(string guide, string about)
    {
        async Task<string> Write() => await Emerge.Run<string>(Finder, pass =>
        {
            pass.SystemPrompt = guide;
            pass.Command = about;
            pass.ReasoningEffort = ReasoningEffort.None;
            pass.Regions = FinderRegions;
            pass.MaxWallTime = LongestDrafting;
        });

        // The model's own limit does not count the time it takes to connect
        return await Write().WaitAsync(LongestDrafting, app.StoppingToken);
    }

    /// <summary>Has a model word a question for each cell that is "not stated", and for no other. Code refuses a question that has a figure, a date or a name that the requirement does not have, and asks in its own words instead.</summary>
    private async Task AskAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (_view.Value != "mine" || _mine.Value is not { Table: var table } || _isAsking.Value)
        {
            return;
        }

        IReadOnlyList<IReadOnlyList<Requirement>> gaps = [.. table.Cells.Select(column => (IReadOnlyList<Requirement>)[.. column.Select((cell, r) => (cell, r)).Where(x => x.cell.State == State.NotStated).Select(x => table.Requirements[x.r])])];

        if (gaps.All(g => g.Count == 0))
        {
            throw new UserException("No cell says \u201CNot stated\u201D, so there is nothing to ask.");
        }

        // Before the count: a second press in the same moment finds the first at work, and is neither counted nor paid
        _isAsking.Value = true;
        IReadOnlyList<Asked> written = [];
        var isByAi = false;

        try
        {
            if (await WhyNotAsync(userId, Costly.Questions) is { } reason)
            {
                throw new UserException(reason);
            }

            try
            {
                written = Questions.Read(await WriteAsync(Questions.Guide, Questions.Brief(gaps)));
                isByAi = true;
            }
            catch (Exception e)
            {
                // The code's own plain questions are shown instead, and the page says that they are the code's
                Log.Instance.Warning($"Questions were not written for user {userId}: {e.GetType().Name}");
            }
        }
        finally
        {
            if (app.Clients[client] != null)
            {
                _isAsking.SetFor(client, false);
            }
        }

        if (app.Clients[client] == null)
        {
            return;
        }

        // The cells may have changed while the model wrote. A weight that was moved meanwhile changes no cell, and the questions still hold
        if (ReferenceEquals(_mine.Value?.Table.Cells, table.Cells))
        {
            var asked = Questions.For(gaps, written);
            _asked.SetFor(client, [.. table.Offers.Select((o, i) => new Ask(o.Name, asked[i])).Where(a => a.Questions.Count > 0)]);
            _isAskedByAi.SetFor(client, isByAi);
            _isQuestions.SetFor(client, true);
        }
        else
        {
            _problem.SetFor(client, "The table changed while the questions were written, so they are not shown. Ask for them again.");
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
                take.Since = DateTimeOffset.UtcNow;
            }

            // A press is heard for a minute at most. What is said after that is dropped
            if (take.Samples.Count < LongestTake.TotalSeconds * take.Rate * take.Channels)
            {
                take.Samples.AddRange(frame.Samples);
            }

            if (frame.IsLast)
            {
                float[] samples = [.. take.Samples];
                take.Samples.Clear();

                // What was said began when the press began. Data that is deleted after that takes the words with it
                var (client, userId, since, rate, channels) = (frame.ClientSessionId, frame.UserId, take.Since, take.Rate, take.Channels);

                // Hearing takes a second or two, and the frames have to go on arriving. A page's presses are heard one after the other, so their words are added in the order they were said
                _hearings.AddOrUpdate(client, _ => Task.Run(() => HearAsync(client, userId, samples, rate, channels, since)),
                    (_, before) => before.ContinueWith(_ => HearAsync(client, userId, samples, rate, channels, since), TaskScheduler.Default).Unwrap())
                    .ObserveInBackground(e => Log.Instance.Error($"Hearing user {userId} failed: {e.GetType().Name}"));
            }
        };
    }

    /// <summary>Turns one press into words and puts them in the field that the person is describing their needs in. The sound is not kept.</summary>
    private async Task HearAsync(int client, string userId, float[] samples, int rate, int channels, DateTimeOffset since)
    {
        if (samples.Length < ShortestTake.TotalSeconds * rate * channels || app.Clients[client] == null || !_isNeeds.ValueFor(client))
        {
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

            // Nothing of what was said before the person deleted their data is shown
            if (app.Clients[client] == null || _keeping.IsForgottenSince(userId, since) || !_isNeeds.ValueFor(client))
            {
                return;
            }

            if (heard.Count(char.IsLetter) < 3)
            {
                _problem.SetFor(client, "Nothing was heard. Hold the button while you talk.");
                return;
            }

            _request.SetFor(client, Stored.Cut($"{_request.ValueFor(client)} {heard.Trim()}".Trim(), Drafting.LongestRequest));
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"User {userId} was not heard: {e.GetType().Name}");
            _problem.SetFor(client, "That couldn't be heard. Try again, or type it.");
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

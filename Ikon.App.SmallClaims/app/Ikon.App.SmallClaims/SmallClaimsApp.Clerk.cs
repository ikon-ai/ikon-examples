/// <summary>The clerk: what people bring to the court is checked here before anybody else sees it. A quarrel and a statement go past the word lists, a moderation model and a model that reads them. A photo goes past the moderation model and a model that looks at it, and the word lists read only what that model says it shows.</summary>
public partial class SmallClaimsApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them
    private const SpeechRecognizerModel Listener = SpeechRecognizerModel.WhisperLarge3Turbo;

    private const long LargestUpload = 25 * 1024 * 1024;
    private const int PhotoSize = 720;

    // The count of the press that each page has on its way, and what ends a press that goes on for too long
    private readonly ConcurrentDictionary<int, Task<Allowance>> _takes = new();
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _takeEnds = new();

    /// <summary>Somebody has pressed the microphone. The press counts towards their daily limit from this moment, whether or not words come of it, and it is ended when it goes on longer than a take may. Nothing here waits: it runs where the page's messages are read.</summary>
    private void BeginTake(MediaCaptureEvent capture)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var counting = AllowAsync(userId, Costly.Talk);
        _takes[client] = counting;
        ShutWhenUsedUpAsync(client, counting).ObserveInBackground();

        var over = new CancellationTokenSource();
        _takeEnds.AddOrUpdate(client, over, (_, before) =>
        {
            before.Cancel();
            return over;
        });
        EndLongTakeAsync(capture.StreamId, client, over.Token).ObserveInBackground();
    }

    private void EndTake()
    {
        if (_takeEnds.TryRemove(ReactiveScope.ClientId, out var over))
        {
            over.Cancel();
        }
    }

    private async Task ShutWhenUsedUpAsync(int client, Task<Allowance> counting)
    {
        if (await counting is { IsUsedUp: true, WhyNot: { } limit })
        {
            _canTalk.SetFor(client, false);
            _refusal.SetFor(client, limit);
        }
    }

    private async Task EndLongTakeAsync(string streamId, int client, CancellationToken over)
    {
        try
        {
            await Task.Delay(LongestTake, over);
            await ClientFunctions.StopCaptureAsync(streamId, client);
            _refusal.SetFor(client, "That was a long one. The microphone listens for 45 seconds at a time.");
        }
        catch (OperationCanceledException)
        {
            // They let go in time
        }
        catch (Exception e)
        {
            // The court's own ear stops collecting at the same length, and the day's count still holds
            Log.Instance.Warning($"A long press of the microphone of client {client} could not be ended: {e.GetType().Name}");
        }
    }

    /// <summary>The words of a press have arrived. The press was counted when it began, and when the limit is used up the page no longer offers the microphone.</summary>
    /// <returns>Whether the words may be used.</returns>
    private async Task<bool> HeardAsync()
    {
        // A press whose beginning this instance did not see is counted now
        var allowance = _takes.TryRemove(ReactiveScope.ClientId, out var counting) ? await counting : await AllowAsync(ReactiveScope.UserId, Costly.Talk);

        if (allowance.WhyNot == null)
        {
            return true;
        }

        // A count that could not be saved may be saved the next time, so only a limit that is used up takes the microphone away
        if (allowance.IsUsedUp)
        {
            _canTalk.Value = false;
        }

        _refusal.Value = allowance.WhyNot;
        return false;
    }

    /// <summary>Reads a quarrel as it was brought, and gives the case when the court hears it.</summary>
    /// <exception cref="UserException">The court does not hear it, with the kind words for why.</exception>
    private static async Task<Case> ReadAsync(string words)
    {
        if (Docket.WhyNotHear(words) is var plain and not Refusal.None)
        {
            throw new UserException(Docket.Say(plain));
        }

        try
        {
            var moderating = Guard.IsForEverybodyAsync(words);
            var filing = await Guard.AskAsync<Script.Filing>(Script.Clerk, $"The quarrel: «{words}»");
            var (filed, why) = Docket.Accept(words, filing.Kind, filing.Title, filing.Claim, filing.Defence, filing.Names, filing.Language);

            if (!await moderating)
            {
                why = Refusal.Cruel;
            }

            // What the clerk's model wrote is read by everybody in the room, so it is checked like anything else
            if (why == Refusal.None && !await Guard.IsForEverybodyAsync($"{filed!.Title}. {filed.Claim}. {filed.Defence}."))
            {
                why = Refusal.Unclear;
            }

            // The word lists have read what the clerk wrote when it is English. In another language the model reads it a second time, as the usher, by the rules for a lawyer's line
            if (why == Refusal.None && filed!.Language != Tongues.English && !Decency.Take(Said.Line, await Guard.ReadAsync(Said.Line, $"{filed.Title}. {filed.Claim}. {filed.Defence}.")).May)
            {
                why = Refusal.Unclear;
            }

            return why == Refusal.None ? filed! : throw new UserException(Docket.Say(why));
        }
        catch (Guard.NotCheckedException)
        {
            throw new UserException(Docket.Say(Refusal.NotChecked));
        }
    }

    /// <summary>Brings a quarrel to the court, in a sentence that was typed or said.</summary>
    private async Task FileAsync(string said)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var words = Words.Clean(said, Words.LongestCase);
        var began = DateTimeOffset.UtcNow;
        _refusal.Value = null;
        _problem.Value = null;

        if (InRoom && WhyNotFile(userId) is { } reason)
        {
            throw new UserException(reason);
        }

        if (Docket.WhyNotHear(words) is var plain and not Refusal.None)
        {
            _refusal.Value = Docket.Say(plain);
            return;
        }

        if (await WhyNotAsync(userId, Costly.Case) is { } limit)
        {
            _refusal.Value = limit;
            return;
        }

        _isBusy.Value = true;

        try
        {
            await TakeAsync(await ReadAsync(words), client, userId, began);
        }
        catch (UserException refused)
        {
            _refusal.SetFor(client, refused.Message);
        }
        finally
        {
            _isBusy.SetFor(client, false);
        }
    }

    /// <summary>Takes one of the court's own cases, which nobody has to check.</summary>
    private Task TakeReadyAsync(int number)
    {
        _refusal.Value = null;
        _problem.Value = null;

        if (InRoom)
        {
            return WhyNotFile(ReactiveScope.UserId) is { } reason ? throw new UserException(reason) : TakeAsync(Ready.Cases[number].Case, ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);
        }

        // The court's own cases are no secret, so the new room learns which one from its address and needs no database
        return ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewCode(), ready = number }));
    }

    private string? WhyNotFile(string userId) => _trial.Value.Phase switch
    {
        Phase.Running => "A trial is running. Bring the next quarrel after the verdict.",
        Phase.Lobby when _trial.Value.SideOf(userId) == null => "The two sides are choosing the case.",
        _ => null,
    };

    /// <summary>A case that the court hears goes to the room. From the front steps it waits in the docket of a new room, and the page goes there.</summary>
    /// <param name="began">When the person brought it. A case that was being read while they deleted their data goes nowhere.</param>
    private async Task TakeAsync(Case filed, int client, string userId, DateTimeOffset began)
    {
        if (!InRoom)
        {
            var room = NewCode();

            try
            {
                // A case that was on its way while its person deleted their data is not kept
                if (await _keeping.KeepAsync(userId, began, () => Retry.Async(async () => await SaveDocketAsync(room, userId, filed, began).WaitAsync(LongestRead) ? room : null)) == null)
                {
                    return;
                }
            }
            catch (Exception e)
            {
                Log.Instance.Error($"A case of user {userId} could not be put on the docket: {e.GetType().Name}");
                throw new UserException("The courtroom can't be reached right now. Try again in a moment, or take a ready case.");
            }

            if (!await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room }), client))
            {
                _problem.SetFor(client, "The courtroom didn't open. Try again.");
            }

            return;
        }

        lock (_gate)
        {
            if (WhyNotFile(userId) is { } late)
            {
                throw new UserException(late);
            }

            // Their quarrel was still being read when they deleted their data, so it is not brought into the room after all
            if (_keeping.IsForgottenSince(userId, began))
            {
                return;
            }

            EndRun();
            BringIn(filed, userId);
        }
    }

    /// <summary>Puts a case before the room. Call it with the gate held.</summary>
    private void BringIn(Case filed, string userId)
    {
        _trial.Value = Rules.File(_trial.Value, filed, new Party(userId, _trial.Value.SideOf(userId) is { } side ? _trial.Value.PartyOf(side)!.Name : _trial.Value.JurorOf(userId)?.Name ?? _name.ValueFor(userId)));
        _scene.Value = new Scene(Beat: _scene.Value.Beat);
        _exhibit.Value = null;
        _certificateId.Value = null;
        Interpret(filed, userId);

        // A court that can't sit in the language of the case says so before anybody waits for it
        _lawyersNote.Value = Tongues.IsBeyond(filed.Language) ? TongueNote(filed) : null;
        CountWins();
    }

    /// <summary>The case that somebody brought on the front steps for this room, once.</summary>
    private async Task ReadDocketAsync()
    {
        lock (_gate)
        {
            if (_isDocketRead)
            {
                return;
            }

            _isDocketRead = true;
        }

        try
        {
            if (await TakeDocketAsync(app.SessionIdentity.Room!) is { } docket)
            {
                lock (_gate)
                {
                    if (_trial.Value.Phase == Phase.Empty)
                    {
                        BringIn(docket.Filed, docket.UserId);
                    }
                }
            }
        }
        catch (Exception e)
        {
            // The room opens without a case for now, and the next page that arrives reads the docket again
            Log.Instance.Error($"The docket of a courtroom could not be read: {e.GetType().Name}");

            lock (_gate)
            {
                _isDocketRead = false;
            }
        }
    }

    /// <summary>Whoever the court waits for has typed a letter, sent a statement or started a photo. The clock gives them a few seconds from that moment.</summary>
    private void HearOut(string userId) => Change(t => Rules.HearOut(t, userId, DateTimeOffset.UtcNow));

    private void Speak(string userId) => Change(t => Rules.Speak(t, userId, DateTimeOffset.UtcNow));

    private void LetGo(string userId)
    {
        Interlocked.Exchange(ref _releasedAt, Stopwatch.GetTimestamp());
        Change(t => Rules.LetGo(t, userId, DateTimeOffset.UtcNow));
    }

    /// <summary>A name that the microphone or the clerk got wrong is put right by one of the two sides, who says that it means somebody in the room.</summary>
    private void Rename(string from, string to)
    {
        lock (_gate)
        {
            if (Rules.WhyNotRename(_trial.Value, ReactiveScope.UserId, from, to) is { } reason)
            {
                throw new UserException(reason);
            }

            _trial.Value = Rules.Rename(_trial.Value, from, to);
        }
    }

    /// <summary>A side's evidence or answer, typed or said. It is checked before the others see it.</summary>
    private Task SubmitAsync(string said) => SubmitAsync(ReactiveScope.ClientId, ReactiveScope.UserId, said);

    /// <summary>What somebody said into the microphone of their turn. After the court has closed a microphone that was held too long, what the page sends when it is let go at last has been heard already.</summary>
    private async Task SubmitSpokenAsync(string said)
    {
        var userId = ReactiveScope.UserId;

        lock (_gate)
        {
            if (_closedFor == userId)
            {
                _closedFor = null;
                return;
            }
        }

        if (await HeardAsync())
        {
            await SubmitAsync(said);
        }
    }

    /// <param name="client">The page that it came from, which is told what became of it.</param>
    private async Task SubmitAsync(int client, string userId, string said)
    {
        var words = Words.Clean(said, Words.LongestStatement);
        var trial = _trial.Value;
        var released = Interlocked.Read(ref _releasedAt);
        string Since() => released == 0 ? "-" : Stopwatch.GetElapsedTime(released).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
        var heardAfter = Since();
        _refusal.SetFor(client, null);
        _problem.SetFor(client, null);

        if (Rules.WhyNotSubmit(trial, userId, words) is { } reason)
        {
            throw new UserException(reason);
        }

        if (Docket.TopicOf(words) != Refusal.None)
        {
            _refusal.SetFor(client, "The court doesn't hear that. Keep it to the quarrel, and kind.");
            return;
        }

        if (await WhyNotAsync(userId, Costly.Statement) is { } limit)
        {
            _refusal.SetFor(client, limit);
            return;
        }

        _isBusy.SetFor(client, true);
        HearOut(userId);
        var countedAfter = Since();
        Draft(trial, words);

        try
        {
            // The word lists know English. A model reads the sentence by the same rules in whatever language it is in
            var moderating = Guard.IsForEverybodyAsync(words);
            var reading = Guard.ReadAsync(Said.Statement, words);
            await Task.WhenAll(moderating, reading);
            var (may, isUnkind) = Decency.Take(Said.Statement, reading.Result);

            if (!moderating.Result || !may)
            {
                _refusal.SetFor(client, "The court doesn't hear that. Keep it to the quarrel, and kind.");
                return;
            }

            Log.Instance.Info($"A statement in {Place}: recognised {heardAfter} s after the microphone was let go, counted after {countedAfter} s, checked after {Since()} s");
            Put(trial, userId, client, words, null, isUnkind);
        }
        catch (Guard.NotCheckedException refused)
        {
            _refusal.SetFor(client, refused.Message);
        }
        finally
        {
            _isBusy.SetFor(client, false);
        }
    }

    /// <summary>Puts a checked statement on the record, unless the court has moved on while it was checked.</summary>
    /// <param name="before">The trial as it was when the person sent it.</param>
    private void Put(Trial before, string userId, int client, string words, byte[]? photo, bool isUnkind = false)
    {
        lock (_gate)
        {
            var trial = _trial.Value;

            if (trial.Number != before.Number || trial.At != before.At || Rules.WhyNotSubmit(trial, userId, words) != null)
            {
                _refusal.SetFor(client, "The court had moved on before that was checked.");
                return;
            }

            var exhibit = photo == null ? 0 : Rules.ExhibitsOf(trial) + 1;
            _trial.Value = Rules.Submit(trial, words, exhibit, isUnkind: isUnkind);

            if (photo != null)
            {
                _exhibit.Value = new Exhibit(exhibit, photo);
            }

            _scene.Value = _scene.Value with { Speaker = trial.Step!.Side == Side.Claim ? "claim" : "defence", Words = words, IsSpeaking = false };
            _saidAt = Stopwatch.GetTimestamp();
            _spokenAt = Interlocked.Exchange(ref _releasedAt, 0);
        }
    }

    /// <summary>A photo as evidence. Nobody else sees it before a moderation model and a model that looks at it have passed it, and it is kept nowhere but in this room until the trial ends.</summary>
    private async Task ExhibitAsync(byte[] upload)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var trial = _trial.Value;
        var saysItsMe = _isMe.Value;
        _refusal.Value = null;
        _problem.Value = null;

        if (trial.Step?.Kind != StepKind.Evidence || Rules.WhyNotSubmit(trial, userId, "a photo") is not null)
        {
            throw new UserException(Rules.WhyNotSubmit(trial, userId, "a photo") ?? "The court takes photos as evidence only.");
        }

        if (await WhyNotAsync(userId, Costly.Photo) is { } limit)
        {
            _refusal.Value = limit;
            return;
        }

        _isBusy.Value = true;
        HearOut(userId);

        try
        {
            byte[] photo;

            try
            {
                photo = ImageUtils.EncodeJpeg(upload, PhotoSize, 80).Bytes;
            }
            catch (Exception e)
            {
                Log.Instance.Debug($"A file of {upload.Length} bytes could not be read as a photo: {e.GetType().Name}");
                _refusal.SetFor(client, "That file isn't a photo this page can read. Use a JPEG or PNG.");
                return;
            }

            var moderating = Guard.IsForEverybodyAsync(photo);
            var sight = await Guard.AskAsync<Script.Sight>(Script.Looker, "Look at the photo.", photo);
            var what = Words.Clean(sight.What, 90).TrimEnd('.');
            var isFine = await moderating && sight.Fine;

            if (Decency.WhyNotExhibit(isFine, Math.Max(0, sight.People), saysItsMe) is { } reason)
            {
                _refusal.SetFor(client, reason);
                return;
            }

            // What the model says it shows is read out by a lawyer, so it is held to the same rules as a statement
            if (what.Length == 0 || Docket.TopicOf(what) != Refusal.None || Docket.IsUnkind(what) || !await Guard.IsForEverybodyAsync(what))
            {
                what = "a photo";
            }

            Put(trial, userId, client, $"A photo: {what}", photo);
            _isMe.SetFor(client, false);
        }
        catch (Guard.NotCheckedException refused)
        {
            _refusal.SetFor(client, refused.Message);
        }
        finally
        {
            _isBusy.SetFor(client, false);
        }
    }

    private void Vote(Side side)
    {
        lock (_gate)
        {
            if (Rules.WhyNotVote(_trial.Value, ReactiveScope.UserId) is { } reason)
            {
                throw new UserException(reason);
            }

            _trial.Value = Rules.Vote(_trial.Value, ReactiveScope.UserId, side);
        }
    }
}

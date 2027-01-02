/// <summary>Who may read a book, what a reader may leave, what the teller may change, and how a person is forgotten.</summary>
public partial class HeirloomApp
{
    private const int LongestName = 40;

    // How many passages one press of "Make the link" or "Check again" sends to the safety check
    private const int MostChecks = 40;

    /// <summary>The book that a page was opened to read with an invitation. IsLoaded is false while it is being read, so that the page can tell this from a book that is gone.</summary>
    /// <param name="Tongue">The language of the book, which the page is in.</param>
    private sealed record SharedPage(bool IsLoaded, bool IsFailed, BookView? Book, Tongue Tongue = Tongue.English);

    /// <summary>Tells the app's other instances that somebody deleted their data, so that the pages that show it stop.</summary>
    /// <param name="IsGone">The account itself was erased.</param>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At, bool IsGone);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly ClientReactive<SharedPage?> _shared = new(null);

    // What each reading page may open the spoken words of, and whose book it is. Neither leaves the server
    private readonly ConcurrentDictionary<int, (string Teller, Shelf Shelf)> _reading = new();

    // The account of this instance's person has been erased. Read and written with the gate held
    private bool _isGone;

    private readonly ClientReactive<string> _noteFrom = new("");
    private readonly ClientReactive<string> _noteText = new("");
    private readonly ClientReactive<bool> _isNoteSent = new(false);
    private readonly ClientReactive<string> _nameDraft = new("");

    // The sentence a teller has just taken out, so that the page can offer to put it back
    private readonly ClientReactive<string?> _takenOut = new(null);

    private readonly Allowance _noting = new(most: 4, TimeSpan.FromMinutes(1));

    private async Task OpenSharedAsync(int client, string userId, string invite)
    {
        // What cannot be an invitation is not looked up, and its page says that the book is private or gone
        if (!Stored.MayBeInvite(invite))
        {
            _shared.SetFor(client, new SharedPage(true, false, null));
            return;
        }

        _shared.SetFor(client, new SharedPage(false, false, null));

        try
        {
            var found = await ReadSharedAsync(invite).WaitAsync(LongestRead);

            // The page may have been closed while the database was slow
            if (app.Clients[client] == null)
            {
                return;
            }

            if (found is not { } shared)
            {
                _shared.SetFor(client, new SharedPage(true, false, null));
                return;
            }

            var tongue = shared.Shelf.Tongue ?? Tongue.English;
            _reading[client] = (shared.UserId, shared.Shelf);
            _shared.SetFor(client, new SharedPage(true, false, Books.Compose(shared.Shelf.Name, shared.Shelf.Saids, shared.Shelf.Sentences, forReader: true, tongue), tongue));
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The book behind invitation {Short(invite)} could not be read for user {userId}: {e.GetType().Name}");

            if (app.Clients[client] != null)
            {
                _shared.SetFor(client, new SharedPage(true, true, null));
            }
        }
    }

    /// <summary>The spoken words behind a sentence, for the page that tapped it: of the sample, of the book the page reads by invitation, or of the teller's own.</summary>
    private async Task OpenSourceAsync(Shown shown, string sentenceId)
    {
        var client = ReactiveScope.ClientId;

        if (shown == Shown.Sample)
        {
            _source.Value = Sample.Trace(sentenceId);
            return;
        }

        if (shown == Shown.Shared)
        {
            _source.Value = _reading.TryGetValue(client, out var open) && open.Shelf is var shelf && shelf.Sentences.FirstOrDefault(s => s.Id == sentenceId) is { } read && shelf.Saids.FirstOrDefault(s => s.Id == read.SaidId) is { } from
                ? Books.Trace(read, from, AskedOf(from, shelf.Questions, shelf.Tongue ?? Tongue.English), forReader: true)
                : null;
            return;
        }

        lock (_gate)
        {
            _source.Value = _sentences.FirstOrDefault(s => s.Id == sentenceId) is { } sentence && _saids.FirstOrDefault(s => s.Id == sentence.SaidId) is { } said
                ? Books.Trace(sentence, said, AskedOf(said, _questions, _tongue), forReader: false)
                : null;
        }
    }

    /// <summary>The question that was answered: the interviewer's own, or a reader's as long as that reader has not deleted it.</summary>
    private static string AskedOf(Said said, IReadOnlyList<FamilyQuestion> questions, Tongue tongue) =>
        said.QuestionId == null ? said.Asked : questions.FirstOrDefault(q => q.Id == said.QuestionId)?.Spoken(tongue) ?? Texts.Of(tongue, "question.removed");

    /// <summary>A reader leaves a question for the next sitting. The teller sees it only after the safety check has passed it.</summary>
    private async Task LeaveNoteAsync()
    {
        var (client, asker, since) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);
        var (from, text) = (Regex.Replace(_noteFrom.Value, @"\s+", " ").Trim(), Regex.Replace(_noteText.Value, @"\s+", " ").Trim());

        // The invitation the page was opened with says whose book it is. It is looked up again when the question is written
        if (app.Clients[client]?.Parameters.Book is not { Length: > 0 } invite || !Stored.MayBeInvite(invite))
        {
            return;
        }

        if (FamilyQuestion.WhyNot(from, text) is { } reason)
        {
            throw new UserException(W(reason));
        }

        if (!_noting.Take(asker, since))
        {
            throw new UserException(W("m.note.wait"));
        }

        if (await WhyNotAsync(asker, Costly.Note) is { } limit)
        {
            throw new UserException(W(limit));
        }

        switch (await CheckAsync($"{from}: {text}"))
        {
            case Check.Refused:
                throw new UserException(W("m.note.refused"));
            case Check.Unchecked:
                throw new UserException(W("m.note.unchecked"));
        }

        var left = await _keeping.KeepAsync(asker, since, async () => (object)await AddQuestionAsync(invite, asker, new FamilyQuestion(NewId(), from, text), since));

        switch (left)
        {
            case Left.Taken:
                _noteText.Value = "";
                _isNoteSent.Value = true;
                return;
            case Left.Full:
                throw new UserException(W("m.note.full"));
            case Left.Gone:
                throw new UserException(W("m.note.gone"));
            default:
                // The reader deleted their data while the question was being checked: nothing was written
                return;
        }
    }

    /// <summary>The teller takes a reader's question off their book.</summary>
    private async Task RemoveQuestionAsync(Moment made, string id)
    {
        var userId = ReactiveScope.UserId;

        lock (_gate)
        {
            // Not while the interviewer is asking it
            if (made.Book != _number || _interview?.Now?.Family?.Id == id)
            {
                return;
            }
        }

        await DeleteQuestionAsync(userId, id);

        lock (_gate)
        {
            if (made.Book == _number)
            {
                _questions.RemoveAll(q => q.Id == id);
                ShowBook();
            }
        }
    }

    /// <summary>Puts a name on the cover, after the safety check has passed it: readers see it.</summary>
    private async Task SetNameAsync(Moment made, string text)
    {
        var (userId, since) = (ReactiveScope.UserId, DateTimeOffset.UtcNow);
        var name = Regex.Replace(text, @"\s+", " ").Trim();

        if (name.Length > LongestName || name.Length > 0 && !name.Any(char.IsLetter))
        {
            throw new UserException(W("m.name.long"));
        }

        if (name.Length > 0)
        {
            if (await WhyNotAsync(userId, Costly.Thought) is { } limit)
            {
                throw new UserException(W(limit));
            }

            switch (await CheckAsync(name))
            {
                case Check.Refused:
                    throw new UserException(W("m.name.refused"));
                case Check.Unchecked:
                    throw new UserException(W("m.name.unchecked"));
            }
        }

        lock (_gate)
        {
            // Pressed on a page that showed a book since deleted: the name is not put on a book begun after it
            if (made.Book != _number)
            {
                return;
            }
        }

        var saved = await _keeping.KeepAsync(userId, since, async () => await SetNameAsync(userId, name, since, Language()) ? name : null);

        lock (_gate)
        {
            if (saved != null && made.Book == _number)
            {
                _name = name;
                ShowBook();
            }
        }

        if (saved != null)
        {
            (_nameDraft.Value, _isNaming.Value) = ("", false);
        }
    }

    /// <summary>Takes a sentence out of the book, or puts it back. What was said stays as it was said.</summary>
    private async Task SetOutAsync(Moment made, string sentenceId, bool isOut)
    {
        var userId = ReactiveScope.UserId;

        lock (_gate)
        {
            if (made.Book != _number || !_sentences.Any(s => s.Id == sentenceId))
            {
                return;
            }
        }

        if (!await SetOutAsync(userId, sentenceId, isOut))
        {
            throw new UserException(W("m.unsaved"));
        }

        lock (_gate)
        {
            if (made.Book != _number)
            {
                return;
            }

            var at = _sentences.FindIndex(s => s.Id == sentenceId);

            if (at >= 0)
            {
                _sentences[at] = _sentences[at] with { IsOut = isOut };
                ShowBook();
            }
        }

        _takenOut.Value = isOut ? sentenceId : null;
        _source.Value = null;
    }

    /// <summary>Has the safety check read the passages it has not read yet, up to the most for one press. A passage it refused is not read again. Each passage is one of the day's thoughts.</summary>
    /// <returns>Why not all of it was read, or null.</returns>
    private async Task<string?> CheckBookAsync(string userId, int number)
    {
        List<Said> open;

        lock (_gate)
        {
            // A passage that is not in the database yet could not keep the answer
            if (_unsaved > 0)
            {
                return "m.saving";
            }

            open = [.. _saids.Where(s => s.Check == Check.Unchecked).Take(MostChecks)];
        }

        foreach (var said in open)
        {
            if (await WhyNotAsync(userId, Costly.Thought) is { } limit)
            {
                return limit;
            }

            var check = await CheckAsync(said.Words);

            if (check == Check.Unchecked)
            {
                return "m.check.cant";
            }

            await SetCheckAsync(userId, said.Id, check);

            lock (_gate)
            {
                var at = _saids.FindIndex(s => s.Id == said.Id);

                if (_number == number && at >= 0)
                {
                    _saids[at] = _saids[at] with { Check = check };
                    ShowBook();
                }
            }
        }

        return null;
    }

    /// <summary>Gives the book a link. Whoever has the link reads what the safety check has passed, and nothing else.</summary>
    private async Task InviteAsync(Moment made)
    {
        var userId = ReactiveScope.UserId;

        lock (_gate)
        {
            if (made.Book != _number || _invite != null)
            {
                return;
            }

            if (_saids.Count == 0)
            {
                throw new UserException(W("m.nothing"));
            }
        }

        if (await WhyNotAsync(userId, Costly.Invite) is { } limit)
        {
            throw new UserException(W(limit));
        }

        var unread = await CheckBookAsync(userId, made.Book);

        // Another page may have made the link while the book was being read. The link the database has is the one both pages show
        if (await MakeInviteAsync(userId, NewId(20)) is not { } invite)
        {
            throw new UserException(W("m.book.unsaved"));
        }

        lock (_gate)
        {
            if (made.Book == _number)
            {
                _invite = invite;
                ShowBook();
            }
        }

        if (unread != null)
        {
            _problem.Value = W("m.link.made", W(unread));
        }
    }

    private async Task CheckAgainAsync(Moment made)
    {
        if (await CheckBookAsync(ReactiveScope.UserId, made.Book) is { } unread)
        {
            throw new UserException(W(unread));
        }
    }

    /// <summary>Takes the link away. It opens nothing from now on, and a new invitation gets a new link.</summary>
    private async Task StopSharingAsync(Moment made)
    {
        var userId = ReactiveScope.UserId;

        lock (_gate)
        {
            // Pressed on a page that showed a book since deleted: the link of a book begun after it stays
            if (made.Book != _number)
            {
                return;
            }
        }

        await ClearInviteAsync(userId);

        lock (_gate)
        {
            if (made.Book == _number)
            {
                _invite = null;
                ShowBook();
            }
        }
    }

    private async Task DeleteMineAsync()
    {
        // Said in the language the page had when it was pressed
        var done = W("deleted");
        _isAbout.Value = false;
        await ForgetAsync(ReactiveScope.UserId, isGone: false);
        _problem.Value = done;
    }

    /// <summary>
    /// The platform has erased an account and deleted the rows with its id. It runs this in an instance that is not the person's own, so the person's own instance,
    /// which may have their book and an open sitting in memory, hears of it by the signal.
    /// </summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetAsync(args.UserId, isGone: true);

    /// <param name="isGone">The account itself was erased, so nothing is written under its id again.</param>
    private async Task ForgetAsync(string userId, bool isGone)
    {
        var at = DateTimeOffset.UtcNow;
        await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at, isGone), isGone);
        ForgetHere(userId, at, isGone);

        if (!await SomebodyForgotten.PublishAsync(new Forgotten(userId, at.ToUnixTimeMilliseconds(), isGone)))
        {
            // The database refuses what began before the deletion whatever the other instances know. Their open pages show the book until they look the mark up
            Log.Instance.Warning($"The app's other instances were not told that user {userId} deleted their data");
        }
    }

    private void HearForgotten(Forgotten somebody)
    {
        // What this instance was writing for them when they deleted it is not written after all
        _keeping.ForgetAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At), () => Task.CompletedTask, somebody.IsGone).ObserveInBackground();
        ForgetHere(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At), somebody.IsGone);
    }

    /// <summary>
    /// Takes what a person deleted out of this instance: their book and their sitting when the instance is their own, and their book from every page here that reads it by its link.
    /// </summary>
    /// <param name="at">When they deleted it.</param>
    private void ForgetHere(string userId, DateTimeOffset at, bool isGone)
    {
        var isMine = userId == UserId;

        if (isMine)
        {
            lock (_gate)
            {
                var now = DateTimeOffset.UtcNow;
                _number++;
                _isGone |= isGone;
                _loadedAt = at > now ? at : now;
                Hush();
                _saids.Clear();
                _sentences.Clear();
                _fresh.Clear();
                _questions = [];
                (_name, _invite, _sitting, _interview, _unsaved, _lost, _hasChosenTongue) = ("", null, "", null, 0, 0, false);
                Show(d => d with { IsSpeaking = false });
                ShowBook();
            }
        }

        foreach (var page in app.Clients)
        {
            if (isMine)
            {
                _source.SetFor(page.SessionId, null);
                _takenOut.SetFor(page.SessionId, null);
            }

            // A page that reads this person's book by its invitation shows it no longer
            if (_reading.TryGetValue(page.SessionId, out var open) && open.Teller == userId)
            {
                _reading.TryRemove(page.SessionId, out _);
                _source.SetFor(page.SessionId, null);
                _shared.SetFor(page.SessionId, new SharedPage(true, false, null));
            }
        }

        if (isMine && isGone)
        {
            Tell(null, "m.account.gone");
        }
    }

    /// <summary>
    /// Word of a deletion may not have arrived, so this instance looks up whether its own person deleted their data since their book was read.
    /// Pages that read somebody else's book are not looked up: they show it until they are reloaded, and the database refuses whatever is written for it.
    /// </summary>
    private async Task RecheckForgottenAsync()
    {
        var userId = UserId;
        DateTimeOffset loaded;
        bool isKnown;

        lock (_gate)
        {
            // A book that has not been read yet has nothing in memory to take out, and reading it finds what the database has now
            if (userId.Length == 0 || !_desk.Value.IsLoaded)
            {
                return;
            }

            (loaded, isKnown) = (_loadedAt, _isGone);
        }

        try
        {
            if (await ForgottenAsync(userId).WaitAsync(LongestRead) is { } mark && (mark.At > loaded || mark.IsGone && !isKnown))
            {
                await _keeping.ForgetAsync(userId, mark.At, () => Task.CompletedTask, mark.IsGone);
                ForgetHere(userId, mark.At, mark.IsGone);
            }
        }
        catch (Exception e)
        {
            // Nothing of theirs can be saved after the deletion whatever this instance knows. Its pages may show the book until they are closed
            Log.Instance.Warning($"Whether user {userId} deleted their data could not be looked up after a missed message: {e.GetType().Name}");
        }
    }
}

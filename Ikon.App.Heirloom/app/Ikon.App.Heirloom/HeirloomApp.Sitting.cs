/// <summary>A sitting: the interviewer asks, the teller talks, what they said goes into the book, and the interviewer asks the next question.</summary>
public partial class HeirloomApp
{
    private const int LongestTyped = 2000;
    private const int MostFresh = 5;

    // How often a save is tried again, with longer waits between, before the page says that a part is only on this page
    private const int SaveAttempts = 8;

    /// <summary>What the teller's pages show. Only the teller's own pages are in this instance, and the server keeps it to itself.</summary>
    /// <param name="Number">Changes when the person's data is deleted, so that a page knows what it shows is gone.</param>
    /// <param name="Sitting">The id of the sitting that is open, or nothing.</param>
    /// <param name="Question">The number of the question on the page.</param>
    /// <param name="AskedBy">The reader whose question it is, or nothing.</param>
    /// <param name="Fresh">The newest sentences written in this sitting.</param>
    /// <param name="Unsaved">How many pieces of what was said are not in the database yet.</param>
    /// <param name="Tongue">The language of the book, which the teller's pages are in.</param>
    private sealed record Desk(Tongue Tongue, bool IsLoaded, bool IsFailed, int Number, BookView Book, string Sitting, int Question, string Asked, string AskedBy, bool IsListening, bool IsWriting, bool IsSpeaking,
        IReadOnlyList<string> Fresh, string? Invite, IReadOnlyList<FamilyQuestion> Waiting, int Unsaved, int Lost)
    {
        public static readonly Desk Closed = new(Tongue.English, false, false, 0, BookView.Empty, "", 0, "", "", false, false, false, [], null, [], 0, 0);
    }

    [ServerOnly]
    private readonly Reactive<Desk> _desk = new(Desk.Closed);

    // The teller's book in memory. All of it is read and written with the gate held
    private readonly List<Said> _saids = [];
    private readonly List<Sentence> _sentences = [];
    private List<FamilyQuestion> _questions = [];
    private string _name = "";

    // The language of the book. A person without a book has the language of their browser until they choose
    private Tongue _tongue = Tongue.English;
    private bool _hasChosenTongue;
    private string? _invite;
    private int _number;
    private bool _isLoading;
    private string _sitting = "";
    private Interview? _interview;
    private int _writing;
    private int _unsaved;
    private int _lost;
    private readonly List<string> _fresh = [];

    // When the book in memory was last read from the database or emptied by a deletion. A deletion marked later than this has not reached the instance
    private DateTimeOffset _loadedAt;

    private Moment Here => new(_number, _sitting);

    /// <summary>The language of the book now.</summary>
    private Tongue Language()
    {
        lock (_gate)
        {
            return _tongue;
        }
    }

    /// <summary>The language of the page that is being drawn or that pressed: the book's own for its teller, and the shared book's for a reader.</summary>
    private Tongue PageTongue() => app.Clients[ReactiveScope.ClientId]?.Parameters.Book is { Length: > 0 } ? _shared.Value?.Tongue ?? Tongue.English : _desk.Value.Tongue;

    /// <summary>A text of the app in the page's language.</summary>
    private string W(string key, params object[] with) => Texts.Of(PageTongue(), key, with);

    /// <summary>The teller chooses the language of a book that has nothing in it yet.</summary>
    private async Task ChooseTongueAsync(Moment made, Tongue tongue)
    {
        var (userId, since) = (ReactiveScope.UserId, DateTimeOffset.UtcNow);

        lock (_gate)
        {
            if (made.Book != _number || !_desk.Value.IsLoaded)
            {
                return;
            }

            if (_saids.Count > 0 || _sitting.Length > 0)
            {
                throw new UserException(W(_saids.Count > 0 ? "m.lang.fixed" : "m.lang.sitting"));
            }
        }

        var saved = await _keeping.KeepAsync(userId, since, async () => await SetLanguageAsync(userId, tongue, since) ? "saved" : null);
        Tongue? kept = null;

        lock (_gate)
        {
            if (saved == null || made.Book != _number)
            {
                return;
            }

            if (_saids.Count == 0 && _sitting.Length == 0)
            {
                (_tongue, _hasChosenTongue) = (tongue, true);
                ShowBook();
            }
            else if (_tongue != tongue)
            {
                // A sitting began on another page while the language was being saved, and it asks in the language the book had. The book keeps that one
                kept = _tongue;
            }
        }

        if (kept is { } still)
        {
            await _keeping.KeepAsync(userId, since, async () => await SetLanguageAsync(userId, still, since) ? "saved" : null);
        }
    }

    /// <summary>Call it with the gate held.</summary>
    private void Show(Func<Desk, Desk> change) => _desk.Value = change(_desk.Value);

    /// <summary>Puts the book as it is in memory on the teller's pages. Call it with the gate held.</summary>
    private void ShowBook() => Show(d => d with
    {
        Tongue = _tongue,
        Number = _number,
        Book = Books.Compose(_name, _saids, _sentences, forReader: false, _tongue),
        Sitting = _sitting,
        Question = _interview?.Number ?? 0,
        Asked = _interview?.Now?.Family?.Text ?? _interview?.Now?.Text ?? "",
        AskedBy = _interview?.Now?.Family?.From ?? "",
        Fresh = [.. _fresh],
        Invite = _invite,
        Waiting = Waiting(),
        Unsaved = _unsaved,
        Lost = _lost,
    });

    /// <summary>The readers' questions that no answer has been given to yet. Call it with the gate held.</summary>
    private List<FamilyQuestion> Waiting()
    {
        var answered = _saids.Where(s => s.QuestionId != null).Select(s => s.QuestionId!).ToHashSet(StringComparer.Ordinal);
        return [.. _questions.Where(q => !answered.Contains(q.Id))];
    }

    private async Task LoadBookAsync(string userId)
    {
        if (userId != UserId || userId.Length == 0)
        {
            return;
        }

        int number;
        var began = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            if (_isLoading)
            {
                return;
            }

            _isLoading = true;
            number = _number;
            Show(d => d with { IsFailed = false });
        }

        try
        {
            var shelf = await ReadBookAsync(userId).WaitAsync(LongestRead);

            if (shelf.IsGone)
            {
                await _keeping.ForgetAsync(userId, began, () => Task.CompletedTask, isGone: true);
            }

            lock (_gate)
            {
                // The person may have deleted their data while the book was being read
                if (_number != number)
                {
                    return;
                }

                // A second read adds only what is not there yet
                var known = _saids.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
                _saids.InsertRange(0, shelf.Saids.Where(s => !known.Contains(s.Id)));
                _sentences.InsertRange(0, shelf.Sentences.Where(s => !known.Contains(s.SaidId)));
                (_name, _invite, _questions, _loadedAt) = (shelf.Name, shelf.Invite, shelf.Questions, began);
                _isGone |= shelf.IsGone;

                if (shelf.Tongue is { } kept)
                {
                    (_tongue, _hasChosenTongue) = (kept, true);
                }
                Show(d => d with { IsLoaded = true });
                ShowBook();
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The book of user {userId} could not be read: {e.GetType().Name}");

            lock (_gate)
            {
                Show(d => d with { IsFailed = true });
            }
        }
        finally
        {
            lock (_gate)
            {
                _isLoading = false;
            }
        }
    }

    /// <summary>Reads the readers' questions again, so that a new one is there and one that its writer deleted is gone.</summary>
    private async Task RefreshFamilyAsync(string userId)
    {
        if (userId != UserId || userId.Length == 0)
        {
            return;
        }

        int number;

        lock (_gate)
        {
            if (!_desk.Value.IsLoaded)
            {
                return;
            }

            number = _number;
        }

        try
        {
            var questions = await ReadQuestionsAsync(userId).WaitAsync(LongestRead);

            lock (_gate)
            {
                if (_number == number)
                {
                    _questions = questions;
                    ShowBook();
                }
            }
        }
        catch (Exception e)
        {
            // The sitting goes on with the questions it knows
            Log.Instance.Warning($"The readers' questions for user {userId} could not be read: {e.GetType().Name}");
        }
    }

    /// <param name="made">What the page showed when "Begin" was pressed.</param>
    private async Task BeginSittingAsync(Moment made)
    {
        var userId = ReactiveScope.UserId;
        await RefreshFamilyAsync(userId);
        Put put;
        bool isFirstEver;

        lock (_gate)
        {
            if (!_desk.Value.IsLoaded)
            {
                throw new UserException(W("m.book.cant"));
            }

            // Nothing can be saved for an account that has been erased, so nothing is told for it
            if (_isGone)
            {
                throw new UserException(W("m.account.gone"));
            }

            // Pressed on a page that showed a book since deleted: nothing begins
            if (made.Book != _number)
            {
                return;
            }

            // Another page of the teller has begun the sitting already
            if (_sitting.Length > 0)
            {
                return;
            }

            _sitting = NewId();
            _fresh.Clear();
            _interview = new Interview(_tongue);
            _interview.Remember(_saids.Select(s => s.Asked).Where(a => a.Length > 0));
            isFirstEver = _saids.Count == 0;
            put = _interview.Begin(Waiting().FirstOrDefault(), Books.Filled(_sentences));
            ShowBook();
        }

        Log.Instance.Info($"User {userId} began a sitting");
        SayAsync(userId, isFirstEver ? [(Ready.Welcome(Language()), true), Line(put)] : [Line(put)]).ObserveInBackground();
    }

    private static (string Words, bool IsOwn) Line(Put put) => (put.Text, put.Kind is PutKind.Opener or PutKind.FollowUp);

    /// <param name="made">The sitting that the page showed.</param>
    /// <param name="question">The number of the question that the page showed.</param>
    private async Task AnotherQuestionAsync(Moment made, int question)
    {
        var userId = ReactiveScope.UserId;
        Put put;

        lock (_gate)
        {
            // A press for a question that has been replaced since asks for nothing
            if (!made.IsStill(Here) || _interview is not { } interview || interview.Number != question)
            {
                return;
            }

            // A reader's question that was passed over goes to the end of the line, unless a refresh has found it deleted meanwhile
            if (interview.Now?.Family is { } passed)
            {
                FamilyQuestion.ToTheEnd(_questions, passed);
            }

            put = interview.Skip(Books.Filled(_sentences));
            ShowBook();
        }

        await SayAsync(userId, Line(put));
    }

    private async Task HearAgainAsync(Moment made, int question)
    {
        Put? put;

        lock (_gate)
        {
            put = made.IsStill(Here) && _interview?.Number == question ? _interview.Now : null;
        }

        if (put != null)
        {
            await SayAsync(ReactiveScope.UserId, Line(put));
        }
    }

    private async Task EndSittingAsync(Moment made)
    {
        lock (_gate)
        {
            if (!made.IsStill(Here) || _sitting.Length == 0)
            {
                return;
            }

            if (WhyNotEnd() is { } reason)
            {
                throw new UserException(W(reason));
            }

            _sitting = "";
            _interview = null;
            ShowBook();
        }

        Log.Instance.Info($"User {ReactiveScope.UserId} ended a sitting");
        SayAsync(ReactiveScope.UserId, (Ready.Goodbye(Language()), true)).ObserveInBackground();
    }

    /// <summary>Why the sitting can't end now, or null. Call it with the gate held.</summary>
    /// <returns>The key in <see cref="Texts"/> of the reason.</returns>
    private string? WhyNotEnd() => _listening > 0 ? "why.listening" : _writing > 0 ? "m.end.writing" : null;

    // Every typed passage asks the database and a model
    private readonly Allowance _typing = new(most: 10, TimeSpan.FromSeconds(60));

    /// <param name="made">The sitting that the page showed.</param>
    /// <param name="question">The number of the question that the page showed, which the typed words answer.</param>
    private async Task TypeAsync(Moment made, int question, string text)
    {
        var words = text.Trim();

        if (!words.Any(char.IsLetterOrDigit))
        {
            return;
        }

        if (words.Length > LongestTyped)
        {
            throw new UserException(W("m.too.long"));
        }

        if (!_typing.Take(ReactiveScope.UserId, DateTimeOffset.UtcNow))
        {
            throw new UserException(W("m.moment.send"));
        }

        var (userId, client, at) = (ReactiveScope.UserId, ReactiveScope.ClientId, DateTimeOffset.UtcNow);
        Interview interview;
        Put? asked;
        Tongue tongue;

        lock (_gate)
        {
            if (!made.IsStill(Here) || _sitting.Length == 0 || _interview is not { } now)
            {
                throw new UserException(W("m.ended.send"));
            }

            // Another page of the teller has moved on to another question since this one was written under. It stays in its field, and is not put under a question it does not answer
            if (now.Number != question)
            {
                throw new UserException(W("m.question.changed"));
            }

            // A second press with the same words under the same question, while the first is being written down or after it: the answer is in the book once
            if (!now.Takes(words))
            {
                return;
            }

            (interview, asked, tongue) = (now, now.Now, _tongue);
            _writing++;
            Show(d => d with { IsWriting = true });
        }

        var telling = new Telling(question);
        var clock = Stopwatch.StartNew();
        var isKept = false;

        try
        {
            var writing = await HearAsync(userId, client, words, made, asked, at, tongue, isTyped: true, isLast: true, telling);
            isKept = telling.End().Last != null;
            await EndTellingAsync(userId, client, made, asked, tongue, telling, writing, clock);
        }
        finally
        {
            lock (_gate)
            {
                if (!isKept)
                {
                    interview.GivesBack(words);
                }

                _writing = Math.Max(0, _writing - 1);
                Show(d => d with { IsWriting = _writing > 0 });
            }
        }
    }

    /// <summary>One piece of what the teller said, or what they typed, goes into the book as sentences made of their own words.</summary>
    /// <param name="began">The book and sitting in which they began to say it.</param>
    /// <param name="asked">The question that was on the page when they began.</param>
    /// <param name="at">When they began this piece.</param>
    /// <param name="isLast">Whether the telling ends with this piece, so that the next question can be written while the piece is tidied.</param>
    /// <param name="tongue">The language of the book when they began.</param>
    /// <param name="telling">The telling the piece belongs to, which is told what became of it.</param>
    /// <returns>The follow-up question that is being written for the end of the telling, or null when none was begun.</returns>
    private async Task<Task<string?>?> HearAsync(string userId, int client, string words, Moment began, Put? asked, DateTimeOffset at, Tongue tongue, bool isTyped, bool isLast, Telling telling)
    {
        bool wantsFollowUp;
        string[] earlier;

        lock (_gate)
        {
            if (began.Sitting.Length == 0 || !began.IsStill(Here))
            {
                // Nothing is kept of it, and the teller is told
                telling.Dropped();
                Tell(client, began.Book != _number ? "m.deleted.while" : "m.ended");
                return null;
            }

            wantsFollowUp = isLast && WantsFollowUp(telling, asked);
            earlier = Earlier();
        }

        // One of the day's thoughts pays for the tidying of the passage and its safety check
        var whyNotThought = await WhyNotAsync(userId, Costly.Thought);

        if (whyNotThought != null && isTyped)
        {
            // Nothing has been paid for a typed passage yet, so it is not taken, and it stays in its field
            throw new UserException(W(whyNotThought));
        }

        if (whyNotThought != null && telling.Tells())
        {
            // The spoken words are already written down. They go into the book as they were said, without a model, and unchecked
            Tell(client, "m.untidied");
        }

        var about = asked?.About ?? Chapter.Other;
        var year = DateTime.UtcNow.Year;
        var tidying = whyNotThought == null ? TidyAsync(userId, words, about, tongue) : Task.FromResult<IReadOnlyList<Draft>?>(null);
        var checking = whyNotThought == null ? CheckAsync(words) : Task.FromResult(Check.Unchecked);
        // The follow-up is written and checked while the passage is tidied, so that the question comes soon after the sentences.
        // After a long telling it is written from the earlier pieces as well
        var heard = telling.Words;
        var writing = wantsFollowUp && whyNotThought == null ? WrittenAsync(userId, heard.Length > 0 ? $"{heard} {words}" : words, earlier, tongue) : null;
        var drafts = await tidying;
        var held = drafts == null ? null : Faithful.Hold(words, drafts, about, year, tongue);

        if (drafts != null && held == null)
        {
            Log.Instance.Info($"A tidying for user {userId} did not keep to their words, so the plain one is used");
        }

        var traced = held ?? Faithful.Plainly(words, about, year, tongue);

        if (traced.Count == 0)
        {
            // Only sounds of thinking: there is nothing to put in the book. A typed answer says so; a spoken piece is one among others, and the end of the telling says what was heard
            if (isTyped && telling.Tells())
            {
                Tell(client, "m.typed.none");
            }

            return writing;
        }

        var saidId = NewId();
        var said = new Said(saidId, began.Sitting, at.ToUnixTimeMilliseconds(), words, asked?.Family == null ? asked?.Text ?? "" : "", asked?.Family?.Id, await checking, DateOnly.FromDateTime(at.UtcDateTime), isTyped, asked?.Follows);
        var sentences = traced.Select((t, n) => new Sentence($"{saidId}{n.ToString(CultureInfo.InvariantCulture)}", saidId, n, t.Text, t.Span.First, t.Span.Last, t.Chapter, t.Year, t.Place, t.IsQuote, false)).ToList();

        lock (_gate)
        {
            // The sitting may have ended, or the data been deleted, while the passage was tidied
            if (!began.IsStill(Here))
            {
                telling.Dropped();
                Tell(client, began.Book != _number ? "m.deleted.while" : "m.ended");
                return writing;
            }

            _saids.Add(said);
            _saids.Sort((a, b) => a.Seq.CompareTo(b.Seq));
            _sentences.AddRange(sentences);
            _fresh.AddRange(sentences.Select(s => s.Text));
            _fresh.RemoveRange(0, Math.Max(0, _fresh.Count - MostFresh));
            _unsaved++;
            telling.Heard(words, traced.Select(t => t.Chapter), saidId);
            ShowBook();
        }

        Log.Instance.Info(FormattableString.Invariant($"A passage of user {userId} became {sentences.Count} sentences ({(held != null ? "tidied by the model" : "plainly")})"));
        KeepSaidAsync(userId, said, sentences, at, tongue).ObserveInBackground();
        return writing;
    }

    /// <summary>Whether a model is asked to write the question that follows this telling. Call it with the gate held.</summary>
    private bool WantsFollowUp(Telling telling, Put? asked) =>
        _interview is { } interview && interview.Number == telling.Question && interview.WantsFollowUp(Waiting().Any(q => q.Id != asked?.Family?.Id));

    /// <summary>The interviewer's questions that have been answered. Call it with the gate held.</summary>
    private string[] Earlier() => [.. _saids.Select(s => s.Asked).Where(a => a.Length > 0)];

    /// <summary>
    /// The end of a telling: the microphone has closed, or a typed answer has been dealt with. The page is told once what was not heard,
    /// and when something of the telling is in the book, the interviewer asks the next question.
    /// </summary>
    /// <param name="writing">The follow-up that the last piece began to write, or null when that piece had no words or was not heard.</param>
    /// <param name="clock">Started when the words of the last piece were there.</param>
    private async Task EndTellingAsync(string userId, int client, Moment began, Put? asked, Tongue tongue, Telling telling, Task<string?>? writing, Stopwatch clock)
    {
        var ending = telling.End();

        if (ending.Say != null)
        {
            Tell(client, ending.Say);
        }

        if (!ending.AsksNext)
        {
            return;
        }

        if (writing == null)
        {
            bool wantsFollowUp;
            string[] earlier;

            lock (_gate)
            {
                (wantsFollowUp, earlier) = (began.IsStill(Here) && WantsFollowUp(telling, asked), Earlier());
            }

            // The last piece was silence or was not caught, so the follow-up is written from the pieces before it
            writing = wantsFollowUp ? WrittenAsync(userId, ending.Words, earlier, tongue) : Task.FromResult<string?>(null);
        }

        var written = await writing;
        Put? next = null;

        lock (_gate)
        {
            // Every late result carries what it was made for. The next question is put only when the sitting is the same, the question the telling began under is still the one on the page,
            // and the teller has not begun to talk again
            if (began.IsStill(Here) && _interview is { } interview && _listening == 0)
            {
                next = interview.AnsweredAt(telling.Question, ending.About, Waiting().FirstOrDefault(), written, Books.Filled(_sentences), ending.Last);

                if (next != null)
                {
                    ShowBook();
                }
            }
        }

        Log.Instance.Info(FormattableString.Invariant($"A telling of user {userId} was followed by the next question ({next?.Kind.ToString() ?? "none"}) {clock.Elapsed.TotalSeconds:0.0} s after its last words were there"));

        if (next != null)
        {
            // Not waited for: the passage is written down, whatever the voice does
            SayAsync(userId, Line(next)).ObserveInBackground();
        }
    }

    /// <summary>Has a model write a follow-up question, and once more with the reason when the rules refuse its first.</summary>
    /// <param name="words">What the teller has just said.</param>
    /// <returns>A follow-up question that the rules and the safety check pass, or null.</returns>
    private async Task<string?> WrittenAsync(string userId, string words, IReadOnlyCollection<string> earlier, Tongue tongue)
    {
        // A name or a figure in the question has to be in the answer it follows: one from earlier in the book may belong to somebody else
        var said = Words.Of(words).ToHashSet(StringComparer.Ordinal);
        string? refused = null;

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            if (await ProposeAsync(userId, words, earlier, refused, tongue) is not { Length: > 0 } question)
            {
                return null;
            }

            string? reason;

            lock (_gate)
            {
                reason = Asking.WhyNot(question, said, _interview?.Asked ?? new HashSet<string>(), tongue);
            }

            // The safety check reads the question while the second reading does
            var checking = reason == null ? CheckAsync(question) : Task.FromResult(Check.Unchecked);

            // Outside English the rules can't compare the question's words with the answer's, so a second reading by a model decides whether it presumes.
            // A reading that fails counts as one that refuses
            if (reason == null && tongue != Tongue.English && await PresumesAsync(userId, words, question, tongue))
            {
                reason = "presumes, by the second reading";
            }

            if (reason == null)
            {
                // A question that nobody could check is not asked: one of the interviewer's own takes its place
                var check = await checking;

                if (check != Check.Passed)
                {
                    Log.Instance.Info($"A follow-up question for user {userId} was not asked: {(check == Check.Refused ? "refused by the safety check" : "not checked")}");
                    return null;
                }

                return question;
            }

            Log.Instance.Info($"A follow-up question for user {userId} was not asked: {reason}");
            refused = reason;
        }

        return null;
    }

    /// <summary>Saves what the page already shows, and tries again when that fails.</summary>
    /// <param name="since">When the teller began to say it.</param>
    private async Task KeepSaidAsync(string userId, Said said, IReadOnlyList<Sentence> sentences, DateTimeOffset since, Tongue tongue)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                // Nothing that began before the person deleted their data is written after it, by this instance or by any other
                var saved = await _keeping.KeepAsync(userId, since, async () => await SaveSaidAsync(userId, said, sentences, since, tongue) ? said.Id : null);

                lock (_gate)
                {
                    if (_saids.Any(s => s.Id == said.Id))
                    {
                        _unsaved = Math.Max(0, _unsaved - 1);

                        if (saved == null)
                        {
                            _saids.RemoveAll(s => s.Id == said.Id);
                            _sentences.RemoveAll(s => s.SaidId == said.Id);
                        }

                        ShowBook();
                    }
                }

                if (saved == null)
                {
                    // The database refused it: the person deleted their data, or their account was erased, and word of it has not reached this instance
                    await RecheckForgottenAsync();
                }

                return;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save a passage of user {userId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, attempt * attempt * 2)), app.StoppingToken);
            }
        }

        Log.Instance.Error($"A passage of user {userId} was not saved after {SaveAttempts} attempts");

        lock (_gate)
        {
            if (_saids.Any(s => s.Id == said.Id))
            {
                _unsaved = Math.Max(0, _unsaved - 1);
                _lost++;
                ShowBook();
                Tell(null, "m.lost");
            }
        }
    }
}

/// <summary>A person's answers, their links, and how a person is forgotten.</summary>
public partial class FootnoteApp
{
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached or gave no scores. An answer that could not be checked gets no link.</summary>
        NotChecked,
    }

    /// <summary>What a page says in place of an answer that it can't show.</summary>
    /// <param name="IsFailed">The database could not be read. Otherwise the answer is private or gone.</param>
    private sealed record Missing(string Id, bool IsFailed);

    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    [Ikon.Teleport.Teleport]
    private sealed partial record Gone(string AnswerId);

    // Every instance hears these. A person's own instance has their documents and pages in memory, and a reader's instance has the shared answer
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();
    private static readonly GlobalSignal<Gone> AnswerGone = new();

    // When this instance last cleared its person's things, in milliseconds
    private long _clearedAt;

    private readonly ClientReactive<Missing?> _missing = new(null);

    // The answer that a page is opening, for the page to say so. Whether a slow read may still change the page is decided by the page's turn
    private readonly ClientReactive<string?> _opening = new(null);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<AnswerCard>> _earlier = new([]);

    /// <summary>Opens a saved answer: one's own with its documents, or somebody else's that has a link, with its quoted words only.</summary>
    /// <param name="byLink">The page was opened by the answer's address. Such a page says so when the answer is gone, and any other stays as it is.</param>
    private async Task OpenAnswerAsync(int client, string userId, string id, bool byLink)
    {
        // What cannot be an id is not looked up
        if (!Stored.MayBeId(id))
        {
            _missing.SetFor(client, new Missing("", false));
            return;
        }

        // Whatever the person does on the page while this is read begins another turn, and the answer is then not put on the page
        var (turn, began) = (Turn(client), DateTimeOffset.UtcNow);
        _opening.SetFor(client, id);
        AnswerRow? row;

        try
        {
            row = await ReadAnswerAsync(id, userId).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Answer {Short(id)} could not be read for user {userId}: {e.GetType().Name}");
            Fail(true);
            return;
        }

        if (app.Clients[client] == null || !_turns.IsStill(client, turn))
        {
            return;
        }

        // One's own answer that was read before one's data was deleted is gone
        if (row == null || Read(row.Answer) is not { } answer || (row.IsMine && _keeping.IsForgottenSince(userId, began)))
        {
            Fail(false);
            return;
        }

        _opening.SetFor(client, null);
        _missing.SetFor(client, null);
        _asking.SetFor(client, null);
        Hush(client);

        if (!row.IsMine)
        {
            // A reader gets what Answer.ForReader leaves: the quoted words with the page or paragraph number, and the document's name when it was checked
            answer = answer.ForReader(row.IsNamed);
            _open.SetFor(client, null);
            _answer.SetFor(client, new Shown(new object(), answer, JsonSerializer.Serialize(answer, Stored.Json), id, row.IsShared, true, row.IsNamed));
            return;
        }

        var shown = new Shown(new object(), answer, JsonSerializer.Serialize(answer, Stored.Json), id, row.IsShared, false, row.IsNamed);

        // One's own answer opens among the documents it was asked of
        var isMine = answer.Notes.Any(n => Samples.Of(n.Doc) == null);

        if (_mine.Value.Count == 0)
        {
            // The page has "Yours" also when the answer is about the ready documents. Only an answer about one's own waits for the list
            var listing = LoadMineAsync(userId);

            if (isMine)
            {
                await listing;
            }
            else
            {
                listing.ObserveInBackground();
            }
        }

        if (!_turns.IsStill(client, turn))
        {
            return;
        }

        _isMine.SetFor(client, isMine);
        _answer.SetFor(client, shown);

        if (answer.Notes.FirstOrDefault()?.Doc is { } doc)
        {
            await OpenDocAsync(client, userId, doc);
        }

        void Fail(bool isFailed)
        {
            if (app.Clients[client] == null || !_turns.IsStill(client, turn))
            {
                return;
            }

            _opening.SetFor(client, null);

            if (byLink)
            {
                _missing.SetFor(client, new Missing(id, isFailed));
            }
            else
            {
                _problem.SetFor(client, isFailed ? "That answer can't be read right now. Try again in a moment." : "That answer is gone.");
            }
        }
    }

    private static Answer? Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Answer>(json, Stored.Json) is { Question: not null, Sentences.Count: > 0, Notes: not null, Refused: not null } answer ? answer : null;
        }
        catch (JsonException)
        {
            // A row from an older version of the app may not be readable as an answer
            return null;
        }
    }

    /// <returns>False when the list could not be read, which the dialog then says instead of "No answers yet".</returns>
    private async Task<bool> LoadEarlierAsync(string userId)
    {
        if (userId != UserId)
        {
            return true;
        }

        var began = DateTimeOffset.UtcNow;

        try
        {
            var earlier = await ReadAnswersAsync(userId).WaitAsync(LongestRead);

            // A list that was read before the person deleted their data would show the deleted answers
            if (!_keeping.IsForgottenSince(userId, began))
            {
                _earlier.Value = earlier;
            }

            return true;
        }
        catch (Exception e)
        {
            // The page works without the list, and the dialog says that it can't be read
            Log.Instance.Warning($"The answers of user {userId} could not be listed: {e.GetType().Name}");
            return false;
        }
    }

    /// <summary>Gives the answer on the page a link, after a safety model has read every word that a reader would see: the question, the sentences and the quoted words. An answer that could not be checked gets none.
    /// The names of its documents are checked by themselves, and a reader sees them only when they passed.</summary>
    private async Task ShareAsync()
    {
        var userId = ReactiveScope.UserId;

        if (_answer.Value is not { IsReader: false, Id: { } id, Answer: { } answer })
        {
            return;
        }

        var words = answer.Words().ToList();

        if (words.Select(Decency.Address).FirstOrDefault(a => a != null) is { } address)
        {
            throw new UserException($"An answer that shows a link, an email address or a phone number can't be shared. This one has \u201C{address}\u201D in it.");
        }

        if (await WhyNotAsync(userId, Costly.Link) is { } reason)
        {
            throw new UserException(reason);
        }

        switch (await CheckAsync(userId, string.Join("\n", words)))
        {
            case Checked.Refused:
                throw new UserException("This answer can't be given a link.");
            case Checked.NotChecked:
                throw new UserException("A link can't be made right now. Try again in a moment.");
        }

        // A file's name is the person's own words too. One that holds an address, is refused or could not be checked is left out of the link, and the page says so
        var names = answer.Names().ToList();
        var isNamed = names.All(n => Decency.Address(n) == null) && await CheckAsync(userId, string.Join("\n", names)) == Checked.Passed;

        if (!await SetSharedAsync(id, userId, true, isNamed))
        {
            throw new UserException("The answer was deleted, so it got no link.");
        }

        SetShared(id, true, isNamed);
    }

    private async Task UnshareAsync()
    {
        if (_answer.Value is not { IsReader: false, Id: { } id })
        {
            return;
        }

        if (!await SetSharedAsync(id, ReactiveScope.UserId, false, false))
        {
            throw new UserException("This answer is gone.");
        }

        SetShared(id, false, false);
        await TellGoneAsync([id]);
    }

    private void SetShared(string id, bool isShared, bool isNamed)
    {
        foreach (var page in app.Clients)
        {
            if (_answer.ValueFor(page.SessionId) is { IsReader: false } shown && shown.Id == id)
            {
                _answer.SetFor(page.SessionId, shown with { IsShared = isShared, IsNamed = isNamed });
            }
        }
    }

    /// <summary>Tells every instance that answers are no longer shared or are gone, so that a page which reads one by its link stops showing it.</summary>
    private static async Task TellGoneAsync(IReadOnlyList<string> answers)
    {
        foreach (var answer in answers)
        {
            try
            {
                await AnswerGone.PublishAsync(new Gone(answer));
            }
            catch (Exception e)
            {
                // The link is stopped in the database. A page that already shows the answer shows it until it is opened again
                Log.Instance.Warning($"Other pages were not told that answer {Stored.Short(answer)} is no longer shared: {e.GetType().Name}");
            }
        }
    }

    private void HearGone(Gone gone)
    {
        foreach (var page in app.Clients)
        {
            if (_answer.ValueFor(page.SessionId) is { IsReader: true } shown && shown.Id == gone.AnswerId)
            {
                Hush(page.SessionId);
                _answer.SetFor(page.SessionId, null);
                _missing.SetFor(page.SessionId, new Missing(gone.AnswerId, false));
            }
        }
    }

    private async Task<Checked> CheckAsync(string userId, string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheck);
                var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                // An answer without scores is no check
                return scores.Count == 0 ? Checked.NotChecked : Decency.MayShow(scores) ? Checked.Passed : Checked.Refused;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} at a safety check for user {userId} failed: {e.GetType().Name}");
            }
        }

        return Checked.NotChecked;
    }

    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A document or an answer that is still on its way would write a row for them again, and their open pages still show their things.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    /// <summary>Deletes what the database has of a person, and tells every instance. The one that asks may not be the person's own: the deletion of an account runs in an instance without a person.</summary>
    private async Task ForgetEverywhereAsync(string userId)
    {
        var at = DateTimeOffset.UtcNow;
        IReadOnlyList<string> shared = [];
        await _keeping.ForgetAsync(userId, at, async () => shared = await DeletePersonAsync(userId, at));
        await ClearAsync(userId, at);

        try
        {
            await SomebodyForgotten.PublishAsync(new Forgotten(userId, at.ToUnixTimeMilliseconds()));
        }
        catch (Exception e)
        {
            // The rows are deleted, and the mark in the database keeps every instance from saving anything that began before. Pages that are open elsewhere show what they had until they are opened again
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }

        await TellGoneAsync(shared);
    }

    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody).ObserveInBackground(e => Log.Instance.Warning($"The pages of user {somebody.UserId} were not cleared after a deletion: {e.GetType().Name}"));

    private async Task HearForgottenAsync(Forgotten somebody)
    {
        if (somebody.UserId != UserId)
        {
            return;
        }

        var at = DateTimeOffset.FromUnixTimeMilliseconds(somebody.At);

        // The rows are deleted already. This instance learns the time, so that nothing of the person's that began before it is saved or shown here
        await _keeping.ForgetAsync(somebody.UserId, at, () => Task.CompletedTask);
        await ClearAsync(somebody.UserId, at);
    }

    /// <summary>Takes everything of a person out of this instance's memory and off its pages, when it is that person's instance.</summary>
    private async Task ClearAsync(string userId, DateTimeOffset at)
    {
        // Once for each deletion: the instance that deleted hears its own word too
        if (userId != UserId || Interlocked.Exchange(ref _clearedAt, at.ToUnixTimeMilliseconds()) >= at.ToUnixTimeMilliseconds())
        {
            return;
        }

        _loaded.Clear();
        _drawn.Clear();
        _mine.Value = [];
        _earlier.Value = [];

        foreach (var page in app.Clients)
        {
            var client = page.SessionId;

            // What is still being read, opened or answered is not shown when it is ready, and it is not saved
            Turn(client);
            _adding.SetFor(client, null);
            _question.SetFor(client, "");
            _pasteName.SetFor(client, "");
            _pasteText.SetFor(client, "");
            _isPasting.SetFor(client, false);
            _isEarlier.SetFor(client, false);
            Hush(client);

            // A page that reads somebody else's answer has nothing of this person's on it
            if (_answer.ValueFor(client) is not { IsReader: true })
            {
                await OpenSamplesAsync(client);
            }
        }
    }
}

/// <summary>From a file to a story: reading, drafting, rewriting, and showing the rows behind a figure.</summary>
public partial class FrontPageApp
{
    private const long LargestFile = 8 * 1024 * 1024;

    // 'ikon model show' says what a model does with what it is sent: never put one here that trains on it
    private const LLMModel Writer = LLMModel.Claude45Haiku;

    // In these regions the writer runs on Amazon Bedrock, which keeps nothing of a call. Without them it would run at Anthropic, which keeps prompts for 30 days
    private static readonly ModelRegion[] WriterRegions = [ModelRegion.Eu, ModelRegion.Us];

    private static readonly TimeSpan LongestDraft = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);
    private const int RowsShown = 40;

    /// <summary>What a page shows. IsLoaded is false while the story is being read, so that the page can tell this from a story that is gone.</summary>
    /// <param name="Json">The story as the browser draws it.</param>
    /// <param name="Note">Something the person has to know about this story, such as that the AI could not write it.</param>
    private sealed record StoryPage(bool IsLoaded, string? Id, int Version, Story? Story, string Json, bool IsShared, bool IsMine, bool IsSample, bool IsFailed, string Name, string Note = "");

    /// <summary>A file on its way to a story, as the page that sent it sees it.</summary>
    /// <param name="Turn">The turn at the desk that this file has. It tells this file from one that the page sends later.</param>
    /// <param name="Found">The findings so far, by their titles.</param>
    private sealed record Wait(Turn Turn, string Name, IReadOnlyList<string> Found, string Stage);

    /// <summary>A file that is still arriving, and the page that sends it.</summary>
    private sealed record Arrival(int Client, Turn Turn);

    private readonly ClientReactive<StoryPage?> _page = new(null);
    private readonly ClientReactive<Wait?> _wait = new(null);

    // The rows behind one figure, as the page asked for them. The page shows them only beside the figure they belong to
    private readonly ClientReactive<string> _rows = new("");

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Card>> _mine = new([]);

    // One story at a time is written for a person, whichever of their pages asked. The reactive is what the pages show of it
    private readonly Reactive<bool> _isWriting = new(false);
    private readonly Desks _desks = new();

    // The file that is still arriving, or null
    private Arrival? _arrival;

    // The file of the story that was opened last, read again from the database when a page asks for rows
    private readonly SemaphoreSlim _reading = new(1, 1);
    private (string Id, Sheet Sheet)? _read;

    private Task<IReadOnlyDictionary<string, (Sheet Sheet, Story Story)>> _samples = Task.FromResult<IReadOnlyDictionary<string, (Sheet, Story)>>(new Dictionary<string, (Sheet, Story)>());

    /// <summary>The files that come with the app. Each story is put together again from its file and its draft, so a sentence that the file no longer bears out is not printed here either.</summary>
    private async Task<IReadOnlyDictionary<string, (Sheet Sheet, Story Story)>> LoadSamplesAsync()
    {
        var samples = new Dictionary<string, (Sheet, Story)>();

        foreach (var sample in Samples.All)
        {
            try
            {
                var sheet = Sheet.Open(new MemoryStream(await app.Files.Private.ReadBytesAsync(sample.Path)), sample.File);
                var draft = JsonSerializer.Deserialize<Draft>(await app.Files.Private.ReadTextAsync(sample.DraftPath), Stored.Json);
                var reading = Desk.Read(sheet);
                var story = Editor.Edit(sheet, reading, draft);

                if (story.LeftOut.Count > 0)
                {
                    Log.Instance.Warning($"{story.LeftOut.Count} sentences of the ready story {sample.Id} are no longer borne out by its file and are not printed");
                }

                // Under a ready story nothing is listed as left out: its draft was written once, long before this reader came
                samples[sample.Id] = (sheet, story with { LeftOut = [] });
            }
            catch (Exception e)
            {
                Log.Instance.Error($"The ready story {sample.Id} could not be made: {e.GetType().Name}");
            }
        }

        return samples;
    }

    private static StoryPage Shown(string id, int version, Story story, bool isShared, bool isMine, bool isSample, string name, string note = "") =>
        new(true, id, version, story, JsonSerializer.Serialize(story, Stored.Json), isShared, isMine, isSample, false, name, note);

    private static StoryPage Gone(string? id, bool isFailed = false) => new(true, id, 0, null, "", false, false, false, isFailed, "");

    private async Task OpenStoryAsync(int client, string userId, string id)
    {
        // Opening a story takes a page off a file that is still being written. That story is saved all the same, and is in the list when it is ready
        _wait.SetFor(client, null);
        _rows.SetFor(client, "");

        if (Samples.Of(id) is { } sample)
        {
            _page.SetFor(client, (await _samples).TryGetValue(id, out var ready) ? Shown(id, 1, ready.Story, false, false, true, sample.Name) : Gone(id, isFailed: true));
            return;
        }

        // What cannot be an id is not looked up, and its page says that the story is gone
        if (!Stored.MayBeId(id))
        {
            _page.SetFor(client, Gone(null));
            return;
        }

        _page.SetFor(client, new StoryPage(false, id, 0, null, "", false, false, false, false, ""));
        var began = DateTimeOffset.UtcNow;

        try
        {
            var row = await ReadStoryAsync(id, userId).WaitAsync(LongestRead);

            // "Delete my data" was pressed while the story was being read: what the database gave before the deletion is not shown after it
            if (row is { IsMine: true } && _keeping.IsForgottenSince(userId, began))
            {
                if (app.Clients[client] is { } still && IsOpening(client, id))
                {
                    await LeaveAsync(client, still.Parameters.Story == id);
                }

                return;
            }

            var story = row == null ? null : Read(row.Story);

            // The page may have been closed while the database was slow, or may have opened another story since
            if (app.Clients[client] != null && IsOpening(client, id))
            {
                _page.SetFor(client, row == null || story == null ? Gone(id) : Shown(id, row.Version, story, row.IsShared, row.IsMine, false, row.Name));
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Story {Short(id)} could not be read for user {userId}: {e.GetType().Name}");

            if (app.Clients[client] != null && IsOpening(client, id))
            {
                _page.SetFor(client, Gone(id, isFailed: true));
            }
        }
    }

    private static Story? Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Story>(json, Stored.Json) is { Parts.Count: > 0, Headline: not null, Standfirst: not null, Facts: not null, Limits: not null, LeftOut: not null } story ? story : null;
        }
        catch (JsonException)
        {
            // A row from an older version of the app is no story any more
            return null;
        }
    }

    /// <summary>Whether the page still waits for this story. A slow read must not replace a story that was opened after it.</summary>
    private bool IsOpening(int client, string id) => _page.ValueFor(client) is { IsLoaded: false } page && page.Id == id;

    private async Task LoadMineAsync(string userId)
    {
        if (userId != UserId)
        {
            return;
        }

        var began = DateTimeOffset.UtcNow;

        try
        {
            var mine = await ReadMineAsync(userId).WaitAsync(LongestRead);

            // A list that was read before "Delete my data" does not come back after it
            _mine.Value = _keeping.IsForgottenSince(userId, began) ? [] : mine;
        }
        catch (Exception e)
        {
            // The page works without the list. It is read again after the next story
            Log.Instance.Warning($"The stories of user {userId} could not be listed: {e.GetType().Name}");
        }
    }

    private string? WhyNotAdd() =>
        _isWriting.Value ? "A story is being written. Add the next file when it is done."
        : _mine.Value.Count >= MostStories ? $"You have {MostStories} stories, the most there can be. Delete one first."
        : null;

    private Task<FileUploadResult> UploadStartAsync(FileUploadStartArgs args)
    {
        var whyNot = Path.GetExtension(args.FileName).ToLowerInvariant() is not (".csv" or ".tsv" or ".txt" or ".xlsx" or ".xls") ? "Choose a CSV or Excel file." : WhyNotAdd();

        // The turn remembers when the file began to arrive. "Delete my data" pressed at any time after this keeps the file from being saved
        var turn = whyNot == null ? TryBeginWriting() : null;

        if (whyNot == null && turn == null)
        {
            whyNot = WhyNotAdd() ?? "A story is being written. Add the next file when it is done.";
        }

        _problem.Value = whyNot;

        if (turn != null)
        {
            Volatile.Write(ref _arrival, new Arrival(ReactiveScope.ClientId, turn));
            _wait.Value = new Wait(turn, Tidy(args.FileName), [], "Reading");
        }

        return Task.FromResult<FileUploadResult>(turn != null);
    }

    /// <summary>One story at a time. Two pages that begin in the same moment do not both get through.</summary>
    /// <returns>The turn at the desk, or null when a story is being written.</returns>
    private Turn? TryBeginWriting()
    {
        if (_desks.TryTake(DateTimeOffset.UtcNow) is not { } turn)
        {
            return null;
        }

        _isWriting.Value = true;
        return turn;
    }

    /// <summary>Frees the desk, if this turn still has it. A turn that was ended before changes nothing, so a late failure of one file does not end the writing of the next.</summary>
    private void EndWriting(Turn? turn)
    {
        if (_desks.GiveBack(turn))
        {
            _isWriting.Value = false;
        }
    }

    /// <summary>Takes the arriving file off the desk's list, if it is this page's. Null when the page has no file arriving.</summary>
    private Arrival? TakeArrival(int client) =>
        Volatile.Read(ref _arrival) is { } arrival && arrival.Client == client && ReferenceEquals(Interlocked.CompareExchange(ref _arrival, null, arrival), arrival) ? arrival : null;

    /// <summary>A page that closes while its file is still arriving never finishes the upload, so the desk is free again.</summary>
    private void Depart(int client) => EndWriting(TakeArrival(client)?.Turn);

    /// <summary>The page's upload failed on the way. Only its own file ends: a story that another page began in the meantime goes on.</summary>
    private void UploadFailed(string problem)
    {
        var arrival = TakeArrival(ReactiveScope.ClientId);
        EndWriting(arrival?.Turn);

        if (arrival != null && _wait.Value?.Turn == arrival.Turn)
        {
            _wait.Value = null;
        }

        _problem.Value = problem;
    }

    private async Task UploadCompleteAsync(FileUploadCompleteArgs args)
    {
        var client = ReactiveScope.ClientId;
        var userId = ReactiveScope.UserId;
        var arrival = TakeArrival(client);
        byte[]? bytes = null;

        try
        {
            // Without an arrival the desk was freed already, because the page had gone. Nothing says when this file began to arrive, so it is not made into a story
            if (arrival != null)
            {
                bytes = await File.ReadAllBytesAsync(args.LocalTempFilePath!);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A file of user {userId} could not be taken from where it arrived: {e.GetType().Name}");
            EndWriting(arrival!.Turn);
            StillWaiting(client, arrival.Turn, _ => null);
            _problem.Value = "The file didn't arrive. Try again.";
        }
        finally
        {
            try
            {
                File.Delete(args.LocalTempFilePath!);
            }
            catch (Exception e)
            {
                // The platform clears its temporary folder itself. The story does not depend on this
                Log.Instance.Warning($"A temporary file could not be deleted: {e.GetType().Name}");
            }
        }

        if (arrival == null || bytes == null)
        {
            return;
        }

        // The page is free again while the story is written
        WriteAsync(client, userId, arrival.Turn, Tidy(args.FileName), Path.GetExtension(args.FileName).ToLowerInvariant(), bytes).ObserveInBackground(e => Log.Instance.Error($"Writing a story for user {userId} failed: {e.GetType().Name}"));
    }

    /// <summary>A file's name as the person's own list shows it. It is never part of a story.</summary>
    private static string Tidy(string fileName)
    {
        var name = Regex.Replace(Path.GetFileNameWithoutExtension(fileName), @"[\p{C}<>]+", " ").Trim();
        return name.Length == 0 ? "File" : name.Length > 60 ? name[..60] : name;
    }

    private async Task WriteAsync(int client, string userId, Turn turn, string name, string ext, byte[] bytes)
    {
        // When the file began to arrive, not when it was all here: a deletion in between covers it
        var since = turn.Since;

        try
        {
            // "Delete my data" was pressed while the file was arriving, so it is not read, not sent to a model and not kept
            if (_keeping.IsForgottenSince(userId, since))
            {
                return;
            }

            if (bytes.Length > LargestFile)
            {
                throw new PressException($"The file is larger than {LargestFile / 1024 / 1024} MB.");
            }

            var (sheet, reading) = await Task.Run(() =>
            {
                var sheet = Sheet.Open(new MemoryStream(bytes), $"file{ext}");
                return (sheet, Desk.Read(sheet));
            });

            if (Editor.WhyNoStory(reading) is { } nothing)
            {
                throw new PressException(nothing);
            }

            if (reading.Refused > 0)
            {
                Log.Instance.Warning($"{reading.Refused} findings of a file of user {userId} were left out because a figure did not come out of the rows a second time");
            }

            // The desk's own story is put together once before the day's count and the model: a file that the desk cannot print costs the person nothing
            Editor.Edit(sheet, reading, null);

            if (await WhyNotAsync(userId, Costly.Story) is { } reason)
            {
                throw new PressException(reason);
            }

            StillWaiting(client, turn, w => w with { Found = [.. reading.Findings.Select(f => f.Title)], Stage = "Writing" });
            var draft = await DraftAsync(userId, reading);

            // "Delete my data" was pressed while the file was on its way, so nothing of it is kept or shown
            if (_keeping.IsForgottenSince(userId, since))
            {
                return;
            }

            var story = Editor.Edit(sheet, reading, draft);
            var id = NewId();
            var saved = await KeepStoryAsync(id, userId, name, story, bytes, ext, since);

            if (saved == Saved.Forgotten)
            {
                return;
            }

            if (saved != Saved.Kept)
            {
                throw new PressException(saved == Saved.Full ? $"You have {MostStories} stories, the most there can be. Delete one first." : "The story couldn't be saved. Try the file again in a moment.");
            }

            await _reading.WaitAsync();

            try
            {
                _read = (id, sheet);
            }
            finally
            {
                _reading.Release();
            }

            await LoadMineAsync(userId);

            // Only the page that still waits for this file is taken to the story. One that opened something else finds it in the list
            if (app.Clients[client] != null && _wait.ValueFor(client)?.Turn == turn)
            {
                _rows.SetFor(client, "");
                _page.SetFor(client, Shown(id, 1, story, false, true, false, name, draft == null ? "The AI couldn't write this one, so the desk wrote it in its own plain sentences. “Write again” asks the AI once more." : ""));
            }
        }
        catch (Exception e)
        {
            if (e is not PressException)
            {
                Log.Instance.Error($"Writing a story for user {userId} failed: {e.GetType().Name}");
            }

            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, e is PressException ? e.Message : "That didn't work. Try the file again.");
            }
        }
        finally
        {
            EndWriting(turn);
            StillWaiting(client, turn, _ => null);
        }
    }

    /// <summary>Changes what the page shows of a file on its way, unless the page has gone or has turned to something else.</summary>
    private void StillWaiting(int client, Turn turn, Func<Wait, Wait?> change)
    {
        if (app.Clients[client] != null && _wait.ValueFor(client) is { } wait && wait.Turn == turn)
        {
            _wait.SetFor(client, change(wait));
        }
    }

    /// <returns>Null when the story could not be saved after every attempt.</returns>
    private async Task<Saved?> KeepStoryAsync(string id, string userId, string name, Story story, byte[] bytes, string ext, DateTimeOffset since)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                // Nothing that arrived before the person deleted their data is written after it, by this instance or by any other
                var saved = await _keeping.KeepAsync(userId, since, async () => (object?)await SaveStoryAsync(id, userId, name, story, bytes, ext, since));
                return saved is Saved kept ? kept : Saved.Forgotten;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save story {Short(id)} of user {userId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
            }
        }

        Log.Instance.Error($"Story {Short(id)} of user {userId} was not saved after {SaveAttempts} attempts");
        return null;
    }

    /// <returns>A draft, or null when the model fails or takes too long. The desk then writes the story itself.</returns>
    private async Task<Draft?> DraftAsync(string userId, Reading reading)
    {
        try
        {
            async Task<Draft> Write() => await Emerge.Run<Draft>(Writer, pass =>
            {
                pass.SystemPrompt = Brief.Guide;
                pass.Command = Brief.Of(reading);
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestDraft;
                pass.Regions = WriterRegions;
            });

            // The model's own limit does not count the time it takes to connect
            var started = Stopwatch.StartNew();
            var draft = await Write().WaitAsync(LongestDraft, app.StoppingToken);
            Log.Instance.Debug(FormattableString.Invariant($"A draft for user {userId} took {started.Elapsed.TotalSeconds:0.0} s"));
            return draft;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"No draft for a story of user {userId}: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>The file of one of the person's stories, read again. A ready story's file is in memory already.</summary>
    private async Task<Sheet?> SheetOfAsync(string id, string userId, bool isSample)
    {
        if (isSample)
        {
            return (await _samples).TryGetValue(id, out var sample) ? sample.Sheet : null;
        }

        await _reading.WaitAsync();

        try
        {
            if (_read is { } read && read.Id == id)
            {
                return read.Sheet;
            }

            var began = DateTimeOffset.UtcNow;

            // A file that was read before "Delete my data" is not kept in memory after it
            if (await ReadFileAsync(id, userId).WaitAsync(LongestRead) is not { } file || _keeping.IsForgottenSince(userId, began))
            {
                return null;
            }

            var sheet = await Task.Run(() => Sheet.Open(new MemoryStream(file.File), $"file{file.Ext}"));
            _read = (id, sheet);
            return sheet;
        }
        finally
        {
            _reading.Release();
        }
    }

    /// <summary>Asks the model for other words around the same figures. The page says which wording it was looking at, and a press that was made for an earlier wording does nothing.</summary>
    private async Task RewriteAsync(string id, int version)
    {
        var userId = ReactiveScope.UserId;

        if (_page.Value is not { IsMine: true } page || page.Id != id || page.Version != version)
        {
            return;
        }

        if (TryBeginWriting() is not { } turn)
        {
            throw new UserException("A story is being written. Try again when it is done.");
        }

        try
        {
            if (await SheetOfAsync(id, userId, false) is not { } sheet)
            {
                throw new UserException("This story is gone.");
            }

            if (await WhyNotAsync(userId, Costly.Rewrite) is { } reason)
            {
                throw new UserException(reason);
            }

            var reading = await Task.Run(() => Desk.Read(sheet));

            if (await DraftAsync(userId, reading) is not { } draft)
            {
                throw new UserException("The AI couldn't write this time. The story is as it was.");
            }

            var story = Editor.Edit(sheet, reading, draft);

            if (await ReplaceStoryAsync(id, userId, version, story) is not { } hadLink)
            {
                throw new UserException("The story changed or was deleted on another page, so the new wording was not kept.");
            }

            // Whether it had a link is what the database says at the moment the wording is replaced. The page may have shown the story before another page shared it
            var note = hadLink ? "The link was switched off, because nobody has checked the new wording. Share the story again to check it." : "";

            // Every page of the person that shows this story gets the new wording, and is told when its link is gone
            foreach (var other in app.Clients)
            {
                if (_page.ValueFor(other.SessionId) is { IsMine: true } shown && shown.Id == id)
                {
                    _rows.SetFor(other.SessionId, "");
                    _page.SetFor(other.SessionId, Shown(id, version + 1, story, false, true, false, shown.Name, note));
                }
            }

            await LoadMineAsync(userId);
        }
        finally
        {
            EndWriting(turn);
        }
    }

    /// <summary>The rows behind one number of a figure's working, with the number taken from exactly those rows once more. Only the owner of the file gets them, and anybody for a ready story.</summary>
    private async Task ShowRowsAsync(RowsAsk ask)
    {
        var client = ReactiveScope.ClientId;
        var userId = ReactiveScope.UserId;

        // A press that was made on a story or a wording that the page no longer shows is for nothing
        if (_page.Value is not { Story: { } story } page || page.Id != ask.Story || page.Version != ask.Version || !(page.IsMine || page.IsSample) || story.Facts.FirstOrDefault(f => f.Key == ask.Fact) is not { } fact
            || ask.Term < 0 || ask.Term >= fact.Working.Terms.Count)
        {
            return;
        }

        string answer;

        try
        {
            var sheet = await SheetOfAsync(ask.Story, userId, page.IsSample);
            answer = sheet == null ? Failed("The file of this story is gone.") : JsonSerializer.Serialize(RowsOf(sheet, fact, ask), Stored.Json);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The rows of a figure in story {Short(ask.Story)} could not be read for user {userId}: {e.GetType().Name}");
            answer = Failed("The rows can't be read right now. Try again in a moment.");
        }

        // The page may have turned to another story while the file was read
        if (app.Clients[client] != null && _page.ValueFor(client) is { } now && now.Id == ask.Story && now.Version == ask.Version)
        {
            _rows.SetFor(client, answer);
        }

        string Failed(string why) => JsonSerializer.Serialize(new { story = ask.Story, version = ask.Version, fact = ask.Fact, term = ask.Term, problem = why }, Stored.Json);
    }

    private static object RowsOf(Sheet sheet, Fact fact, RowsAsk ask)
    {
        var term = fact.Working.Terms[ask.Term];
        var isLink = fact.Working.Op == "link";
        var other = isLink ? fact.Working.Terms[1 - ask.Term].From.Column : -1;
        var rows = isLink
            ? sheet.Rows.Select((row, index) => (Index: index, Row: row)).Where(r => r.Row[term.From.Column] is double && r.Row[other] is double).ToList()
            : Proofs.RowsOf(sheet, term.From).Select(r => (r.Index, r.Row)).ToList();
        var columns = term.From.Where.Select(w => w.Column).Append(term.From.Group?.Column ?? -1).Append(term.From.Column).Append(other).Where(c => c >= 0).Distinct().ToList();
        var grains = new Dictionary<int, Grain>();

        foreach (var filter in term.From.Where.Append(term.From.Group).OfType<Filter>())
        {
            grains[filter.Column] = filter.Grain;
        }

        // The first columns that are not amounts say which row it is: a date, a channel, a name
        var telling = Enumerable.Range(0, sheet.Columns.Count).Where(c => sheet.Columns[c].Kind != Kind.Number && !columns.Contains(c)).Take(Math.Max(0, 4 - columns.Count)).ToList();
        columns = [.. telling.Concat(columns).Order().Where(c => c != term.From.Column && c != other), .. new[] { term.From.Column, other }.Where(c => c >= 0).Distinct()];

        var again = isLink ? rows.Count : Proofs.Take(sheet, term.From);
        return new
        {
            story = ask.Story,
            version = ask.Version,
            fact = ask.Fact,
            term = ask.Term,
            heads = columns.Select(c => sheet.Columns[c].Name),
            numbers = columns.Select(c => sheet.Columns[c].Kind == Kind.Number),
            rows = rows.Take(RowsShown).Select(r => columns.Select(c => r.Row[c] switch
            {
                null => "",
                double number => Print.Exact(number),
                DateTime date => Proofs.Label(date, grains.GetValueOrDefault(c, sheet.Columns[c].Grain)),
                var text => (string)text,
            }).Prepend(Print.Count(r.Index < sheet.Lines.Count ? sheet.Lines[r.Index] : r.Index + 1))),
            count = rows.Count,
            more = Math.Max(0, rows.Count - RowsShown),
            again = isLink ? Print.Count(again) : Print.Exact(again),
            matches = isLink || Proofs.Same(again, term.Value),
        };
    }
}

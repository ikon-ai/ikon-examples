/// <summary>The desk: the sample mailbox, a person's own, how mail is added to it, and how each conversation is read by the model.</summary>
public partial class ClearDeskApp
{
    // This route keeps nothing of what it is sent and trains on nothing ('ikon model show <model>', data/ai/ai_models.json in the platform's repository).
    // Claude on Amazon Bedrock keeps nothing. Claude at Anthropic itself keeps what it is sent for a while, so the regions name the Bedrock route only.
    // Never put a model here whose route trains on what people send
    private const LLMModel Reader = LLMModel.Claude45Haiku;
    private static readonly ModelRegion[] ReaderRegions = [ModelRegion.Eu, ModelRegion.Us];

    private static readonly TimeSpan LongestReply = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(30);
    private static readonly string[] Kinds = [".mbox", ".eml", ".txt", ".mbx"];
    private const string SampleBox = "samples/tessaly.mbox";
    private const string SampleReplies = "samples/replies.json";

    /// <summary>The morning that the sample mailbox is sorted on, by the clock of the invented company. Its waits are counted to this day, whenever the page is opened.</summary>
    private static readonly DateTimeOffset SampleDay = new(2026, 11, 12, 8, 30, 0, TimeSpan.FromHours(1));

    // The files of one choice arrive one after the other. So long after the last one, with none on its way, they are read together
    private static readonly TimeSpan Gathering = TimeSpan.FromMilliseconds(600);

    /// <summary>How many conversations the model reads at the same time.</summary>
    private const int AtOnce = 3;

    /// <summary>One conversation on the desk. A page shows what <see cref="Settled"/> holds, and that is always worked out again by code from the model's reply as it came.</summary>
    private sealed class Card(string id, Chain chain)
    {
        public string Id => id;
        public Chain Chain => chain;

        /// <summary>"code": the facts decided and no model is asked. "waiting": a model is to read it. "reading". "read". "unread": the model could not read it, and code sorted it alone.</summary>
        public string State { get; set; } = "waiting";

        /// <summary>The model's reply as it came, or null.</summary>
        public string? Raw { get; set; }

        public string Note { get; set; } = "";
        public Lane? Moved { get; set; }
        public ConcurrentDictionary<int, string> Picks { get; set; } = new();
        public bool IsDone { get; set; }
        public bool IsDrafting { get; set; }

        /// <summary>The person looked at the flag on it and said that it is fine.</summary>
        public bool IsLifted { get; set; }

        /// <summary>A change to it could not be saved, and the page says so.</summary>
        public bool IsUnsaved { get; set; }

        public Settled? Settled { get; set; }
    }

    /// <summary>A mailbox in memory: the sample, or the person's own.</summary>
    private sealed class Box(string id, bool isSample)
    {
        public string Id => id;
        public bool IsSample => isSample;
        public string Name { get; set; } = "";

        /// <summary>Whose mail it is. Unknown until the headers leave no doubt or the person has said.</summary>
        public Owner Me { get; set; } = Owner.Unknown;

        /// <summary>The addresses that it may belong to, the likeliest first.</summary>
        public IReadOnlyList<Address> Owners { get; set; } = [];

        /// <summary>The person has said whose mail it is, or that they would rather not. Code no longer works it out.</summary>
        public bool IsOwnerPicked { get; set; }

        /// <summary>The moment that waits are counted to, by the person's clock.</summary>
        public DateTimeOffset AsOf { get; set; }

        public Familiar Known { get; set; } = new HashSet<string>();

        /// <summary>What was left out, a line for each time mail was added.</summary>
        public IReadOnlyList<string> Notices { get; set; } = [];

        /// <summary>Why the model stopped reading, when it did: the day's limit, or that its use could not be counted.</summary>
        public string Stopped { get; set; } = "";

        /// <summary>Goes up with every save of the whole mailbox. A save names the version that it read, so one that read an older mailbox writes nothing.</summary>
        public int Version { get; set; }

        /// <summary>Ends the model's calls for this mailbox when it is deleted.</summary>
        public CancellationTokenSource Deleted { get; } = new();

        // Replaced whole when mail is added, so a reader of the list never sees it half changed
        public IReadOnlyList<Card> Cards { get; set; } = [];

        public Card? Of(string? cardId) => Cards.FirstOrDefault(c => c.Id == cardId);

        public bool Has(Card card) => Cards.Any(c => ReferenceEquals(c, card));

        /// <summary>The person has not been asked yet whose mail this is, and the headers don't say.</summary>
        public bool IsOwnerOpen => !isSample && !Me.IsKnown && !IsOwnerPicked;
    }

    private Task<Box?> _sample = Task.FromResult<Box?>(null);

    // The person's own mailbox. A plain field of an instance that only its owner is ever in; pages are told of a change by _rev
    private Box? _box;

    // Goes up whenever anything on a desk changes, so the pages draw again
    private readonly Reactive<int> _rev = new(0);
    private int _revCount;

    private readonly ClientReactive<bool> _isMine = new(false);
    private readonly ClientReactive<string?> _open = new(null);

    // The person's mailbox could not be read, so the page says so and offers to try again
    private readonly Reactive<bool> _isMineUnread = new(false);

    // How many files are arriving or being read for this person
    private readonly Reactive<int> _adding = new(0);
    private int _reading;
    private readonly Reactive<bool> _isSorting = new(false);

    // One change to the mailbox at a time: two files that arrive together are read one after the other
    private readonly SemaphoreSlim _boxGate = new(1, 1);

    // The files of one choice in the file dialog, gathered until all of them have arrived (Rules/Keeping.cs)
    private readonly Arrivals _arrivals = new();

    // Whether the person's saved mailbox has been read. Nothing is saved over one that was not (Rules/Keeping.cs)
    private readonly SavedMail _saved = new();

    // What each page waits for, and which request for a draft is the newest of a conversation (Rules/Keeping.cs)
    private readonly Tokens _turns = new();
    private readonly Tokens _drafts = new();
    private readonly Rounds _rounds = new();

    // The address that the person signed in with, or empty for a guest
    private string _signedIn = "";

    // The person's time zone, as their browser gives it. Days begin at their midnight, and times are shown by their clock
    private TimeZoneInfo _zone = TimeZoneInfo.Utc;

    private void Changed() => _rev.Value = Interlocked.Increment(ref _revCount);

    private void Adding() => _adding.Value = _arrivals.Count + Volatile.Read(ref _reading);

    private Box? BoxOf(int client) => _isMine.ValueFor(client) ? _box : _sample.IsCompletedSuccessfully ? _sample.Result : null;

    private DateTimeOffset Now() => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, _zone);

    /// <summary>A message's time by the clock of whoever reads the desk: the person's own, or the invented company's for the sample.</summary>
    private DateTimeOffset Local(Box box, DateTimeOffset date) => box.IsSample ? date.ToOffset(SampleDay.Offset) : TimeZoneInfo.ConvertTime(date, _zone);

    /// <summary>Works out again what the desk shows of a conversation, and whether a model is to read it: a conversation that the facts now decide alone is no longer read, and one that they no longer decide is.</summary>
    private static void Resettle(Box box, Card card)
    {
        try
        {
            card.Settled = Desk.Settle(card.Chain, box.Me, box.Known, box.AsOf, card.Raw == null ? null : Brief.Read(card.Raw), card.Note, card.Moved, card.IsLifted);
        }
        catch (Exception e)
        {
            // One conversation that the rules can't get through does not take the desk with it. It is shown in a lane that is looked at, and says that code could not work out its facts
            Log.Instance.Error($"The facts of conversation {Stored.Short(card.Id)} could not be worked out: {e.GetType().Name}");
            card.Settled = Desk.Unsettled(card.Chain);
        }

        card.State = card.State is "reading" ? card.State : Sorting.State(card.Settled.Facts, card.State);

        // Nothing reads the sample's conversations by itself: one that is no longer decided by the facts waits for the person to ask for a draft
        card.State = box.IsSample && card.State == "waiting" ? "unread" : card.State;
    }

    /// <summary>Waits are counted to today. When the day has turned since the desk was last counted, or the person's clock is another one, every conversation is worked out again.</summary>
    private void Refresh(Box? box)
    {
        var now = Now();

        if (box is not { IsSample: false } || (DateOnly.FromDateTime(now.DateTime) == DateOnly.FromDateTime(box.AsOf.DateTime) && now.Offset == box.AsOf.Offset))
        {
            return;
        }

        box.AsOf = now;

        foreach (var card in box.Cards)
        {
            Resettle(box, card);
        }

        Changed();
        Sort(UserId);
    }

    /// <summary>Turns messages into the cards of a desk. A conversation that was there before, with the same messages, keeps what was done with it.
    /// One that got a new message is read again and is no longer done, and keeps the person's note.</summary>
    /// <param name="isOwnerChanged">The desk is sorted for another owner than before. Who waits on whom changes with that, so every conversation is read again; notes, chosen lanes and "done" are kept.</param>
    private static (IReadOnlyList<Card> Cards, int LeftOut) Deal(Box box, IReadOnlyList<Message> messages, IReadOnlyList<Card> before, bool isOwnerChanged = false)
    {
        var chains = Threads.Rebuild(messages, box.Me);
        var kept = chains.Take(MailLimits.Usual.Threads).ToList();
        var earlier = before.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var cards = new List<Card>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var chain in kept)
        {
            var id = Stored.ThreadId(chain);

            // Two conversations that begin with the same mail are two cards: neither is dropped for the other
            while (!ids.Add(id))
            {
                id += "x";
            }

            if (!earlier.TryGetValue(id, out var same))
            {
                cards.Add(new Card(id, chain));
                continue;
            }

            var carried = Sorting.Carry(same.Chain.Messages.Count == chain.Messages.Count, isOwnerChanged);
            cards.Add(carried.IsSame ? same : new Card(id, chain) { Note = same.Note, IsDone = carried.IsDone && same.IsDone, Moved = carried.IsMoved ? same.Moved : null, IsLifted = carried.IsLifted && same.IsLifted });
        }

        foreach (var card in cards)
        {
            Resettle(box, card);
        }

        return (cards, chains.Count - kept.Count);
    }

    /// <summary>The sample mailbox, read by the same code as anybody's, with the replies that the model gave when it read it once. Each reply goes through the check again here,
    /// so a sentence that the mail no longer backs is struck out on the first page too.</summary>
    private async Task<Box?> LoadSampleAsync()
    {
        try
        {
            var bytes = await app.Files.Private.ReadBytesAsync(SampleBox);
            var replies = new Dictionary<string, string>(StringComparer.Ordinal);

            try
            {
                replies = JsonSerializer.Deserialize<Dictionary<string, string>>(await app.Files.Private.ReadTextAsync(SampleReplies), Stored.Json) ?? replies;
            }
            catch (Exception e)
            {
                // Without the replies the sample is sorted by code alone, and the model reads a conversation when the person asks for a draft
                Log.Instance.Warning($"The replies of the sample mailbox could not be read: {e.GetType().Name}");
            }

            return await Task.Run(() =>
            {
                var mail = Mime.Read([bytes], now: SampleDay);
                var box = new Box("sample", true) { Name = "Sample mailbox", AsOf = SampleDay, Owners = Threads.Owners(mail.Messages), IsOwnerPicked = true };
                box.Me = box.Owners[0];
                box.Known = Senders.Known(mail.Messages, box.Me);
                var (cards, _) = Deal(box, mail.Messages, []);

                foreach (var card in cards.Where(c => c.State == "unread"))
                {
                    if (replies.TryGetValue(card.Chain.Subject, out var raw) && Brief.Read(raw).IsReadable)
                    {
                        (card.Raw, card.State) = (raw, "read");
                        Resettle(box, card);
                    }
                }

                box.Cards = cards;
                return box;
            });
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The sample mailbox could not be read: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>The conversation that a desk opens on: the one that has waited longest among those to answer today, else the first that is not done.</summary>
    private static string? FirstOf(Box? box) =>
        (box?.Cards.Where(c => !c.IsDone && c.Settled?.Placed.Lane == Lane.Today).OrderByDescending(c => c.Settled!.Facts.Days).FirstOrDefault()
            ?? box?.Cards.Where(c => !c.IsDone).OrderBy(c => c.Settled?.Placed.Lane ?? Lane.None).FirstOrDefault()
            ?? box?.Cards.FirstOrDefault())?.Id;

    private async Task ShowSampleAsync(int client)
    {
        var sample = await _sample;
        Hush(client);
        _isMine.SetFor(client, false);
        _note.SetFor(client, "");
        _open.SetFor(client, FirstOf(sample));
    }

    private void ShowMine(int client)
    {
        Refresh(_box);
        Hush(client);
        _isMine.SetFor(client, true);
        _note.SetFor(client, "");
        _open.SetFor(client, FirstOf(_box));
    }

    /// <summary>Somebody who has a mailbox comes back to it. The read is waited for two seconds at most; after that the page stays on the sample and offers the person's own when it is there.</summary>
    /// <param name="turn">The page's turn at its arrival. A page on which the person has opened a conversation, switched desks or added mail since stays where it is.</param>
    private async Task ShowMineOnArrivalAsync(int client, string userId, object turn)
    {
        Reopen(userId);
        var loading = LoadMineAsync(userId);

        try
        {
            await loading.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            // The read goes on, and "Yours" appears when it is done
            return;
        }

        if (_box != null && app.Clients[client] != null && _turns.IsStill(PageOf(client), turn))
        {
            ShowMine(client);
        }
    }

    /// <summary>A person comes back to a mailbox that this instance already holds. That is opening it: it is kept for another 30 days, and its waits are counted to today.</summary>
    private void Reopen(string userId)
    {
        if (_box == null || userId != UserId)
        {
            return;
        }

        Refresh(_box);
        TouchAsync(userId).ObserveInBackground();
    }

    /// <summary>Reads the person's mailbox from the database into memory, once. Never throws: when it can't be read, the page says so.</summary>
    private async Task LoadMineAsync(string userId)
    {
        if (userId != UserId || _saved.IsRead)
        {
            return;
        }

        await _boxGate.WaitAsync();

        try
        {
            await LoadMineInGateAsync(userId);
        }
        finally
        {
            _boxGate.Release();
        }
    }

    /// <summary>The read itself, for whoever holds the gate of the mailbox. A file that is added waits for the gate, and asks here whether the saved mailbox was read before it saves anything.</summary>
    private async Task LoadMineInGateAsync(string userId)
    {
        if (_saved.IsRead)
        {
            return;
        }

        try
        {
            var began = DateTimeOffset.UtcNow;
            var read = await ReadBoxAsync(userId).WaitAsync(LongestRead);
            var tone = await ReadToneAsync(userId).WaitAsync(LongestRead);
            var box = read is { } rows ? await Task.Run(() => FromRows(rows.Box, rows.Threads, Now())) : null;

            // A mailbox that was read before the person deleted their data would put the deleted mail back on the page
            if (_keeping.IsForgottenSince(userId, began))
            {
                _saved.Emptied();
                return;
            }

            _tone = tone;
            _saved.Read();
            _isMineUnread.Value = false;

            if (box != null)
            {
                _box = box;
            }

            Changed();
            Sort(userId);
        }
        catch (Exception e)
        {
            // The sample works without it. The page says that the person's own mail can't be read, and offers to try again. Until a read succeeds, nothing is added over what is saved
            Log.Instance.Warning($"The mailbox of user {userId} could not be read: {e.GetType().Name}");
            _saved.Failed();
            _isMineUnread.Value = true;
            Changed();
        }
    }

    /// <param name="now">Waits are counted to the day the desk is opened, not to the day the mail was added.</param>
    private static Box FromRows(BoxRow row, IReadOnlyList<ThreadRow> threads, DateTimeOffset now)
    {
        List<string> mine = [.. ((string[])[row.MeEmail]).Concat(JsonSerializer.Deserialize<List<string>>(row.AlsoMine, Stored.Json) ?? []).Where(e => e.Length > 0).Distinct(StringComparer.Ordinal)];
        var box = new Box(row.Id, false)
        {
            Name = row.Name,
            Me = new Owner(row.MeName, mine),
            Owners = JsonSerializer.Deserialize<List<Address>>(row.Owners, Stored.Json) ?? [],
            IsOwnerPicked = row.IsOwnerPicked,
            AsOf = now,
            Notices = [.. row.Notice.Split('\n', StringSplitOptions.RemoveEmptyEntries)],
            Version = row.Version,
        };
        var cards = new List<Card>();

        foreach (var thread in threads)
        {
            try
            {
                if (JsonSerializer.Deserialize<Chain>(thread.Chain, Stored.Json) is not { Messages.Count: > 0 } chain)
                {
                    continue;
                }

                cards.Add(new Card(thread.Id, chain)
                {
                    // A read that the app's stop cut short begins again
                    State = thread.State == "reading" ? "waiting" : thread.State,
                    Raw = thread.Reply,
                    Note = thread.Note,
                    Moved = Enum.TryParse<Lane>(thread.Moved, out var lane) ? lane : null,
                    Picks = new ConcurrentDictionary<int, string>(JsonSerializer.Deserialize<Dictionary<int, string>>(thread.Picks, Stored.Json) ?? []),
                    IsDone = thread.IsDone,
                    IsLifted = thread.IsLifted,
                });
            }
            catch (JsonException)
            {
                // A row from an older version of the app may not be readable as a conversation. It is left out, and the nightly clean-up takes it with its mailbox
            }
        }

        box.Known = Senders.Known([.. cards.SelectMany(c => c.Chain.Messages)], box.Me);

        foreach (var card in cards)
        {
            Resettle(box, card);
        }

        box.Cards = cards;
        return box;
    }

    private Task<FileUploadResult> UploadStartAsync(FileUploadStartArgs args)
    {
        var whyNot = !Kinds.Contains(Path.GetExtension(args.FileName).ToLowerInvariant()) ? "Choose an .mbox or .eml file." : null;

        // The files of one choice are read as one mailbox, so their sum has the limit of one. It is asked before a byte of them is read, and what is saved in the end began now:
        // a file that is still arriving when the person deletes their data is not saved afterwards
        if (whyNot == null && !_arrivals.Begin(ReactiveScope.ClientId, args.UploadId, args.Size, DateTimeOffset.UtcNow, LargestFile))
        {
            whyNot = $"The files you chose are larger than {LargestFile / 1024 / 1024} MB together. Add fewer at a time.";
        }

        _problem.Value = whyNot;
        Adding();
        return Task.FromResult(new FileUploadResult(whyNot == null, whyNot));
    }

    private void UploadFailed(FileUploadErrorArgs args)
    {
        var (isExpected, client) = _arrivals.End(args.UploadId, null);

        if (isExpected)
        {
            _problem.Value = "A file didn\u2019t arrive. Try again.";
            Adding();
            GatherAsync(client, ReactiveScope.UserId).ObserveInBackground(e => Log.Instance.Error($"Adding mail for user {UserId} failed: {e.GetType().Name}"));
        }
    }

    private async Task UploadCompleteAsync(FileUploadCompleteArgs args)
    {
        var userId = ReactiveScope.UserId;
        byte[]? bytes = null;

        try
        {
            bytes = args.LocalTempFilePath != null ? await File.ReadAllBytesAsync(args.LocalTempFilePath) : null;
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A file of user {userId} could not be taken from where it arrived: {e.GetType().Name}");
        }
        finally
        {
            try
            {
                if (args.LocalTempFilePath != null)
                {
                    File.Delete(args.LocalTempFilePath);
                }
            }
            catch (Exception e)
            {
                // The platform clears its temporary folder itself. The mailbox does not depend on this
                Log.Instance.Warning($"A temporary file could not be deleted: {e.GetType().Name}");
            }
        }

        // A file that nobody waits for, because its page has closed, is not read
        var (isExpected, client) = _arrivals.End(args.UploadId, bytes == null ? null : new Arrivals.Arrived(Words.Line(Path.GetFileName(args.FileName), 40), bytes));

        if (!isExpected)
        {
            return;
        }

        if (bytes == null)
        {
            _problem.Value = "A file didn\u2019t arrive. Try again.";
        }

        Adding();
        GatherAsync(client, userId).ObserveInBackground(e => Log.Instance.Error($"Adding mail for user {userId} failed: {e.GetType().Name}"));
    }

    /// <summary>Reads the files of one choice together, once all of them have arrived: forty mails dragged out of a mail program are one mailbox and one of the day's count, not forty.</summary>
    private async Task GatherAsync(int client, string userId)
    {
        // The next file of the same choice begins to arrive only after this one has ended
        await Task.Delay(Gathering, app.StoppingToken);

        if (_arrivals.Take(client) is not { } batch)
        {
            return;
        }

        List<byte[]> files = [.. batch.Files.Select(f => f.Bytes)];
        var label = batch.Files.Count == 1 ? batch.Files[0].Name : string.Create(CultureInfo.InvariantCulture, $"{batch.Files.Count} files");
        Interlocked.Increment(ref _reading);
        Adding();

        // The page is free again while the mail is read
        await AddAsync(client, userId, label, (limits, stop, now) => Mime.Read(files, limits, stop, now), batch.Since);
    }

    /// <summary>Adds messages that the person pasted. The text stays in its field until the mail is on the desk.</summary>
    private void Paste(string text)
    {
        if (text.Trim().Length == 0)
        {
            throw new UserException("Paste a message first.");
        }

        if (text.Length > MailLimits.Usual.PasteChars)
        {
            throw new UserException($"The text is longer than {MailLimits.Usual.PasteChars / 1000},000 characters. Add it as a file.");
        }

        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        Interlocked.Increment(ref _reading);
        Adding();
        AddAsync(client, userId, "Pasted text", (limits, stop, now) => Mime.Pasted(text, limits, stop, now), DateTimeOffset.UtcNow, () =>
        {
            if (app.Clients[client] != null && _paste.ValueFor(client) == text)
            {
                _paste.SetFor(client, "");
            }
        }).ObserveInBackground(e => Log.Instance.Error($"Adding pasted mail for user {userId} failed: {e.GetType().Name}"));
    }

    /// <summary>Reads mail that arrived and puts it on the person's desk, beside what is there. What is on the desk already is not added twice, and of more than a desk holds the newest is kept.</summary>
    /// <param name="label">What was added, for the line that says what was left out: a file's name, or "Pasted text".</param>
    /// <param name="read">Reads the mail. It runs off the page's thread and ends when it is told to stop.</param>
    /// <param name="since">When the file began to arrive, or the text was pasted.</param>
    /// <param name="added">Runs when the mail is on the desk.</param>
    private async Task AddAsync(int client, string userId, string label, Func<MailLimits, CancellationToken, DateTimeOffset, Mailbox> read, DateTimeOffset since, Action? added = null)
    {
        Task? work = null;
        var isHeld = false;

        try
        {
            if (await WhyNotAsync(userId, Costly.Mailbox) is { } reason)
            {
                throw new MailException(reason);
            }

            await _boxGate.WaitAsync();
            isHeld = true;

            // A saved mailbox that has not been read would be replaced by this one. Asked here, inside the gate: the read of an arriving page holds the gate while it runs,
            // so a file that was dropped meanwhile gets here only after it. When the mailbox still can't be read, nothing is added
            if (!_saved.IsRead)
            {
                await LoadMineInGateAsync(userId);

                if (!_saved.IsRead)
                {
                    throw new MailException("Your saved mail can\u2019t be read right now, so nothing was added to it. Try again in a moment.");
                }
            }

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            stop.CancelAfter(LongestReading);
            var (before, now) = (_box, Now());
            var reading = Task.Run(() =>
            {
                List<Message> onDesk = [.. before?.Cards.SelectMany(c => c.Chain.Messages) ?? []];

                // A newer export brings the old mail again. So many more are read that, after what is there already is taken out, a full desk of new mail is left
                var mail = read(MailLimits.Usual with { Messages = MailLimits.Usual.Messages + onDesk.Count }, stop.Token, now);
                var (messages, already, leftOut) = Threads.Merge(onDesk, mail.Messages, MailLimits.Usual.Messages);

                if (messages.Count == onDesk.Count && leftOut == 0)
                {
                    throw new MailException("All of this mail is on your desk already.");
                }

                stop.Token.ThrowIfCancellationRequested();
                var fresh = new Box(before?.Id ?? NewId(), false) { Name = "Your mail", AsOf = now, Owners = Threads.Owners(messages), Me = before?.Me ?? Owner.Unknown, IsOwnerPicked = before?.IsOwnerPicked ?? false, Version = before?.Version ?? 0 };

                // Whose mail it is, is worked out again with each file until the person has said. One mail or a pasted text never says it, and then the person is asked
                if (!fresh.IsOwnerPicked)
                {
                    // The address that the person signed in with, when the mail has it, is theirs
                    var signedIn = _signedIn.Length == 0 ? null : Threads.Owners(messages, MailLimits.Usual.Messages).FirstOrDefault(o => Senders.IsSame(o.Email, _signedIn));
                    fresh.Me = signedIn != null ? signedIn : Threads.IsOwnerClear(messages) ? fresh.Owners[0] : Owner.Unknown;
                }

                fresh.Known = Senders.Known(messages, fresh.Me);
                var (cards, threadsLeftOut) = Deal(fresh, messages, before?.Cards ?? [], isOwnerChanged: before != null && !before.Me.Emails.SequenceEqual(fresh.Me.Emails));
                string[] notice = NoticeOf(label, mail, leftOut, threadsLeftOut) is { Length: > 0 } left ? [left] : [];
                fresh.Notices = [.. (before?.Notices ?? []).Concat(notice).TakeLast(MostNotices)];
                return (Fresh: fresh, Cards: cards);
            }, stop.Token);
            work = reading;
            var dealt = await reading.WaitAsync(LongestReading + TimeSpan.FromSeconds(2));

            // "Delete my data" was pressed while the file arrived or was read, so nothing of it is kept or shown
            if (_keeping.IsForgottenSince(userId, since) || !ReferenceEquals(_box, before))
            {
                return;
            }

            var saved = await KeepAsync(userId, since, async () =>
            {
                var (kept, version) = await SaveBoxAsync(userId, dealt.Fresh, dealt.Cards, since, before?.Version);

                // The version is the desk's before the next save of one of its conversations can ask for it
                if (kept == Saved.Kept)
                {
                    dealt.Fresh.Version = version;

                    if (before != null)
                    {
                        before.Version = version;
                    }
                }

                return kept;
            }, "mailbox");

            if (saved == Saved.Gone)
            {
                return;
            }

            if (saved == Saved.Other)
            {
                // What is saved is not what this instance read. It is read again before anything is added
                _saved.Stale();
                _isMineUnread.Value = true;
                Changed();
                throw new MailException("Your saved mail has changed since this page read it, so nothing was added. Press \u201CTry again\u201D under the lanes, then add it again.");
            }

            if (saved == null)
            {
                throw new MailException("Your mail couldn\u2019t be saved, so it was not added. Try again in a moment.");
            }

            // The same desk goes on, so a conversation that the model is reading right now is still found on it when its reply comes
            var box = before ?? dealt.Fresh;
            (box.Known, box.AsOf, box.Notices, box.Stopped) = (dealt.Fresh.Known, dealt.Fresh.AsOf, dealt.Fresh.Notices, "");
            (box.Me, box.Owners, box.IsOwnerPicked) = (dealt.Fresh.Me, dealt.Fresh.Owners, dealt.Fresh.IsOwnerPicked);
            box.Cards = dealt.Cards;
            _box = box;
            _isMineUnread.Value = false;
            Changed();
            added?.Invoke();

            if (app.Clients[client] != null)
            {
                _turns.Begin(PageOf(client));
                ShowMine(client);

                // Whose mail this is, is never guessed without a word: when the headers don't say, the person is asked before anything is sorted
                if (box.IsOwnerOpen)
                {
                    OpenOwnerDialog(client);
                }
            }

            Sort(userId);
        }
        catch (Exception e)
        {
            var isSlow = e is TimeoutException or OperationCanceledException;

            if (e is not MailException && !isSlow)
            {
                Log.Instance.Error($"Adding mail for user {userId} failed: {e.GetType().Name}");
            }

            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, e is MailException ? e.Message : isSlow ? "The mailbox took too long to read. Try a smaller export." : "The mail couldn\u2019t be added. Try again.");
            }
        }
        finally
        {
            if (isHeld && work is { IsCompleted: false })
            {
                // The reading was told to stop and has not ended yet. The next file waits until it has, so that never two are read at once
                Log.Instance.Warning($"Reading a mailbox of user {userId} went on past its time limit");
                _ = work.ContinueWith(_ => _boxGate.Release(), TaskScheduler.Default);
            }
            else if (isHeld)
            {
                _boxGate.Release();
            }

            Interlocked.Decrement(ref _reading);
            Adding();
        }
    }

    // So many lines of what was left out are kept, the newest last
    private const int MostNotices = 6;

    // What was left out of one upload, in words that hold nothing of the mail. The line begins with what was added, so two files' lines are told apart
    private static string NoticeOf(string label, Mailbox mail, int leftOut, int threadsLeftOut)
    {
        var parts = new List<string>();

        foreach (var (why, count) in mail.Skipped.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            parts.Add(why == Mime.Unreadable ? $"{count} {(count == 1 ? "message" : "messages")} could not be read." : $"{count} {(count == 1 ? "message was" : "messages were")} left out ({why}).");
        }

        if (mail.LeftOut + leftOut > 0)
        {
            parts.Add($"A desk holds {MailLimits.Usual.Messages} messages, so the {mail.LeftOut + leftOut} oldest were left out.");
        }

        if (threadsLeftOut > 0)
        {
            parts.Add($"Only the {MailLimits.Usual.Threads} conversations with the newest mail are on the desk; {threadsLeftOut} older ones were left out.");
        }

        return parts.Count == 0 ? "" : $"{label}: {string.Join(' ', parts)}";
    }

    /// <summary>Has the model read every conversation that waits for it, a few at a time. One run at a time: a call while one runs makes that run look again when it has ended its round,
    /// and each round looks at the desk as it is then. So mail that is added while a run goes on is read by it, also when the run began for a mailbox that was deleted since.</summary>
    private void Sort(string userId) => SortAsync(userId).ObserveInBackground(e => Log.Instance.Error($"Sorting the mailbox of user {userId} failed: {e.GetType().Name}"));

    private async Task SortAsync(string userId)
    {
        try
        {
            await _rounds.RunAsync(() => RoundAsync(userId));
        }
        finally
        {
            if (!_rounds.IsBusy)
            {
                _isSorting.Value = false;
            }
        }
    }

    private async Task<bool> RoundAsync(string userId)
    {
        // Nothing is read before the person has said whose mail it is: who waits on whom depends on it
        if (_box is not { IsOwnerOpen: false, Stopped.Length: 0 } box || box.Cards.Where(c => c.State == "waiting").Take(AtOnce).ToList() is not { Count: > 0 } next)
        {
            return false;
        }

        _isSorting.Value = true;
        await Task.WhenAll(next.Select(card => ReadCardAsync(box, card, userId)));

        if (box.Stopped.Length > 0)
        {
            // The rest stay where code put them, and the page offers to let the model read them later
            foreach (var card in box.Cards.Where(c => c.State == "waiting"))
            {
                card.State = "unread";
            }

            Changed();
            return false;
        }

        return true;
    }

    private async Task ReadCardAsync(Box box, Card card, string userId)
    {
        var began = DateTimeOffset.UtcNow;

        // Mail that was added since may have changed the facts: a conversation that is flagged now, or that the person has answered, is not sent to a model
        Resettle(box, card);

        if (card.State != "waiting")
        {
            Changed();
            return;
        }

        if (await WhyNotAsync(userId, Costly.Thread) is { } reason)
        {
            box.Stopped = reason;
            return;
        }

        // The count took a moment. Mail that was deleted meanwhile goes nowhere
        if (!ReferenceEquals(_box, box) || !box.Has(card) || _keeping.IsForgottenSince(userId, began))
        {
            return;
        }

        card.State = "reading";
        Changed();
        string? raw = null;

        try
        {
            raw = await AskAsync(box, card, "", null);
        }
        catch (Exception e)
        {
            // The conversation stays where code put it, and the page offers to try again
            Log.Instance.Warning($"A conversation of user {userId} was not read by the model: {e.GetType().Name}");
        }

        // The mailbox was deleted, or the conversation got a new message, while the model read: its reply is for something that is no longer there
        if (!ReferenceEquals(_box, box) || !box.Has(card) || _keeping.IsForgottenSince(userId, began))
        {
            // A card that is still on a desk does not stay "being read" for good: the page offers to read it again
            card.State = card.State == "reading" ? "unread" : card.State;
            return;
        }

        card.State = "unread";

        if (raw != null && Brief.Read(raw).IsReadable)
        {
            (card.Raw, card.State) = (raw, "read");
        }

        Resettle(box, card);
        Changed();
        await SaveAsync(box, card, userId, began);
    }

    /// <summary>Saves a conversation's changes. One that could not be saved is marked, and the page says so.</summary>
    private async Task SaveAsync(Box box, Card card, string userId, DateTimeOffset since)
    {
        if (box.IsSample)
        {
            return;
        }

        var saved = await KeepAsync(userId, since, () => SaveCardAsync(userId, box.Id, box.Version, card, since), "conversation");

        // A change that found nothing to change, with no deletion behind it, was not saved either: the mailbox is no longer in the database, and the person is told
        var isUnsaved = saved != Saved.Kept && !_keeping.IsForgottenSince(userId, since);

        if (card.IsUnsaved != isUnsaved)
        {
            card.IsUnsaved = isUnsaved;
            Changed();
        }
    }

    /// <summary>Asks the model about one conversation. Its reply is only ever read by Brief.Read and checked by Desk.Settle.</summary>
    /// <param name="lanes">The lanes it may choose, or null for those that the facts allow.</param>
    private async Task<string> AskAsync(Box box, Card card, string note, IReadOnlyList<Lane>? lanes)
    {
        var facts = Facts.Of(card.Chain, box.Me, box.Known, box.AsOf, card.IsLifted);
        var today = DateOnly.FromDateTime(box.AsOf.DateTime);
        var brief = Brief.Of(card.Chain, box.Me, facts, lanes ?? (Sorting.Decided(facts) is { } decided ? [decided.Lane] : Sorting.Allowed(facts, today)), note, box.IsSample ? [] : _tone, today);
        var text = new StringBuilder();
        var clock = Stopwatch.StartNew();

        // A mailbox that is deleted ends the calls that are under way for it
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken, box.Deleted.Token);
        stop.CancelAfter(LongestReply);

        await foreach (var happened in Emerge.Run<string>(Reader, pass =>
        {
            pass.SystemPrompt = Brief.Guide;
            pass.Command = brief;
            pass.ReasoningEffort = ReasoningEffort.None;
            pass.Regions = ReaderRegions;
            pass.MaxWallTime = LongestReply;
        }, stop.Token))
        {
            switch (happened)
            {
                case ModelText<string> part:
                    text.Append(part.Text);
                    break;
                case Retry<string>:
                    // The model begins again, and what it wrote before does not count
                    text.Clear();
                    break;
                case Completed<string> { HasResult: true } done when text.Length == 0:
                    text.Append(done.Result);
                    break;
            }
        }

        // Numbers only: how much was sent and how long it took, never a word of the mail or of the reply
        Log.Instance.Debug(FormattableString.Invariant($"A conversation of {card.Chain.Messages.Count} messages was read: {brief.Length} characters sent, {text.Length} back, {clock.Elapsed.TotalSeconds:0.00} s"));
        return text.ToString();
    }

    /// <summary>Lets the model read again what it could not read before.</summary>
    private void ReadRest()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (BoxOf(client) is not { IsSample: false } box)
        {
            return;
        }

        box.Stopped = "";

        foreach (var card in box.Cards.Where(c => c.State == "unread"))
        {
            card.State = "waiting";
        }

        Changed();
        Sort(userId);
    }

    private (Box Box, Card Card) Find(string id)
    {
        var box = BoxOf(ReactiveScope.ClientId);
        Refresh(box);
        return box?.Of(id) is { } card ? (box, card) : throw new UserException("That conversation is no longer here.");
    }

    /// <summary>Writes the draft of a conversation again, with what the person typed for it.</summary>
    private async Task RedraftAsync(string id, string note)
    {
        var (client, userId, began) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);
        var (box, card) = Find(id);
        note = Words.Cut(Words.Clean(note.Trim()), Brief.LongestNote);

        if (card.Settled is not { Facts: { Suspicion: null, Waiting: Waiting.OnYou } } || Desk.Answered(card.Chain, box.Me) == null)
        {
            throw new UserException("This conversation gets no draft.");
        }

        if (card.IsDrafting)
        {
            throw new UserException("A draft is being written. Ask for the next one when it is done.");
        }

        if (card.State is "waiting" or "reading")
        {
            throw new UserException("The AI is still reading this conversation. Ask for a draft when it is done.");
        }

        // Set before the count, which takes a moment: a second press in that moment finds a draft under way and is neither counted nor paid
        card.IsDrafting = true;
        Changed();
        var key = $"{box.Id}-{card.Id}";
        object? token = null;

        try
        {
            if (await WhyNotAsync(userId, Costly.Draft) is { } reason)
            {
                throw new UserException(reason);
            }

            // The count took a moment. Mail that was deleted meanwhile goes nowhere
            if (!ReferenceEquals(BoxNow(box), box) || !box.Has(card) || (!box.IsSample && _keeping.IsForgottenSince(userId, began)))
            {
                return;
            }

            token = _drafts.Begin(key);

            // A draft is asked for a conversation that the person means to answer, so the model may only choose a lane that is answered, and has to write sentences
            var raw = await AskAsync(box, card, note, Sorting.ForDraft);

            // The person deleted the mailbox, or the conversation got a new message, or they asked for another draft meanwhile: this one is for something that is gone
            if (!_drafts.IsStill(key, token) || !ReferenceEquals(BoxNow(box), box) || !box.Has(card) || (!box.IsSample && _keeping.IsForgottenSince(userId, began)))
            {
                return;
            }

            var (fresh, old) = (Brief.Read(raw), card.Raw == null ? null : Brief.Read(card.Raw));

            // A reply without a sentence is no draft. What was there before stays
            if (!fresh.IsReadable || fresh.Sentences.Count == 0)
            {
                throw new UserException("The draft didn\u2019t come. Try again, or say in the note what the reply should say.");
            }

            // Where the conversation was put stays as it was when that is a lane that is answered: only the sentences are new
            card.Raw = old is { Lane: Lane.Today or Lane.Week } ? $"LANE: {old.Lane}\nWHY: {old.Why}\n{string.Join('\n', fresh.Sentences.Select(s => $"S: {s}"))}" : raw;
            card.State = "read";
            card.Note = note;
            card.Picks = new ConcurrentDictionary<int, string>();
            Resettle(box, card);

            // From any other lane it goes to "This week", as the person's own pick: they asked for a reply
            if (card.Settled.Placed.Lane is not (Lane.Today or Lane.Week))
            {
                card.Moved = Lane.Week;
                Resettle(box, card);
            }

            if (app.Clients[client] != null && _open.ValueFor(client) == card.Id)
            {
                _note.SetFor(client, "");
            }

            await SaveAsync(box, card, userId, began);
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Warning($"A draft for user {userId} was not written: {e.GetType().Name}");
            throw new UserException("The draft didn\u2019t come. Try again.");
        }
        finally
        {
            card.IsDrafting = false;

            if (token != null)
            {
                _drafts.End(key, token);
            }

            Changed();
        }
    }

    // The desk that a box is now: the sample is always itself, and the person's own may have been deleted since
    private Box? BoxNow(Box box) => box.IsSample ? box : _box;

    /// <param name="mark">The mark of the sentence that the person pressed on (Desk.Mark). A press that was meant for a sentence of an earlier draft is refused.</param>
    private async Task PickAsync(string id, int index, string pick, string mark)
    {
        var (box, card) = Find(id);

        if (card.Settled?.Lines.ElementAtOrDefault(index) is not { Choice: not null } line || Desk.Mark(line.Text) != mark)
        {
            throw new UserException("The draft has changed. Look at it again and pick.");
        }

        card.Picks[index] = pick is "yes" or "other" ? pick : "out";
        Changed();
        await SaveAsync(box, card, ReactiveScope.UserId, DateTimeOffset.UtcNow);
    }

    /// <summary>The person looked at a flagged conversation and says that it is fine, or flags it again. Lifted, it is sorted like any other and a model may read it.</summary>
    private async Task LiftAsync(string id, bool isLifted)
    {
        var (userId, began) = (ReactiveScope.UserId, DateTimeOffset.UtcNow);
        var (box, card) = Find(id);

        if (card.IsLifted == isLifted || (isLifted && card.Settled?.Facts.Suspicion == null))
        {
            return;
        }

        card.IsLifted = isLifted;
        Resettle(box, card);
        Changed();
        await SaveAsync(box, card, userId, began);

        if (!box.IsSample)
        {
            Sort(userId);
        }
    }

    private async Task SetDoneAsync(string id, bool isDone)
    {
        var (client, began) = (ReactiveScope.ClientId, DateTimeOffset.UtcNow);
        var (box, card) = Find(id);
        card.IsDone = isDone;

        // The desk turns to the next conversation that is not done
        if (isDone && _open.Value == id)
        {
            var open = box.Cards.Where(c => !c.IsDone && c.Settled?.Placed.Lane is Lane.Today or Lane.Week).OrderBy(c => c.Settled!.Placed.Lane).ThenByDescending(c => c.Settled!.Facts.Days).FirstOrDefault();
            _open.SetFor(client, open?.Id ?? id);
            _note.SetFor(client, "");
        }

        Changed();
        await SaveAsync(box, card, ReactiveScope.UserId, began);
    }

    /// <param name="lane">The lane that the person puts it in, or null to put it back where it was sorted.</param>
    private async Task MoveAsync(string id, Lane? lane)
    {
        var (box, card) = Find(id);
        card.Moved = lane;
        Resettle(box, card);
        Changed();
        await SaveAsync(box, card, ReactiveScope.UserId, DateTimeOffset.UtcNow);
    }

    /// <summary>Says whose mail it is: the person's name and every address of theirs. Who waits on whom changes with it, so every conversation is read again.
    /// The person's notes, the lanes they chose and what they marked as done are kept.</summary>
    /// <param name="emails">The person's addresses, the main one first. None when they would rather not say: then every mail is taken as sent to them.</param>
    private async Task SetOwnerAsync(IReadOnlyList<string> emails, string name)
    {
        var (userId, began) = (ReactiveScope.UserId, DateTimeOffset.UtcNow);

        if (_box is not { } box)
        {
            return;
        }

        var owner = new Owner(Words.Line(name, 80), [.. emails.Select(e => Words.Line(e, 254).ToLowerInvariant()).Where(e => e.Contains('@')).Distinct(StringComparer.Ordinal).Take(MostAddresses)]);
        await _boxGate.WaitAsync();

        try
        {
            if (!ReferenceEquals(_box, box))
            {
                return;
            }

            // Hundreds of messages are sorted again: off the page's thread, as when mail is added
            var dealt = await Task.Run(() =>
            {
                List<Message> messages = [.. box.Cards.SelectMany(c => c.Chain.Messages)];
                var fresh = new Box(box.Id, false) { Name = box.Name, Me = owner, Owners = box.Owners, IsOwnerPicked = true, Known = Senders.Known(messages, owner), AsOf = Now(), Notices = box.Notices, Version = box.Version };
                var isChanged = !box.Me.Emails.SequenceEqual(owner.Emails);
                return (Fresh: fresh, Deal(fresh, messages, box.Cards, isChanged).Cards);
            });

            var saved = await KeepAsync(userId, began, async () =>
            {
                var (kept, version) = await SaveBoxAsync(userId, dealt.Fresh, dealt.Cards, began, box.Version);
                box.Version = kept == Saved.Kept ? version : box.Version;
                return kept;
            }, "mailbox");

            if (saved != Saved.Kept)
            {
                throw new UserException("That couldn\u2019t be saved. Try again in a moment.");
            }

            (box.Me, box.IsOwnerPicked, box.Known, box.AsOf, box.Stopped) = (owner, true, dealt.Fresh.Known, dealt.Fresh.AsOf, "");
            box.Cards = dealt.Cards;
            Changed();
        }
        finally
        {
            _boxGate.Release();
        }

        Sort(userId);
    }

    // A person has a handful of addresses, not hundreds
    private const int MostAddresses = 8;

    private void Depart(int client)
    {
        // A page that closes while its file is still arriving never finishes the upload
        _arrivals.Leave(client);
        Adding();
        _turns.Leave(PageOf(client));
        _readings.TryRemove(client, out _);
    }
}

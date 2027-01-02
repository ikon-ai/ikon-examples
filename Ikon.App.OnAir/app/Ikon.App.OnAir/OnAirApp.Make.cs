/// <summary>Making a programme from a document or a link: read, check, plan, prove, save, and on the air.</summary>
public partial class OnAirApp
{
    // Reads a link's page. Its provider keeps request logs for 30 days and trains on nothing. Only the address goes there, and the app's server never opens the address itself
    private const WebScraperModel Reader = WebScraperModel.Spider;

    private static readonly TimeSpan LongestFetch = TimeSpan.FromSeconds(25);
    private const long LargestFile = 200 * 1024;

    // A safety model reads the document in pieces of this size
    private const int CheckPiece = 6_000;

    private readonly ClientReactive<bool> _isNew = new(false);
    private readonly ClientReactive<string> _draftText = new("");
    private readonly ClientReactive<string> _draftLink = new("");
    private readonly ClientReactive<string> _draftMinutes = new("5");
    private readonly ClientReactive<string> _draftTone = new(nameof(Tone.Briefing));

    /// <summary>Why the person can't make a programme here, or null.</summary>
    private string? WhyNotMake(string userId)
    {
        lock (_gate)
        {
            return userId.Length == 0 || userId != _owner ? "Only the host of this studio can put a programme on."
                : Now == Stage.Making ? "A programme is being made."
                : Now is Stage.Opening or Stage.Gone or Stage.Unreachable ? "The studio isn't open."
                : null;
        }
    }

    /// <summary>The host pressed "Go on air" in the dialog: makes a programme from the link, or else from the text.</summary>
    private async Task MakeFromDraftAsync()
    {
        var (userId, client) = (ReactiveScope.UserId, ReactiveScope.ClientId);
        var (text, typedLink) = (_draftText.Value, _draftLink.Value.Trim());
        var minutes = int.TryParse(_draftMinutes.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var chosen) && RunningOrder.IsLength(chosen) ? chosen : 5;
        var tone = _draftTone.Value == nameof(Tone.Explainer) ? Tone.Explainer : Tone.Briefing;

        if (WhyNotMake(userId) is { } reason)
        {
            throw new UserException(reason);
        }

        Uri? link = null;
        var site = "";

        if (typedLink.Length > 0)
        {
            (link, site, var whyNot) = Sites.Read(typedLink);

            if (whyNot != null)
            {
                throw new UserException(whyNot);
            }
        }
        else if (Sources.WhyNot(Sources.Split(text).Passages) is { } tooShort)
        {
            throw new UserException(tooShort);
        }

        // A deletion is compared with this on the database's own clock, because the instance that deletes may be another one whose clock differs
        DateTime began;

        try
        {
            began = await DatabaseNowAsync().WaitAsync(LongestCount);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The database gave studio {Tag} no time to begin a programme at: {e.GetType().Name}");
            throw new UserException(DailyLimit.WhyNotCounted(Costly.Programme));
        }

        int number;
        var since = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            if (WhyNotMake(userId) is { } late)
            {
                throw new UserException(late);
            }

            // Whatever was on stops: the studio has one programme
            number = _air.Put(isOn: false);
            _run?.Cancel();
            _run = null;
            _programme = null;
            _onAir = null;
            Silence();
            DropQuestions();
            _ready.Clear();
            _show.Value = ShowView.Opening with { Number = number, Stage = Stage.Making, Step = link != null ? "Reading the page" : "Checking the document", Minutes = minutes, Tone = tone };
        }

        _isNew.Value = false;
        MakeAsync(number, userId, client, text, link, site, minutes, tone, since, began).ObserveInBackground(e => Log.Instance.Error($"Making a programme in studio {Tag} failed: {e.GetType().Name}"));
    }

    private async Task MakeAsync(int number, string userId, int client, string text, Uri? link, string site, int minutes, Tone tone, DateTimeOffset since, DateTime began)
    {
        string? failure;

        try
        {
            failure = await TryMakeAsync(number, userId, text, link, site, minutes, tone, since, began);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A programme could not be made in studio {Tag} for user {userId}: {e.GetType().Name}");
            failure = "The programme couldn't be made. Try again in a moment.";
        }

        if (failure == null)
        {
            _draftText.SetFor(client, "");
            _draftLink.SetFor(client, "");
            return;
        }

        lock (_gate)
        {
            // Only when nothing else has been put on meanwhile
            if (Number == number)
            {
                // The sample is back, so the studio is never empty. Why there is no programme is the host's own matter: only their page says it,
                // in the dialog, where what they typed still is
                PutSample();

                if (app.Clients[client] != null)
                {
                    _problem.SetFor(client, failure);
                    _isNew.SetFor(client, true);
                }
            }
        }
    }

    /// <returns>Why there is no programme, in words for the host, or null when it is on the air.</returns>
    private async Task<string?> TryMakeAsync(int number, string userId, string text, Uri? link, string site, int minutes, Tone tone, DateTimeOffset since, DateTime began)
    {
        var title = "";

        // A file that was longer than the field holds was cut to fit it, and pasted text stops there too
        var isFull = link == null && Sources.IsFull(text);

        if (link != null)
        {
            if (await WhyNotAsync(userId, Costly.Fetch) is { } used)
            {
                return used;
            }

            try
            {
                using var scraper = new WebScraper(Reader);

                // The limit ends the reading itself, and not only the wait for it
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
                limit.CancelAfter(LongestFetch);
                var page = await scraper.ScrapeSinglePageAsync(new SinglePageScrapeConfig { Url = link.AbsoluteUri, OutputFormat = WebScraperOutputFormat.Markdown }, limit.Token).WaitAsync(LongestFetch);
                (text, title) = (page.Content ?? "", Sources.CleanTitle(page.Title));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"A page could not be read for studio {Tag}: {e.GetType().Name}");
                return "That page couldn't be read. Paste its text instead.";
            }
        }

        var (passages, isCut) = Sources.Split(text);

        if (Sources.WhyNot(passages) is { } tooShort)
        {
            return link != null ? "That page has too little text to make a programme of. Paste its text instead." : tooShort;
        }

        if (title.Length == 0)
        {
            title = Sources.TitleFrom(passages);
        }

        if (!Step(number, "Checking the document"))
        {
            return null;
        }

        // The document, its title and the site's name are shown to everybody who has the studio's link, so a safety model reads all of it first.
        // What it refuses, or could not read, is not shown, not said and not kept
        var pieces = new List<string> { site.Length > 0 ? $"{title}\n{site}" : title };
        var piece = new StringBuilder();

        foreach (var passage in passages)
        {
            if (piece.Length > 0 && piece.Length + passage.Text.Length > CheckPiece)
            {
                pieces.Add(piece.ToString());
                piece.Clear();
            }

            piece.AppendLine(passage.Text);
        }

        pieces.Add(piece.ToString());

        switch (await CheckAsync(userId, [.. pieces]))
        {
            case Checked.Refused:
                return "The hosts can't make a programme of that document.";
            case Checked.NotChecked:
                return "The document couldn't be checked right now, so no programme was made. Try again in a moment.";
        }

        // A programme counts once its document has been read and has passed its check. A link that can't be read and a document that is refused use none
        if (await WhyNotAsync(userId, Costly.Programme) is { } tooMany)
        {
            return tooMany;
        }

        if (!Step(number, "Planning the running order"))
        {
            return null;
        }

        var source = new Source(title, site, passages, isCut || isFull);
        var plan = await ThinkAsync<OrderForm>(userId, Script.Order(Math.Min(RunningOrder.SegmentsFor(minutes), passages.Count)), Script.OrderFor(source), app.StoppingToken, LongestPlan);

        if (plan.IsOut)
        {
            return DailyLimit.WhyNot(Costly.Thought, int.MaxValue);
        }

        // Code proves the order and sets every time. What a model proposed is used as far as it holds
        var (order, isRepaired) = RunningOrder.Prove(plan.Value, source, minutes);

        // The titles are a model's words on every page, so they pass the safety check too, or the segments are called "Part 1" and so on
        if (order.Where((s, i) => s.Title != RunningOrder.PartTitle(i)).Any() && await CheckAsync(userId, string.Join("\n", order.Select(s => s.Title))) != Checked.Passed)
        {
            order = [.. order.Select((s, i) => s with { Title = RunningOrder.PartTitle(i) })];
            isRepaired = true;
        }

        Log.Instance.Info($"A running order of {order.Count} segments for {minutes} min was made in studio {Tag}{(isRepaired ? ", repaired by the rules" : "")}{(plan.Value == null ? ", without a model" : "")}");

        if (!Step(number, "Going on air"))
        {
            return null;
        }

        var kept = new Kept(source, order, minutes, tone);

        var (mayGoOn, isKept) = await KeepProgrammeAsync(userId, kept, since, began);

        if (!mayGoOn)
        {
            // The host deleted their data while the programme was made. Nothing of it stays, here or in the database.
            // A studio that is still open after that gets its sample back, so it does not stand at "Going on air" for good
            return "Your data was deleted while the programme was made, so it was not kept or put on the air.";
        }

        lock (_gate)
        {
            if (Number == number && userId == _owner)
            {
                _kept = kept;
                Put(new Programme(order), source, order, isSample: false, minutes, tone, userId, Stage.OnAir);
                _show.Value = _show.Value with { IsNotKept = !isKept };
            }
        }

        return null;
    }

    /// <summary>Says on every page what is being done. False when another programme has been put on meanwhile, or the studio was cleared.</summary>
    private bool Step(int number, string step)
    {
        lock (_gate)
        {
            if (Number != number || Now != Stage.Making)
            {
                return false;
            }

            _show.Value = _show.Value with { Step = step };
            return true;
        }
    }

    private async Task<FileUploadResult> UploadStartAsync(FileUploadStartArgs args) =>
        Path.GetExtension(args.FileName).ToLowerInvariant() is ".txt" or ".md" or ".markdown" or ".text" && args.Size <= LargestFile
            ? new FileUploadResult(true)
            : new FileUploadResult(false, "Choose a plain text or Markdown file.");

    /// <summary>A file's text goes into the dialog's text field, where its owner sees what the hosts will get.</summary>
    private async Task UploadCompleteAsync(FileUploadCompleteArgs args)
    {
        if (args.LocalTempFilePath is not { } path)
        {
            throw new UserException("The file didn't arrive. Try again.");
        }

        var bytes = await File.ReadAllBytesAsync(path);
        File.Delete(path);
        var text = new UTF8Encoding(false, false).GetString(bytes);

        if (text.Count(c => c == '\uFFFD' || char.IsControl(c) && c is not ('\n' or '\r' or '\t')) > text.Length / 50)
        {
            throw new UserException("That file isn't plain text.");
        }

        _draftText.Value = text.Length <= Sources.Longest ? text : text[..Sources.Longest];
        _draftLink.Value = "";
    }
}

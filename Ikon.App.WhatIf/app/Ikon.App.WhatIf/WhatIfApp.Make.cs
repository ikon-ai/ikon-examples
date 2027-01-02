/// <summary>Where the AI comes in: it turns words into building blocks, and says what happened. Everything it gives is checked in Model.</summary>
public partial class WhatIfApp
{
    private const LLMModel Architect = LLMModel.Claude55Sonnet;
    private const LLMModel Quick = LLMModel.Claude55Haiku;

    // Takes over when the first one is late, fails or gives something that can't be used
    private const LLMModel Second = LLMModel.Claude45Haiku;

    private static readonly TimeSpan LongestMaking = TimeSpan.FromSeconds(35);
    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestWeather = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestSearch = TimeSpan.FromSeconds(12);

    /// <summary>How many characters of a web page are given to the AI.</summary>
    private const int LongestPage = 2500;
    private const int PagesPerSearch = 3;

    private static readonly HttpClient Web = new() { Timeout = LongestWeather };

    /// <summary>What somebody wrote or said: a question about the business, or a new business.</summary>
    private async Task SayAsync(string said)
    {
        var words = said.Trim();

        if (words.Length == 0)
        {
            return;
        }

        if (words.Length > Drafting.LongestDescription)
        {
            throw new UserException("That is a bit long. Try it in a few sentences.");
        }

        Begin("Thinking");

        try
        {
            var (board, room) = (Board, _emptied);
            _offer.Value = null;
            await UseAsync(Costly.Question);
            var fine = IsFriendlyAsync(words);
            var asked = await AskAsync<Asked>([Quick, Second], LongestAnswer, Script.Listener, Script.Ask(words, board.Business, board.WhatIf), _ => null);

            if (!await fine || asked.IsHarmful)
            {
                throw new UserException("What If can’t help with that. Try another idea.");
            }

            if (asked.IsNewBusiness)
            {
                await UseAsync(Costly.Business);
                _working.Value = "Building it";
                await MakeAsync(words, room);
            }
            else
            {
                await AnswerAsync(words, asked, board.Business);
            }

            // Whatever they typed while waiting stays
            if (_words.Value.Trim() == words)
            {
                _words.Value = "";
            }
        }
        catch (InvalidOperationException e)
        {
            Log.Instance.Warning($"Room {Room} got no answer: {e.Message}");
            throw new UserException("No answer came. Try again.");
        }
        finally
        {
            _working.Value = null;
        }
    }

    private void Begin(string what)
    {
        lock (_gate)
        {
            if (_working.Value != null)
            {
                throw new UserException("Something else is being worked out. Try again in a moment.");
            }

            _working.Value = what;
        }

        _problem.Value = null;
    }

    /// <param name="room">How often the room had been emptied when the words came.</param>
    private async Task MakeAsync(string words, int room)
    {
        var draft = await AskAsync<Draft>([Architect, Quick], LongestMaking, Script.Architect, Script.Describe(words, app.CurrentClientContext?.Locale ?? "en"), d => d.IsBusiness && !d.IsHarmful ? Drafting.WhyNot(d) : null);
        var texts = IsFriendlyAsync($"{draft.Name}\n{draft.Reply}\n{draft.CannotModel}\n{draft.Nearest}\n{draft.Town}\n{draft.Session}\n{draft.Bought}");

        if (Drafting.WhyNot(draft) is { } reason)
        {
            throw new UserException(draft.Reply.Length is > 0 and < 200 && await texts ? draft.Reply : reason);
        }

        var business = Drafting.Make(draft, words, DateOnly.FromDateTime(DateTime.UtcNow));
        business = await ReadClimateAsync(business.Climate, draft.Latitude, draft.Longitude) is { } climate ? business with { Climate = climate } : business;
        business = business with { Id = NewId(), Seed = Outlook.MiddleSeason(business) };

        if (!await texts)
        {
            throw new UserException("What If can’t help with that. Try another idea.");
        }

        var offer = new Offer(Tidy(draft.CannotModel), "", business, Searches.For(business, draft.Trade, draft.Country, Today.Year), Me);

        if (Drafting.WhyUnfit(draft) is { } unfit)
        {
            var text = Tidy(draft.Nearest);

            lock (_gate)
            {
                CheckRoom(room);
                _offer.Value = offer with { Why = offer.Why.Length > 0 ? offer.Why : unfit, Text = text, Nearest = text.Length > 0 ? business : null };
            }

            return;
        }

        await PlaceAsync(offer, room);
    }

    /// <summary>Puts a new business in the room.</summary>
    private async Task PlaceAsync(Offer offer, int room)
    {
        if (offer.Nearest is not { } business)
        {
            return;
        }

        lock (_gate)
        {
            CheckRoom(room);
            _authors.Value = Author.Join(_authors.Value, offer.By, DateTimeOffset.UtcNow);
            Do($"New: {business.Name}", board => board with { Business = business, WhatIf = null }, isNewDay: true);
            TellPlainly(offer.Why);
        }

        await KeepAndListAsync();
        FindSourcesAsync(business, offer.Searches).ObserveInBackground();
    }

    private Task TakeOfferAsync(Offer offer) => _offer.Value == offer ? PlaceAsync(offer, _emptied) : Task.CompletedTask;

    /// <summary>Refuses a business that was described before the room was deleted, because it would fill the room again.</summary>
    private void CheckRoom(int room)
    {
        if (room != _emptied)
        {
            throw new UserException("The business here was deleted meanwhile. Describe yours again.");
        }
    }

    /// <param name="about">The business that was on the page when they asked.</param>
    private async Task AnswerAsync(string words, Asked asked, Business about)
    {
        var changes = Asking.Make(asked, about, words);
        var cannot = Tidy(asked.CannotModel);

        if (cannot.Length > 0 && !await IsFriendlyAsync(cannot))
        {
            cannot = "";
        }

        // Nobody should think that all of it is in the numbers
        if (cannot.Length == 0 && changes.Count > 0 && changes.Count < asked.Changes.Count)
        {
            cannot = "I couldn’t turn a part of your question into a change.";
        }

        CheckAbout(about);

        if (changes.Count == 0 && !asked.IsQuestion)
        {
            _told.Value = new Told(_told.Value.Text, cannot.Length > 0 ? cannot : "I couldn’t turn that into a change. Try it with a price, people, hours or the weather.");
            return;
        }

        if (changes.Count > 0)
        {
            lock (_gate)
            {
                CheckAbout(about);
                var before = Board;
                var whatIf = new WhatIf([.. (asked.IsMore ? before.WhatIf?.Changes ?? [] : []).Concat(changes).TakeLast(WhatIf.MostChanges)]);
                Do(whatIf.Say(before.Business), board => board with { WhatIf = whatIf }, isNewDay: true);
                TellPlainly(cannot);
            }

            await KeepAsync();
        }

        var explained = await ExplainAsync(words, cannot);

        // Somebody may move a slider meanwhile. The numbers of the answer would be old then, so it is written once more
        if (explained == Explained.TooLate && Board.Business.IsSameAs(about))
        {
            explained = await ExplainAsync(words, cannot);
        }

        switch (Telling.Without(explained, hasChange: changes.Count > 0, cannot))
        {
            case Unsaid.ShowNote:
                _told.Value = _told.Value with { Cannot = cannot };
                break;
            case Unsaid.TryAgain:
                // The words stay in the field, because the page has shown nothing for them
                throw new UserException("No answer came. Try again.");
        }
    }

    /// <summary>An answer about one business means nothing for another that came in its place.</summary>
    private void CheckAbout(Business about)
    {
        if (!Board.Business.IsSameAs(about))
        {
            throw new UserException("Another business was opened before the answer was ready. Ask again about this one.");
        }
    }

    /// <summary>Lets the AI say why it turned out so. The plain sentence is on the page already, and stays when nothing better comes.</summary>
    private async Task<Explained> ExplainAsync(string words, string cannot)
    {
        int version;
        Season? season;
        WhatIf? whatIf;

        lock (_gate)
        {
            (version, season, whatIf) = (_version, _season.Value, Board.WhatIf);
        }

        if (season == null)
        {
            return Explained.No;
        }

        var facts = Facts.Of(season.Now, season.NowResult, season.Then, season.ThenResult);
        string? text = null;

        try
        {
            await AskAsync<Told>([Quick, Second], LongestAnswer, Script.Teller, Script.Tell(words, season.Now, whatIf, facts), told =>
            {
                (text, var problem) = Telling.Fill(told.Text, facts, words);
                return problem;
            });

            var isFine = text != null && await IsFriendlyAsync(text);

            lock (_gate)
            {
                if (version != _version)
                {
                    return Explained.TooLate;
                }

                if (isFine)
                {
                    _told.Value = new Told(text!, cannot);
                    return Explained.Yes;
                }
            }
        }
        catch (Exception e) when (e is InvalidOperationException or UserException)
        {
            // After a change the plain sentence already says what happened, and for a question the caller says that no answer came
        }

        return Explained.No;
    }

    /// <summary>Puts numbers from public pages in place of guesses, a little after the business is on the page.</summary>
    private async Task FindSourcesAsync(Business made, IReadOnlyList<Search> searches)
    {
        if (searches.Count == 0)
        {
            return;
        }

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(1), "finding public numbers");
            using var searcher = new WebSearcher(WebSearcherModel.Google);
            var results = await Task.WhenAll(searches.Select(s => searcher.SearchPagesAsync(new SearchConfig { Query = s.Query, MaxResults = PagesPerSearch, Timeout = LongestSearch })));
            var pages = results.SelectMany(r => r).Where(r => r.Content.Length > 0).DistinctBy(r => r.Url).Select(r => new WebPage(r.Title, r.Url, r.Content[..Math.Min(r.Content.Length, LongestPage)])).ToList();

            if (pages.Count == 0)
            {
                return;
            }

            var finds = await AskAsync<Finds>([Quick, Second], LongestAnswer, Script.Librarian, Script.Find(made, searches, pages), _ => null);
            var found = new Dictionary<Dial, Assumption>();

            foreach (var find in finds.All.Where(f => searches.Any(s => s.Dial == f.Dial)))
            {
                if (Source.Check(find, pages, made.Mode) is { } known && made.Dials[find.Dial] is var guess && IsPlausible(known.Value, guess))
                {
                    found[find.Dial] = known;
                }
            }

            // The cards show the titles of the pages
            if (found.Count == 0 || !await IsFriendlyAsync(string.Join('\n', found.Values.Select(f => f.Note))))
            {
                return;
            }

            lock (_gate)
            {
                _history.Value = _history.Value.Each(board => board.Business.IsSameAs(made) ? board with { Business = Source.Use(board.Business, found) } : board);

                // The room may show another business by now, and what is said about that one stays
                if (Board.Business.IsSameAs(made))
                {
                    Show(isNewDay: false);

                    // An explanation of the numbers as they were would now be wrong
                    TellPlainly(_told.Value.Cannot);
                }
            }

            await KeepAsync();
        }
        catch (Exception e)
        {
            // The guesses stay, and say that they are guesses
            Log.Instance.Warning($"No public numbers for room {Room}: {e.GetType().Name}");
        }
    }

    /// <summary>A number three times the guess is about something else, such as a monthly wage or another currency.</summary>
    private static bool IsPlausible(double value, Assumption guess) => guess.Value > 0 && value / guess.Value is > 0.34 and < 3;

    /// <summary>The place's own weather of ten years. Only the coordinates leave the app.</summary>
    private static async Task<Climate?> ReadClimateAsync(Climate guess, double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || Math.Abs(latitude) > 85 || Math.Abs(longitude) > 180 || guess.Basis != Basis.Guess)
        {
            return null;
        }

        var link = Examples.PowerLink(latitude, longitude);

        try
        {
            return Source.ReadClimate(await Web.GetStringAsync(link), link);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Log.Instance.Warning($"The weather records didn’t come: {e.GetType().Name}");
            return null;
        }
    }

    private static string Tidy(string text) => text.Trim() is { Length: > 0 and <= 220 } fine ? fine : "";

    /// <summary>Whether something is fit for others.</summary>
    /// <exception cref="UserException">The check failed twice. What nobody could check is not used.</exception>
    private static async Task<bool> IsFriendlyAsync(string text)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(LongestCheck);
                return Friendly.Is(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check a text failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    throw new UserException("That couldn’t be checked, so it wasn’t used. Try again.");
                }
            }
        }
    }

    /// <summary>Asks one model after the other until an answer can be used.</summary>
    /// <param name="refuse">Says what is wrong with an answer, or null. The next model is told.</param>
    /// <exception cref="InvalidOperationException">No model gave a usable answer.</exception>
    private static async Task<T> AskAsync<T>(LLMModel[] models, TimeSpan longest, string system, string question, Func<T, string?> refuse) where T : class
    {
        Exception? last = null;
        var asked = question;

        foreach (var model in models)
        {
            using var late = new CancellationTokenSource(longest);
            var clock = Stopwatch.StartNew();

            try
            {
                var answer = await Emerge.Run<T>(model, new LLMContext(), pass =>
                {
                    pass.SystemPrompt = system;
                    pass.Command = asked;
                    pass.ReasoningEffort = ReasoningEffort.None;

                    // These routes keep nothing of what they are sent
                    pass.Regions = [ModelRegion.Eu, ModelRegion.Us];
                }, late.Token).AsTask().WaitAsync(longest);

                Log.Instance.Debug($"{model} gave {typeof(T).Name} in {clock.Elapsed.TotalSeconds:0.0} s");

                if (refuse(answer) is not { } problem)
                {
                    return answer;
                }

                last = new InvalidOperationException(problem);
                asked = $"{question}\n\nAn earlier answer was refused: {problem}";
                
                // What was wrong with it may quote what the person said
                Log.Instance.Info($"An answer of {model} for {typeof(T).Name} was refused");
            }
            catch (Exception e)
            {
                last = e;
                Log.Instance.Warning($"{model} gave no {typeof(T).Name}: {e.GetType().Name}");
            }
        }

        throw new InvalidOperationException($"No model gave a usable {typeof(T).Name}", last);
    }
}

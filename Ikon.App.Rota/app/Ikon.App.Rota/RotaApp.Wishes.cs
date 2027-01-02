/// <summary>
/// Wishes: somebody says or types one, a model turns it into at most three rules of the kinds in Rules/Wish.cs, code checks each against the team and writes it back as a plain sentence,
/// and the person confirms. A team member's wish then waits for the manager; the manager's own goes into the plan at once. No words and no rules are logged.
/// </summary>
public partial class RotaApp
{
    // Zero retention and no training on Amazon Bedrock in the EU or the United States (data/ai/ai_models.json). The route without a region is not used
    private const LLMModel Translator = LLMModel.Claude55Haiku;
    private static readonly ModelRegion[] TranslatorRegions = [ModelRegion.Eu, ModelRegion.Us];

    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them. 'ikon model show' says what a model does
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(15);

    private const string NoRule = "This app has no rule for that wish. Its rules cover days off, weekdays and kinds of shift that somebody can't or would rather not work, a kind they prefer, a limit on how many in a row or in a week, two people working apart or together, and one wanted shift.";

    private readonly Allowance _asking = new(most: 12, TimeSpan.FromMinutes(1));

    /// <summary>Somebody typed a wish, or said one that was written down. A model turns it into rules, and the page asks the person whether that is what they meant.</summary>
    /// <param name="heardAs">The number of the recording these words were written down from, or null when they were typed.</param>
    private async Task AskAsync(int client, string typed, long? heardAs = null)
    {
        var words = Heard.Tidy(typed);

        Board board;
        Seat seat;
        Team team;
        Reader reader;
        string? speaker;
        long asked;

        lock (_gate)
        {
            (board, seat) = Here(client);
            reader = board.ReaderOf(seat.UserId, seat.ViewAs);

            // One wish of a page at a time. The words of a recording take the place of its "hearing"
            if (heardAs == null ? seat.Draft?.State is "reading" or "hearing" : seat.Asked != heardAs || seat.Draft?.State != "hearing")
            {
                return;
            }

            if (board.WhyNotAsk(reader) is { } reason)
            {
                throw new Refused(reason);
            }

            if (words.Count(char.IsLetter) < 3)
            {
                throw new Refused("Say or type a wish first.");
            }

            speaker = reader.Role == "manager" ? null : board.Team.People.First(p => p.Id == reader.Me).Name;
            team = board.Team;
        }

        if (!_asking.Take(seat.UserId, DateTimeOffset.UtcNow))
        {
            throw new Refused("You have sent a lot of wishes in a minute. Wait a moment and send this one again.");
        }

        if (await WhyNotAsync(seat.UserId, Costly.Wish) is { } limit)
        {
            throw new Refused(limit);
        }

        lock (_gate)
        {
            // While the day's count was saved the page may have left, sent another wish, or become somebody else: this wish is only counted once it is this page's wish
            if (!_seats.TryGetValue(client, out var now) || now != seat || BoardOf(client) != board || board.ReaderOf(seat.UserId, seat.ViewAs) != reader
                || (heardAs == null ? seat.Draft?.State is "reading" or "hearing" : seat.Asked != heardAs))
            {
                return;
            }

            asked = ++seat.Asked;
            (seat.Draft, seat.Notice) = (new Draft("reading", words, [], null, false, reader.Me), null);
        }

        Show(client);
        Script.HeardAll? heard = null;
        var clock = Stopwatch.StartNew();

        try
        {
            heard = await Emerge.Run<Script.HeardAll>(Translator, new LLMContext(), pass =>
            {
                pass.SystemPrompt = Script.Reading;
                pass.Command = Script.Question(team, speaker, Heard.Today(DateTimeOffset.UtcNow, seat.Zone), words);
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.Regions = TranslatorRegions;
            }).AsTask().WaitAsync(LongestReading);
            Log.Instance.Info(FormattableString.Invariant($"A model read a wish of user {seat.UserId} in {clock.Elapsed.TotalSeconds:0.0} s"));
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A wish of user {seat.UserId} was not read: {e.GetType().Name}");
        }

        lock (_gate)
        {
            // The page left, sent another wish, threw this one away, or its board is gone: the answer is for nothing that is still there
            if (!_seats.TryGetValue(client, out var now) || now != seat || seat.Asked != asked || seat.Draft?.State != "reading" || BoardOf(client) != board)
            {
                return;
            }

            // Whoever let go of their name or picked another while the model read gets no sentence: it was written for the name they had
            seat.Draft = board.ReaderOf(seat.UserId, seat.ViewAs) != reader ? null
                : heard == null ? new Draft("refused", words, [], "The AI didn't answer. Try again.", false, reader.Me)
                : board.ToDraft(reader, words, Script.ToRules(heard), heard.HasMore, NoRule);
        }

        Show(client);
    }

    /// <summary>The person read the sentences and said yes. The manager's rules go into the plan and it is solved again; a team member's wait for the manager.</summary>
    /// <param name="musts">For each rule on the page, whether it is a must.</param>
    private async Task ConfirmAsync(int client, bool[] musts)
    {
        Board board;
        Seat seat;
        Draft draft;
        Reader reader;

        lock (_gate)
        {
            (board, seat) = Here(client);

            if (seat.Draft is not { State: "ready" } ready)
            {
                return;
            }

            (draft, reader) = (ready, board.ReaderOf(seat.UserId, seat.ViewAs));

            if (board.WhyNotAsk(reader) is { } reason)
            {
                throw new Refused(reason);
            }
        }

        // A team member's words go to their manager, so a safety model reads them first. Words it did not pass, or could not read, are not kept: the rule goes without them, and the person is told
        var words = draft.Words;

        if (reader.Role == "staff" && (await WhyNotAsync(seat.UserId, Costly.Check) != null || await CheckAsync(words, seat.UserId) != Fit.Yes))
        {
            words = null;
        }

        bool isSolve;

        lock (_gate)
        {
            // The page sent another wish or confirmed this one already, or the team changed under it, while the words were checked
            if (!_seats.TryGetValue(client, out var now) || now != seat || seat.Draft != draft || BoardOf(client) != board)
            {
                return;
            }

            seat.Draft = null;
            // The wish is bound here to the name the person holds now: a sentence written for another name is refused
            isSolve = board.Confirm(board.ReaderOf(seat.UserId, seat.ViewAs), seat.UserId, draft, musts, words, DateTimeOffset.UtcNow);
            seat.Notice = reader.Role == "staff" && words == null ? "Your manager gets the rule, not your words." : null;
            After(board);
        }

        ShowAll(board);

        if (isSolve)
        {
            Solve(board, seat.UserId);
        }
    }

    private void Discard(int client)
    {
        lock (_gate)
        {
            if (_seats.TryGetValue(client, out var seat))
            {
                (seat.Draft, seat.Asked) = (null, seat.Asked + 1);
            }
        }

        Show(client);
    }

    /// <summary>What a manager does with a wish: "take" it into the plan, make it a "must" or a "wish", or "remove" it. A team member can remove their own.</summary>
    private void Decide(int client, string id, string what)
    {
        Board board;
        Seat seat;
        bool isSolve;

        lock (_gate)
        {
            (board, seat) = Here(client);
            isSolve = board.Decide(board.ReaderOf(seat.UserId, seat.ViewAs), seat.UserId, id, what);
            After(board);
        }

        ShowAll(board);

        if (isSolve)
        {
            Solve(board, seat.UserId);
        }
    }

    /// <summary>The manager takes a fix the solver offered: one must becomes a preference, the plan is solved again, and the board keeps a note of why.</summary>
    private void Fix(int client, string wishId)
    {
        Board board;
        Seat seat;

        lock (_gate)
        {
            (board, seat) = AsManager(client);

            if (!board.TakeFix(wishId))
            {
                return;
            }

            After(board);
        }

        ShowAll(board);
        Solve(board, seat.UserId);
    }

    /// <summary>The microphone was pressed. The press is counted here. The page sends its recording, of at most <see cref="Clip.Longest"/>, only when this has said yes, and <see cref="HearAsync"/> listens to nothing else.</summary>
    private async Task MicAsync(int client)
    {
        Seat seat;

        lock (_gate)
        {
            (var board, seat) = Here(client);

            if (board.WhyNotAsk(board.ReaderOf(seat.UserId, seat.ViewAs)) is { } reason)
            {
                throw new Refused(reason);
            }
        }

        if (await WhyNotAsync(seat.UserId, Costly.Talk) is { } limit)
        {
            throw new Refused(limit);
        }

        lock (_gate)
        {
            seat.Listening = DateTimeOffset.UtcNow;
        }

        Show(client);
    }

    private void MicOff(int client)
    {
        lock (_gate)
        {
            if (_seats.TryGetValue(client, out var seat))
            {
                seat.Listening = null;
            }
        }

        Show(client);
    }

    /// <summary>The recording of one press has come. It is written down by a recognizer and then read as a typed wish would be. The page shows that it is being heard.</summary>
    /// <param name="sound">16-bit samples in base64.</param>
    private async Task HearAsync(int client, string sound)
    {
        Seat seat;
        long asked;

        lock (_gate)
        {
            if (!_seats.TryGetValue(client, out seat!))
            {
                return;
            }

            // Sound for a press that was never counted, or one that was counted long ago, is not listened to. The page is told, so that nobody waits for an answer that will not come
            if (seat.Listening is not { } since || DateTimeOffset.UtcNow - since > Clip.Longest + TimeSpan.FromSeconds(20))
            {
                seat.Listening = null;
                throw new Refused("That recording came without a press of the microphone that counted, or too long after it. Press the microphone and say it again.");
            }

            seat.Listening = null;
            asked = ++seat.Asked;
            (seat.Draft, seat.Notice) = (new Draft("hearing", "", [], null, false, null), null);
        }

        Show(client);

        try
        {
            byte[] bytes;

            try
            {
                // More than the page can send is not read at all
                bytes = sound.Length <= Clip.MostCharacters ? Convert.FromBase64String(sound) : throw new FormatException();
            }
            catch (FormatException)
            {
                throw new Refused("The recording was too long. Say one wish in a sentence or two.");
            }

            if (Clip.WhyNot(bytes.Length) is { } unheard)
            {
                throw new Refused(unheard);
            }

            string text;

            try
            {
                // A recording that ran its full length is a little over the longest: it is heard up to the longest
                var samples = Clip.Samples(Clip.Cut(bytes));
                using var recognizer = new SpeechRecognizer(Recognizer);
                text = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = samples, SampleRate = Clip.Rate, ChannelCount = 1, Language = "en" }).WaitAsync(LongestListening)).Text ?? "";
            }
            catch (Exception e)
            {
                // The press stays counted, so nobody can go on sending sound without a limit while the recognizer fails
                Log.Instance.Warning($"A recording of user {seat.UserId} was not written down: {e.GetType().Name}");
                throw new Refused("The app couldn't make out the recording. Say the wish again, or type it.");
            }

            // Noise comes back as a note in brackets, such as "(clattering)"
            var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();
            Log.Instance.Debug(FormattableString.Invariant($"A recording of {Clip.Length(bytes.Length).TotalSeconds:0.0} s from user {seat.UserId} was written down"));

            if (words.Count(char.IsLetter) < 3)
            {
                throw new Refused("The app heard no words in the recording. Say the wish again, or type it.");
            }

            await AskAsync(client, words, asked);
        }
        finally
        {
            bool isLeft;

            lock (_gate)
            {
                // Whatever ended it, the page does not go on saying that it is hearing
                isLeft = seat.Asked == asked && seat.Draft?.State == "hearing";

                if (isLeft)
                {
                    seat.Draft = null;
                }
            }

            if (isLeft)
            {
                Show(client);
            }
        }
    }

    /// <summary>What happens to a trade: a team member "ask"s for one, the other "agree"s, the manager "approve"s, and any of them can "drop" it.</summary>
    private void TradeStep(int client, string what, string id, int day, int toPerson, int toDay, long epoch)
    {
        Board board;

        lock (_gate)
        {
            (board, var seat) = Here(client);
            var reader = board.ReaderOf(seat.UserId, seat.ViewAs);

            if (what == "ask")
            {
                board.Current(epoch);
                board.TradeAsk(reader, seat.UserId, day, toPerson, toDay, DateTimeOffset.UtcNow);
            }
            else
            {
                board.TradeStep(reader, seat.UserId, what, id, DateTimeOffset.UtcNow);
            }

            After(board);
        }

        ShowAll(board);
    }
}

/// <summary>
/// The job: what a page may ask for, and what the models are asked. The app holds a photo only in this server's memory. The one a job begins with stays there, for the person's own pages,
/// until its card is written, or until the job is ended or refused or the server stops; a photo taken to check a step is dropped as soon as a model has answered. None is written anywhere or logged.
/// </summary>
public partial class LooseScrewApp
{
    // Claude on Amazon Bedrock, in the EU or the United States: those routes keep nothing of a call and train on nothing. The route without a region keeps calls for 30 days, so it is left out
    private const LLMModel Eye = LLMModel.Claude55Haiku;

    // The card is the diagnosis, so the stronger model writes it, on the same kind of route
    private const LLMModel Hand = LLMModel.Claude55Sonnet;
    private static readonly ModelRegion[] EyeRegions = [ModelRegion.Eu, ModelRegion.Us];

    private const int LargestPicture = 6 * 1024 * 1024;

    /// <summary>The longest side of a picture that a model gets, and of the small one the person's own page shows.</summary>
    private const int PhotoSize = 1024;
    private const int ThumbSize = 420;
    private const int LongestNote = 200;

    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(35);
    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(30);

    private Job? _job;

    /// <summary>The photo the job began with, as a model gets it, and small for the page.</summary>
    private byte[]? _photo;
    private string _thumb = "";

    /// <summary>What did not work and can be tried again: "look" or "write".</summary>
    private string? _stuck;

    /// <summary>The job and the step whose photo a model is looking at now. A check that ends clears it only when it is its own, so a check of an ended job never frees or holds up a later one.</summary>
    private (Job Job, int Step)? _checking;

    /// <summary>A link is being made for the open job's card, so a second press makes no second one.</summary>
    private bool _isSharing;

    private readonly Allowance _photographing = new(most: 6, TimeSpan.FromSeconds(60));

    private sealed record Press(string T, string? V, string? M, string? N, int Q, bool On);

    private static readonly JsonSerializerOptions PressFormat = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Everything a page does comes here, as a small message with the moment of the job that the page showed. An answer, a step or a photo check meant for an earlier moment is not done.</summary>
    private async Task ActAsync(string message)
    {
        Press? press;

        try
        {
            press = JsonSerializer.Deserialize<Press>(message, PressFormat);
        }
        catch (JsonException)
        {
            return;
        }

        var (value, moment) = (press?.V ?? "", press?.M ?? "");

        if (press?.T == "ok")
        {
            _problem.Value = null;
            return;
        }

        // Only the person's own bench acts on the job. A page that shows somebody's card by its link can do nothing here
        if (ReactiveScope.UserId != UserId || _cardPage.Value != null)
        {
            return;
        }

        switch (press?.T)
        {
            case "sample":
                BeginSample(value);
                break;
            case "photo":
                await BeginAsync(value, press.N ?? "");
                break;
            case "again":
                await TryAgainAsync(moment);
                break;
            case "answer":
                Answer(press.Q, value, moment);
                break;
            case "tick":
                Change(job => job.Tick(moment, press.Q, press.On), isQuiet: true);
                break;
            case "start":
                Change(job => job.Start(moment));
                break;
            case "next":
                Change(job => job.Next(moment));
                break;
            case "back":
                Change(job => job.Back(moment));
                break;
            case "repeat":
                Repeat(moment);
                break;
            case "check":
                await CheckAsync(value, moment);
                break;
            case "say":
                ListenAsync(ReactiveScope.ClientId, value, moment).ObserveInBackground();
                break;
            case "end":
                End(moment);
                break;
            case "mute":
                await MuteAsync(press.On);
                break;
            case "menu":
                _isSettings.Value = true;
                break;
            case "send":
                _link.Value = await ShareAsync();
                break;
        }
    }

    /// <summary>A picture as a page sends it, decoded and made small. Encoding it again also leaves behind whatever the camera wrote into the file, such as the place it was taken.</summary>
    private static byte[] ReadPicture(string dataUrl, int size)
    {
        var comma = dataUrl.IndexOf(',', StringComparison.Ordinal);

        if (!dataUrl.StartsWith("data:image/", StringComparison.Ordinal) || comma < 0 || dataUrl.Length > LargestPicture)
        {
            throw new UserException("That photo didn't arrive. Try again.");
        }

        try
        {
            var bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
            // Read from the file's first bytes: nothing is decoded before the size is known to be small enough
            var (width, height) = ImageUtils.GetImageDimensions(bytes);
            return Picture.WhyNot(width, height) is { } reason ? throw new UserException(reason) : ImageUtils.EncodeJpeg(bytes, size, 82).Bytes;
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Debug($"A picture of {dataUrl.Length} characters could not be read: {e.GetType().Name}");
            throw new UserException("That photo can't be read. Try again.");
        }
    }

    /// <summary>Why a new job can't begin now, or null. Called with the gate held.</summary>
    /// <param name="isPhoto">A photo may take the place of a job that came to nothing or to its end. A sample job never replaces one.</param>
    private string? WhyNotBegin(bool isPhoto = false) =>
        // A job that began now would be saved over the one that is still being read
        _isLoading && !_isLoaded ? "Still fetching your saved job. Try again in a moment."
        : _job == null || (isPhoto && _job.Phase is Phase.Unsure or Phase.NoCard or Phase.Refused or Phase.Done) ? null
        : "End the job you have open first.";

    private void BeginSample(string key)
    {
        if (Samples.Find(key) is not { } sample)
        {
            return;
        }

        Job job;

        lock (_gate)
        {
            if (WhyNotBegin() is { } reason)
            {
                throw new UserException(reason);
            }

            job = _job = Job.Begin(Stored.NewId(), DateTimeOffset.UtcNow, sample);
            (_photo, _thumb, _stuck, _isLoaded) = (null, "", null, true);
        }

        Changed(job);
    }

    /// <summary>A photo of something broken has come from a page: a model looks at it, and the rules read what the model says.</summary>
    private async Task BeginAsync(string dataUrl, string note)
    {
        // Taken before anything is waited for: a photo sent before "Delete my data" begins no job after it
        var began = DateTimeOffset.UtcNow;
        note = note.Trim();

        if (note.Length > LongestNote)
        {
            // Not cut: the end of a note can be the part that matters
            throw new UserException($"Keep the note under {LongestNote} characters.");
        }

        lock (_gate)
        {
            if (WhyNotBegin(isPhoto: true) is { } busy)
            {
                throw new UserException(busy);
            }
        }

        if (!_photographing.Take(UserId, DateTimeOffset.UtcNow))
        {
            throw new UserException("Too many photos in one minute. Wait a moment and try again.");
        }

        var photo = ReadPicture(dataUrl, PhotoSize);
        var thumb = $"data:image/jpeg;base64,{Convert.ToBase64String(ImageUtils.EncodeJpeg(photo, ThumbSize, 72).Bytes)}";
        var hazards = Safety.Find([note]);

        // What the person wrote already names work that is not walked through: no model is asked, and nothing is counted
        if (hazards.Count == 0 && await WhyNotAsync(Costly.Look) is { } reason)
        {
            throw new UserException(reason);
        }

        Job job;

        lock (_gate)
        {
            if (WhyNotBegin(isPhoto: true) is { } busy)
            {
                throw new UserException(busy);
            }

            if (_keeping.IsForgottenSince(UserId, began))
            {
                throw new UserException("Your data was deleted, so that photo was not used.");
            }

            job = _job = Job.Begin(Stored.NewId(), began, note);
            (_photo, _thumb, _stuck, _isLoaded, _checking) = (photo, thumb, null, true, null);

            if (hazards.Count > 0)
            {
                job.See(null, hazards);
                (_photo, _thumb) = (null, "");
            }
        }

        Changed(job);

        if (hazards.Count == 0)
        {
            LookAsync(job).ObserveInBackground();
        }
    }

    private async Task LookAsync(Job job)
    {
        byte[]? photo;

        lock (_gate)
        {
            photo = _job == job ? _photo : null;
        }

        if (photo == null)
        {
            return;
        }

        Script.Look look;

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(2), "looking at a photo");
            var clock = Stopwatch.StartNew();
            var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [new ImagePart(photo, MimeTypes.ImageJpeg)]));
            using var late = new CancellationTokenSource(LongestLook);
            look = await Emerge.Run<Script.Look>(Eye, context, pass =>
            {
                pass.SystemPrompt = Script.Looking;
                pass.Command = Script.LookQuestion(job.Note);
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.Regions = EyeRegions;
            }, late.Token).AsTask().WaitAsync(LongestLook);
            Log.Instance.Info(FormattableString.Invariant($"A model looked at a photo of user {UserId} in {clock.Elapsed.TotalSeconds:0.0} s"));
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A photo of user {UserId} got no look: {e.GetType().Name}");
            Stick(job, Phase.Looking, "look");
            return;
        }

        var questions = (look.Questions ?? []).Select(q => (Text: (string?)q.Text, Options: (IReadOnlyList<string>?)q.Options)).ToList();
        var hazards = Safety.Find(look.Hazards ?? [], [job.Note, look.Thing, look.Says, .. questions.SelectMany(q => (q.Options ?? []).Append(q.Text))]);
        var seen = look.IsSure ? Cards.Seen(look.Thing, look.Says, questions) : null;

        if (look.IsSure && seen == null)
        {
            Log.Instance.Warning($"A model was sure of what it saw for user {UserId}, but its words did not fit the page, so the photo counts as not made out");
        }

        lock (_gate)
        {
            // The person ended the job while the model looked
            if (_job != job || !job.See(seen, hazards, OneLine(look.Says)))
            {
                return;
            }

            if (job.Phase is Phase.Unsure or Phase.Refused)
            {
                // Nothing comes of this photo, so it is not held any longer
                (_photo, _thumb) = (null, "");
            }
        }

        Changed(job);

        if (job.Phase == Phase.Writing)
        {
            WriteAsync(job).ObserveInBackground();
        }
    }

    /// <summary>A model's sentence, when it is one line that fits on the page. Otherwise nothing, and the page says it in the app's own words.</summary>
    private static string OneLine(string? says) => (says ?? "").Trim() is { Length: <= Cards.LongestSaying } line && !line.Contains('\n', StringComparison.Ordinal) ? line : "";

    /// <summary>A call to a model failed: the job waits where it was, and the page offers to try again.</summary>
    private void Stick(Job job, Phase phase, string what)
    {
        lock (_gate)
        {
            if (_job != job || job.Phase != phase)
            {
                return;
            }

            _stuck = what;
        }

        Show();
    }

    private async Task TryAgainAsync(string moment)
    {
        Job job;
        string what;

        lock (_gate)
        {
            if (_job is not { } current || current.Moment != moment || _stuck is not { } stuck)
            {
                return;
            }

            (job, what, _stuck) = (current, stuck, null);
        }

        Show();

        if (what == "write")
        {
            WriteAsync(job).ObserveInBackground();
        }
        else if (await WhyNotAsync(Costly.Look) is { } reason)
        {
            Stick(job, Phase.Looking, "look");
            throw new UserException(reason);
        }
        else
        {
            LookAsync(job).ObserveInBackground();
        }
    }

    private void Answer(int question, string answer, string moment)
    {
        answer = answer.Trim();

        if (answer.Length is 0 or > Cards.LongestAnswer)
        {
            // Not cut: the page keeps what was typed, so it can be made shorter
            throw new UserException($"Answer in at most {Cards.LongestAnswer} characters.");
        }

        Job job;

        lock (_gate)
        {
            // Read together with what the job holds already: the photo may show a car, and the answer name its brakes
            if (_job is not { } current || current.Moment != moment || !current.Answer(question, answer, Safety.Find([.. current.Words, answer])))
            {
                return;
            }

            job = current;

            if (job.Phase == Phase.Writing && Samples.Find(job.Sample) is { } sample)
            {
                job.Write(sample.Card, []);
            }
            else if (job.Phase == Phase.Refused)
            {
                (_photo, _thumb) = (null, "");
            }
        }

        Changed(job);

        if (job.Phase == Phase.Writing)
        {
            WriteAsync(job).ObserveInBackground();
        }
    }

    private async Task WriteAsync(Job job)
    {
        byte[]? photo;
        Seen? seen;

        lock (_gate)
        {
            (photo, seen) = _job == job && job.Phase == Phase.Writing ? (_photo, job.Seen) : (null, null);
        }

        if (photo == null || seen == null)
        {
            return;
        }

        if (await WhyNotAsync(Costly.Card) is { } reason)
        {
            Stick(job, Phase.Writing, "write");
            Tell(reason);
            return;
        }

        Card? card = null;
        IReadOnlyList<Hazard> hazards = [];
        var says = "";
        string? fault = null;

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(3), "writing a job card");

            // A card that does not have the shape of one goes back to the model once, with what is wrong with it
            for (var attempt = 1; attempt <= 2 && card == null && hazards.Count == 0; attempt++)
            {
                var clock = Stopwatch.StartNew();
                var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [new ImagePart(photo, MimeTypes.ImageJpeg)]));
                using var late = new CancellationTokenSource(LongestWriting);
                var problem = fault;
                var written = await Emerge.Run<Script.JobCard>(Hand, context, pass =>
                {
                    pass.SystemPrompt = Script.Writing;
                    pass.Command = Script.CardQuestion(seen, job.Answers, job.Note, problem);
                    pass.ReasoningEffort = ReasoningEffort.Low;
                    pass.Regions = EyeRegions;
                }, late.Token).AsTask().WaitAsync(LongestWriting);

                var steps = written.Steps ?? [];
                hazards = Safety.Find(written.Hazards ?? [],
                    [job.Note, seen.Thing, seen.Says, written.Fault, .. job.Answers, .. written.Tools ?? [], .. written.Parts ?? [], .. steps.SelectMany(s => new[] { s.Do, s.Result, s.Caution })]);

                if (hazards.Count == 0 && !written.IsSure)
                {
                    Log.Instance.Info(FormattableString.Invariant($"A model could not tell what is wrong for user {UserId}, after {clock.Elapsed.TotalSeconds:0.0} s"));
                    says = OneLine(written.Fault);
                    fault = null;
                    break;
                }

                (card, fault) = hazards.Count > 0 ? (null, null) : Cards.From(new Draft(written.Fault, written.Tools, written.Parts, [.. steps.Select(s => new DraftStep(s.Do, s.Result, s.Minutes, s.Act, s.Part, s.Way, s.Count, s.Tool, s.Caution))]));
                Log.Instance.Info(FormattableString.Invariant($"A model wrote a card for user {UserId} in {clock.Elapsed.TotalSeconds:0.0} s, attempt {attempt}: {(hazards.Count > 0 ? "refused by the safety rules" : card != null ? $"{card.Steps.Count} steps" : "not the shape of a card")}"));
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"No job card was written for user {UserId}: {e.GetType().Name}");
            Stick(job, Phase.Writing, "write");
            return;
        }

        if (card == null && hazards.Count == 0 && fault != null)
        {
            Stick(job, Phase.Writing, "write");
            Tell("The job card didn't come out right. Try again.");
            return;
        }

        lock (_gate)
        {
            if (_job != job || !job.Write(card, hazards, says))
            {
                return;
            }

            // The card is written, or there will be none: the photo has done its work and is not held any longer
            (_photo, _thumb) = (null, "");
        }

        Changed(job);
    }

    /// <summary>A change that a page asks for. The job itself refuses one that was made for an earlier moment.</summary>
    /// <param name="isQuiet">True for a change that the voice says nothing about, such as a tick.</param>
    private void Change(Func<Job, bool> change, bool isQuiet = false)
    {
        Job job;

        lock (_gate)
        {
            if (_job is not { } current || !change(current))
            {
                return;
            }

            job = current;
        }

        Changed(job, isQuiet);
    }

    private void Repeat(string moment)
    {
        lock (_gate)
        {
            if (_job is not { } job || job.Moment != moment)
            {
                return;
            }
        }

        SayWhereWeAre();
    }

    /// <summary>"Does this look right?": a model compares a photo with what the step should have achieved.</summary>
    private async Task CheckAsync(string dataUrl, string moment)
    {
        Job job;
        int step;

        lock (_gate)
        {
            if (_job is not { Phase: Phase.Steps } current || current.Moment != moment)
            {
                // The photo was taken for a step that is no longer on the page
                throw new UserException("You moved on, so that photo was not looked at.");
            }

            if (IsChecking(current))
            {
                throw new UserException("Still looking at the last photo.");
            }

            (job, step) = (current, current.StepIndex);
        }

        if (!_photographing.Take(UserId, DateTimeOffset.UtcNow))
        {
            throw new UserException("Too many photos in one minute. Wait a moment and try again.");
        }

        var frame = ReadPicture(dataUrl, PhotoSize);

        if (await WhyNotAsync(Costly.Check) is { } reason)
        {
            throw new UserException(reason);
        }

        lock (_gate)
        {
            if (_job != job || job.Moment != moment || IsChecking(job))
            {
                throw new UserException("You moved on, so that photo was not looked at.");
            }

            _checking = (job, step);
        }

        Show();
        JudgeAsync(job, step, frame).ObserveInBackground();
    }

    /// <summary>Whether a model is looking at a photo of the step that the job is on. Called with the gate held.</summary>
    private bool IsChecking(Job job) => _checking is { } checking && checking.Job == job && job.Phase == Phase.Steps && checking.Step == job.StepIndex;

    private async Task JudgeAsync(Job job, int step, byte[] frame)
    {
        Script.Verdict? verdict = null;

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(1), "checking a step");
            var clock = Stopwatch.StartNew();
            var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [new ImagePart(frame, MimeTypes.ImageJpeg)]));
            using var late = new CancellationTokenSource(LongestCheck);
            verdict = await Emerge.Run<Script.Verdict>(Eye, context, pass =>
            {
                pass.SystemPrompt = Script.Checking;
                pass.Command = Script.CheckQuestion(job.Card!, step);
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.Regions = EyeRegions;
            }, late.Token).AsTask().WaitAsync(LongestCheck);
            Log.Instance.Info(FormattableString.Invariant($"A model checked a step of user {UserId} in {clock.Elapsed.TotalSeconds:0.0} s"));
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A step of user {UserId} was not checked: {e.GetType().Name}");
        }

        var isShown = false;

        lock (_gate)
        {
            if (_checking is { } checking && checking.Job == job && checking.Step == step)
            {
                _checking = null;
            }

            if (_job != job)
            {
                return;
            }

            if (verdict != null)
            {
                var looks = string.Concat((verdict.Looks ?? "").Where(char.IsLetter)).ToLowerInvariant() switch { "right" => Looks.Right, "notyet" => Looks.NotYet, _ => Looks.CantTell };
                // A warning is taken wherever the person has got to meanwhile, and is read with the rest of the job's words
                isShown = job.Judge(step, looks, OneLine(verdict.Says), Safety.Find(verdict.Hazards ?? [], [.. job.Words, verdict.Says]));
            }
        }

        if (verdict == null)
        {
            Tell("That photo couldn't be looked at just now. Try again.");
            Show();
        }
        else if (!isShown)
        {
            Tell("You moved on while the photo was looked at, so that check was dropped.");
            Show();
        }
        else
        {
            Changed(job);
        }
    }

    private void End(string moment)
    {
        lock (_gate)
        {
            if (_job is not { } job || !job.IsFor(moment))
            {
                return;
            }

            Clear();
        }

        Hush();
        Show();
        SaveSoon();
    }

    /// <summary>The job, its photo and what was said about it, as words and as sound, leave this server's memory. Called with the gate held.</summary>
    private void Clear()
    {
        (_job, _photo, _thumb, _stuck, _checking, _line) = (null, null, "", null, null, null);
        // A line that is still being made is not played, and the sound of a model's words goes with the job
        _lines++;
        _jobClips.Clear();
    }

    /// <summary>After every change to the job: the pages show it, it is saved, and the voice says what is new.</summary>
    /// <param name="isQuiet">True for a change that the voice says nothing about, such as a tick.</param>
    private void Changed(Job job, bool isQuiet = false)
    {
        Show();
        SaveSoon();

        if (!isQuiet)
        {
            SayWhereWeAre();
        }
    }
}

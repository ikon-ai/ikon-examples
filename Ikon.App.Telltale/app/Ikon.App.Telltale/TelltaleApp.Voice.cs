/// <summary>What a model fills in to put one finding into words. <see cref="Words.WhyNotSay"/> decides whether it is said.</summary>
public sealed class VoiceForm
{
    [System.ComponentModel.Description("The one calm sentence that is said aloud")]
    public string Say { get; set; } = "";

    [System.ComponentModel.Description("The number of the likeliest cause, from the list in the facts")]
    public int Cause { get; set; } = -1;

    [System.ComponentModel.Description("One button from the list in the facts, by its word, or none")]
    public string Button { get; set; } = "";
}

/// <summary>What a model fills in to answer a question about the plant.</summary>
public sealed class AnswerForm
{
    [System.ComponentModel.Description("True only when the sheet answers the question")]
    public bool Shown { get; set; }

    [System.ComponentModel.Description("The answer: one or two spoken sentences. Empty when shown is false")]
    public string Say { get; set; } = "";

    [System.ComponentModel.Description("The number of the line the answer is mostly about, or 0")]
    public int Line { get; set; }

    [System.ComponentModel.Description("The key of the sensor the answer is mostly about, as the sheet has it in square brackets, or empty")]
    public string Sensor { get; set; } = "";
}

/// <summary>What a model fills in for the handover note.</summary>
public sealed class NoteForm
{
    [System.ComponentModel.Description("The handover note: three or four plain sentences in one paragraph")]
    public string Note { get; set; } = "";
}

/// <summary>
/// The shift lead. Code finds things and makes a plain sentence for each. A model may word the sentence better and pick a likely cause and a button from lists that code keeps,
/// and C# holds its sentence to the finding before anybody hears it: every figure as what it is a figure of, every line and sensor, every word of movement, state or cause, and no order.
/// A sentence that fails is written once more, and after that code's own is said.
/// </summary>
public partial class TelltaleApp
{
    // Claude on Amazon Bedrock, in the EU or else the United States: those routes keep nothing of a call and train on nothing. The same model's route without a region
    // keeps calls for 30 days, so every call names the regions. 'ikon model show' says what a model's routes do: never put one here that trains on what people send
    private const LLMModel Mind = LLMModel.Claude55Haiku;
    private static readonly ModelRegion[] MindRegions = [ModelRegion.Eu, ModelRegion.Us];

    // Its provider keeps no lines and trains on none
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string VoiceId = "en-GB-SoniaNeural";
    private const string Slot = "lead";

    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestNote = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongestLine = TimeSpan.FromSeconds(16);

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached, gave no scores, or the day's checks are used up. What nobody could check is shown to nobody.</summary>
        NotChecked,
    }

    /// <param name="Held">Whether the finding was held when this was said: its line ran at another speed than the one it was found at.</param>
    private sealed record SaidState(string Text, string How, Deed? Suggested, bool Held);

    // What was said about each finding of this shift. Read and written with the gate held
    private readonly Dictionary<int, SaidState> _said = [];

    // What waits to be said: a finding, the shift it is of, and when it was found, for the measurement
    private readonly List<(News News, int Shift, long At)> _toSay = [];
    private readonly SemaphoreSlim _somethingToSay = new(0);

    // The finding that is being said now, or 0
    private int _speaking;

    private (int Said, int Rewritten, int Replaced) _counts;
    private readonly List<double> _delays = [];

    // A browser is silent until its person presses something, so a page hears the shift lead once they pressed Sound
    private readonly ClientReactive<bool> _hears = new(false);

    /// <summary>The pages that play the voice.</summary>
    /// <param name="isAlarm">An alarm is heard on every page that has its sound on. Anything else waits on a page that is asking or being answered, so two voices never talk at once there.</param>
    private int[] Ears(bool isAlarm = true) => [.. app.Clients.Where(c => _hears.ValueFor(c.SessionId) && (isAlarm || !_answering.ContainsKey(c.SessionId))).Select(c => c.SessionId)];

    private void Silence() => Audio.Stop(MediaTargets.Everyone, Slot);

    /// <summary>Something new about a finding is to be said. Call it with the gate held.</summary>
    private void Announce(News news)
    {
        _toSay.Add((news, _shift, Stopwatch.GetTimestamp()));
        _somethingToSay.Release();

        if (news.Stage == Stage.Alarm)
        {
            // An alarm does not wait for the sentence that is being said to end
            _alarm?.TrySetResult();
        }
    }

    // Ends when an alarm comes while a sentence is being said. Read and written with the gate held
    private TaskCompletionSource? _alarm;

    private async Task SayAsync(CancellationToken stop)
    {
        try
        {
            while (true)
            {
                await _somethingToSay.WaitAsync(stop);
                (News News, int Shift, long At) next;

                lock (_gate)
                {
                    if (_toSay.Count == 0)
                    {
                        continue;
                    }

                    // An alarm does not wait behind an early warning
                    var at = _toSay.FindIndex(s => s.News.Stage == Stage.Alarm);
                    next = _toSay[Math.Max(0, at)];
                    _toSay.RemoveAt(Math.Max(0, at));
                }

                try
                {
                    await SayOneAsync(next.News, next.Shift, next.At, stop);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Instance.Warning($"A finding in plant {Tag} was shown and not said: {e.GetType().Name}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The last page left
        }
    }

    /// <summary>Whether what was to be said about a finding is still true: the shift is the same, the finding is open (an alarm is said also after the trip ended it), and it has not gone further since.</summary>
    private bool IsStillNews(News news, int shift) => shift == _shift && _watch != null && (news.Stage == Stage.Alarm || news.Finding.IsOpen) && news.Finding.Stage == news.Stage;

    private async Task SayOneAsync(News news, int shift, long foundAt, CancellationToken stop)
    {
        Brief brief;
        string payer;

        lock (_gate)
        {
            if (!IsStillNews(news, shift))
            {
                return;
            }

            brief = Words.Brief(news.Finding, _watch!.Second, _watch.LineOf(news.Finding.Line));
            payer = _owner;
        }

        var text = brief.Plain;
        var how = "plain";
        var cause = -1;
        Deed? deed = null;
        Task<AudioClip?>? voice = null;
        bool IsNews()
        {
            lock (_gate)
            {
                return IsStillNews(news, shift);
            }
        }

        // An alarm is said in code's own words at once: nothing about it is worth a second's wait
        if (news.Stage != Stage.Alarm)
        {
            string? refused = null;

            for (var attempt = 1; attempt <= 2; attempt++)
            {
                var form = await ThinkAsync<VoiceForm>(payer, Words.Voice, Words.VoiceFor(brief, refused), LongestThought, stop);

                if (form == null)
                {
                    break;
                }

                var say = Ground.Tidy(form.Say);
                refused = Words.WhyNotSay(say, brief);

                if (refused != null)
                {
                    // The sentence is a model's, so the log gets only that it was refused
                    Log.Instance.Debug($"A sentence in plant {Tag} was not said as written, attempt {attempt}");
                    continue;
                }

                if (!IsNews())
                {
                    // It ended or went further while the model wrote: nothing is voiced or checked for a sentence that will not be said
                    return;
                }

                // The voice is made while the sentence is checked, so the check costs no time. When the check fails, the voice is stopped and not waited for
                using var unsaid = CancellationTokenSource.CreateLinkedTokenSource(stop);
                var spoken = VoiceAsync(say, payer, unsaid.Token);

                if (await CheckAsync(payer, say) == Checked.Passed)
                {
                    await spoken;
                    (text, how, cause, deed, voice) = (say, attempt == 1 ? "" : "rewritten", form.Cause, Words.DeedOf(form.Button), spoken);
                }
                else
                {
                    unsaid.Cancel();
                }

                break;
            }
        }

        if (voice == null && !IsNews())
        {
            return;
        }

        // Code's own sentence has only words and figures that code put there, so it needs no check
        voice ??= VoiceAsync(text, payer, stop);
        var clip = await voice;
        Task playing;
        TaskCompletionSource? cutIn;

        lock (_gate)
        {
            if (!IsStillNews(news, shift) || stop.IsCancellationRequested)
            {
                // It ended, or went further, while the sentence was made: what is said next is about how it is now
                return;
            }

            _said[news.Finding.Id] = new SaidState(text, how, deed is { } suggested && brief.Deeds.Contains(suggested) ? deed : null, news.Finding.IsHeld);

            if (cause >= 0 && cause < brief.Causes.Count)
            {
                news.Finding.Cause = cause;
            }

            _counts.Said++;
            _counts.Rewritten += how == "rewritten" ? 1 : 0;
            _counts.Replaced += how == "plain" && news.Stage != Stage.Alarm ? 1 : 0;
            _speaking = news.Finding.Id;
            cutIn = news.Stage == Stage.Alarm ? null : _alarm = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var ears = Ears(news.Stage == Stage.Alarm);

            // From the finding to its sentence being ready, whether or not anybody has the sound on to hear it
            var delay = Stopwatch.GetElapsedTime(foundAt).TotalSeconds;
            _delays.Add(delay);

            if (clip != null && ears.Length > 0)
            {

                if (news.Stage == Stage.Alarm)
                {
                    // An alarm also cuts in on an answer that is being said
                    Audio.Stop(MediaTargets.To(ears), AnswerSlot);
                }

                Log.Instance.Debug(string.Create(CultureInfo.InvariantCulture, $"A {news.Stage} finding in plant {Tag} was first said {delay:0.0} s after it was found ({(how.Length == 0 ? "as written" : how)})"));
                playing = Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace }).Completion;
            }
            else
            {
                // Nobody hears it: it stays lit for as long as it takes to read
                Log.Instance.Debug(string.Create(CultureInfo.InvariantCulture, $"A {news.Stage} finding in plant {Tag} was first shown {delay:0.0} s after it was found ({(how.Length == 0 ? "as written" : how)})"));
                playing = Task.Delay(TimeSpan.FromSeconds(4), stop);
            }

            // An alarm that came while this sentence was made is next, and this one is not said over it
            if (cutIn != null && _toSay.Any(s => s.News.Stage == Stage.Alarm))
            {
                cutIn.TrySetResult();
            }

            playing = cutIn == null ? playing : Task.WhenAny(playing, cutIn.Task);
            Show();
        }

        try
        {
            await playing.WaitAsync(LongestLine, stop);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            // The page stops marking the sentence as being said either way
        }

        if (cutIn is { Task.IsCompleted: true })
        {
            Silence();
        }

        lock (_gate)
        {
            if (_speaking == news.Finding.Id && shift == _shift)
            {
                _speaking = 0;
                Show();
            }
        }
    }

    /// <summary>Asks the model for something, counted towards a person's day.</summary>
    /// <returns>Null when the day is used up, the count could not be saved, or the model gave nothing in time.</returns>
    private async Task<T?> ThinkAsync<T>(string userId, string guide, string about, TimeSpan longest, CancellationToken stop) where T : class
    {
        if (await WhyNotAsync(userId, Costly.Thought) != null)
        {
            return null;
        }

        try
        {
            async Task<T> Think() => await Emerge.Run<T>(Mind, pass =>
            {
                pass.SystemPrompt = guide;
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = longest;
                pass.Regions = MindRegions;
            });

            // The model's own limit does not count the time it takes to connect
            return await Think().WaitAsync(longest, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The model returned no {typeof(T).Name} in plant {Tag}: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>Has a safety model read some texts. All of them pass, or none does.</summary>
    /// <param name="userId">Whose day the check counts towards.</param>
    private async Task<Checked> CheckAsync(string userId, params string[] texts)
    {
        if (await WhyNotAsync(userId, Costly.Check) != null)
        {
            return Checked.NotChecked;
        }

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var isAllowed = true;

                foreach (var text in texts)
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
                    limit.CancelAfter(LongestCheck);
                    var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }], limit.Token).WaitAsync(LongestCheck);
                    var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                    // An answer without scores is no check
                    if (scores.Count == 0)
                    {
                        return Checked.NotChecked;
                    }

                    isAllowed &= Friendly.MayShow(scores);
                }

                return isAllowed ? Checked.Passed : Checked.Refused;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} at a safety check in plant {Tag} failed: {e.GetType().Name}");
            }
        }

        return Checked.NotChecked;
    }

    /// <summary>A sentence as sound. It counts towards the day of whoever pays for it.</summary>
    /// <param name="always">Made also when no page of the plant has its sound on: an answer, which goes to one page.</param>
    /// <returns>Null when there is no voice for it now. The sentence is on the page anyway.</returns>
    private async Task<AudioClip?> VoiceAsync(string words, string payer, CancellationToken stop, bool always = false)
    {
        try
        {
            // While no page plays the sound, no voice is made
            if (!always && Ears().Length == 0 || await WhyNotAsync(payer, Costly.Line) != null)
            {
                return null;
            }

            using var generator = new SpeechGenerator(Voices);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(LongestVoicing);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = VoiceId, Speed = 1.0 }, limit.Token))
            {
                samples.AddRange(chunk.Samples);
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            }

            return new AudioClip(samples.ToArray(), rate, channels);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A sentence in plant {Tag} was only shown and not spoken: {e.GetType().Name}");
            return null;
        }
    }

    private async Task SoundAsync(bool isOn)
    {
        _hears.Value = isOn;

        if (!isOn)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId), Slot);
        }
    }

    /// <summary>The shift lead writes the handover note of a shift that has ended, from its log. Until it holds, the note is the one that code wrote.</summary>
    private async Task WriteNoteAsync(int shift, string digest, Ground.Facts facts)
    {
        string? note = null;

        try
        {
            string? refused = null;

            for (var attempt = 1; attempt <= 2 && note == null; attempt++)
            {
                lock (_gate)
                {
                    // The plant was deleted while its note was written: no model is asked about a plant that is gone
                    if (_watch == null || _owner.Length == 0 || _note?.Shift != shift)
                    {
                        return;
                    }
                }

                var form = await ThinkAsync<NoteForm>(_owner, Handover.Voice, Handover.VoiceFor(digest, refused), LongestNote, app.StoppingToken);

                if (form == null)
                {
                    break;
                }

                var written = Ground.Tidy(form.Note);
                refused = Handover.WhyNot(written, facts);

                // Everybody with the link reads the note, so it passes the safety check first, and what could not be checked is not shown
                if (refused == null && await CheckAsync(_owner, written) == Checked.Passed)
                {
                    note = written;
                }
                else if (refused == null)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            lock (_gate)
            {
                // A later shift may have ended meanwhile, and its note is another
                if (_note is { } current && current.Shift == shift)
                {
                    _note = current with { Text = note ?? current.Text, IsPlain = note == null, IsWriting = false };
                    Show();
                }
            }
        }

        if (note != null)
        {
            await SaveNoteAsync(shift, note);
        }
    }
}

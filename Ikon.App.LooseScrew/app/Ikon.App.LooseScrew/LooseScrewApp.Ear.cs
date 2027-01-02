/// <summary>
/// Hands-free: while the person has turned listening on, their page cuts what its microphone hears into pieces of a few seconds, each between two silences, and sends them here.
/// Every piece is counted in the database before a recognizer gets it, and the commands are read out of the words by rules: no model is asked what was meant.
/// </summary>
public partial class LooseScrewApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them. 'ikon model show' says what a model does
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(10);

    // Every piece costs a write to the database. The noise of a saw can use this allowance up quickly, and then listening stops and the page says so
    private readonly Allowance _hearing = new(most: 12, TimeSpan.FromSeconds(40));

    /// <summary>What the app made of the last piece it heard from this page, for the page to show: what it took it for, and the words.</summary>
    private readonly ClientReactive<string> _heard = new("");
    private long _hearings;

    private void ShowHeard(int client, string what, string words = "")
    {
        if (app.Clients[client] != null)
        {
            _heard.SetFor(client, JsonSerializer.Serialize(new { id = Interlocked.Increment(ref _hearings), what, words }));
        }
    }

    /// <summary>
    /// A piece of sound has come from a page. It is listened to beside the page's other presses and not in their queue, so that "Next" on the screen never waits for a recognizer.
    /// </summary>
    private async Task ListenAsync(int client, string sound, string moment)
    {
        try
        {
            await HearAsync(client, sound, moment);
        }
        catch (UserException refused)
        {
            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, refused.Message);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A piece of sound of user {UserId} was dropped: {e.GetType().Name}");

            if (app.Clients[client] != null)
            {
                ShowHeard(client, "nothing");
                _problem.SetFor(client, "I couldn't hear that. Say it again, or use the buttons.");
            }
        }
    }

    /// <param name="sound">16-bit samples in base64.</param>
    /// <param name="moment">The moment of the job that the page showed when the piece ended.</param>
    private async Task HearAsync(int client, string sound, string moment)
    {
        byte[] bytes;

        try
        {
            // A piece longer than the longest is refused whole
            bytes = sound.Length <= Clip.MostCharacters ? Convert.FromBase64String(sound) : throw new FormatException();
        }
        catch (FormatException)
        {
            ShowHeard(client, "nothing");
            throw new UserException("That was too long to listen to. Say it in a few words.");
        }

        if (Clip.WhyNot(bytes.Length) is { } unheard)
        {
            ShowHeard(client, "nothing");
            throw new UserException(unheard);
        }

        if (!_hearing.Take(UserId, DateTimeOffset.UtcNow))
        {
            ShowHeard(client, "off");
            throw new UserException("It's too noisy here to listen. Hands-free is off: use the buttons, or turn it on again when it's quieter.");
        }

        if (await WhyNotAsync(Costly.Talk) is { } reason)
        {
            ShowHeard(client, "off");
            throw new UserException(reason);
        }

        string text;

        try
        {
            using var recognizer = new SpeechRecognizer(Recognizer);
            text = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = Clip.Samples(bytes), SampleRate = Clip.Rate, ChannelCount = 1, Language = "en" }).WaitAsync(LongestListening)).Text ?? "";
        }
        catch (Exception e)
        {
            // The piece stays counted, so nobody can go on sending sound without a limit while the recognizer fails
            Log.Instance.Warning($"A piece of sound of user {UserId} was not written down: {e.GetType().Name}");
            ShowHeard(client, "nothing");
            throw new UserException("I couldn't hear that. Say it again, or use the buttons.");
        }

        // Noise comes back as a note in brackets, such as "(clattering)"
        var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();
        Log.Instance.Debug(FormattableString.Invariant($"A piece of {Clip.Length(bytes.Length).TotalSeconds:0.0} s from user {UserId} was written down as {words.Count(char.IsWhiteSpace) + (words.Length > 0 ? 1 : 0)} words"));

        if (!words.Any(char.IsLetterOrDigit))
        {
            // A noise and no speech: the page shows that it was heard and taken for nothing
            ShowHeard(client, "nothing");
            return;
        }

        Question? asked;
        int question;

        lock (_gate)
        {
            if (_job is not { } job || job.Moment != moment)
            {
                // Said for a step or a question that is no longer on the page
                ShowHeard(client, "late", words);
                return;
            }

            (asked, question) = (job.Asked, job.Answers.Count);
        }

        if (asked != null)
        {
            // "Stop listening" and "repeat" are for the app, also while a question waits. Everything else is the answer
            var aside = Heard.Aside(words);

            if (aside != Said.Nothing)
            {
                ShowHeard(client, aside.ToString().ToLowerInvariant(), words);

                if (aside == Said.Repeat)
                {
                    Repeat(moment);
                }

                return;
            }

            if (words.Length > Cards.LongestAnswer)
            {
                ShowHeard(client, "nothing", words);
                throw new UserException("That answer was too long to take. Say it in a few words, or tap one.");
            }

            var option = Heard.Option(words, asked.Options);
            ShowHeard(client, "answer", words);
            Answer(question, option >= 0 ? asked.Options[option] : words, moment);
            return;
        }

        var said = Heard.Command(words);
        ShowHeard(client, said.ToString().ToLowerInvariant(), words);

        switch (said)
        {
            case Said.Next:
                Change(job => job.Next(moment));
                break;
            case Said.Back:
                Change(job => job.Back(moment));
                break;
            case Said.Start:
                Change(job => job.Start(moment));
                break;
            case Said.Repeat:
                Repeat(moment);
                break;
        }
    }
}

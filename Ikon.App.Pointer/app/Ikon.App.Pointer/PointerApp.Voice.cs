/// <summary>The voice, and the microphone of the small window. Neither service keeps or trains on what it gets (data/ai/ai_models.json in the platform's repository).</summary>
public partial class PointerApp
{
    public const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;
    private const SpeechGeneratorModel Speaker = SpeechGeneratorModel.GoogleChirp3;
    private const string SmallWindow = "small-window";
    private const string SpeakerVoice = "Aoede";

    private string _language = "en-US";
    private int _spoken;
    private readonly ConcurrentDictionary<int, long> _talkingSince = new();

    // Held as a task, because the person can stop talking before the microphone has started
    private Task<string>? _capture;

    private void ListenToMicrophone()
    {
        // The question field on the page has speech recognition of its own. This is for the button in the small window
        Audio.UseSpeechRecognition(Ears, streamFilter: stream => stream.CorrelationId == SmallWindow);
        Audio.SpeechRecognizedAsync += async heard => await AskAsync(heard.Text, heard.ClientSessionId);
        Audio.AudioInputFrameAsync += async frame => CountTalk(frame);
        Audio.SpeechNotRecognizedAsync += async missed => _problem.SetFor(missed.ClientSessionId, "I didn't hear that. Try again.");
    }

    // The question field on the owner's page has no microphone any more today
    private readonly ClientReactive<bool> _isTalkedOut = new(false);

    // The words of the last press still have to arrive, and they come through the button
    private static readonly TimeSpan LastWords = TimeSpan.FromSeconds(15);

    /// <summary>Counts every microphone here, the one in the question field too, second by second while somebody talks.</summary>
    private void CountTalk(AudioInputFrameEventArgs frame)
    {
        var now = Environment.TickCount64;
        var since = frame.IsFirst ? now : _talkingSince.GetValueOrDefault(frame.ClientSessionId, now);
        var seconds = (int)((now - since) / 1000) + (frame.IsLast ? 1 : 0);

        if (seconds > 0)
        {
            Use(frame.UserId, Costly.Second, seconds);
        }

        if (frame.IsLast)
        {
            _talkingSince.TryRemove(frame.ClientSessionId, out _);

            if (!Has(frame.UserId, Costly.Second))
            {
                TakeMicrophoneAsync(frame.ClientSessionId).ObserveInBackground();
            }
        }
        else
        {
            _talkingSince[frame.ClientSessionId] = since + (seconds * 1000L);
        }
    }

    private async Task TakeMicrophoneAsync(int client)
    {
        await Task.Delay(LastWords, app.StoppingToken);
        _isTalkedOut.SetFor(client, true);
    }

    private MediaTargets Listeners() => MediaTargets.To([.. Crew().Where(id => !_isQuiet.ValueFor(id))]);

    /// <summary>Says something to some of the people here, as long as nothing newer is to be said.</summary>
    private void Speak(string words, IReadOnlyCollection<int> to)
    {
        int[] ears = [.. to.Where(id => !_isQuiet.ValueFor(id))];

        if (words.Length == 0 || ears.Length == 0 || _ownerUser is not { } userId)
        {
            return;
        }

        if (!Has(userId, Costly.Letter))
        {
            SetOwner(_problem, "The voice has reached today's limit. The steps still show on the page.");
            return;
        }

        Use(userId, Costly.Letter, words.Length);
        var (listeners, language, turn) = (MediaTargets.To(ears), _language, Volatile.Read(ref _spoken));

        // The first sentence of a session takes a moment to start, and the messages of the page must not wait for it
        Task.Run(() => SpeakAsync(listeners, words, language, turn)).ObserveInBackground();
    }

    private async Task SpeakAsync(MediaTargets listeners, string words, string language, int turn)
    {
        // Something newer is to be said, or it has been told to be quiet
        if (turn != Volatile.Read(ref _spoken))
        {
            return;
        }

        var spoken = Audio.Speak(listeners, words, new SpeechOptions { Model = Speaker, Voice = SpeakerVoice, Language = language });
        await spoken.Completion;

        if (spoken.Error is { } error)
        {
            // The sentence stands beside the pointer, so the help goes on without the voice
            Log.Instance.Warning($"A sentence in {language} was not spoken in room {app.SessionIdentity.Room}: {error.GetType().Name}");
        }
    }

    private void Hush()
    {
        Interlocked.Increment(ref _spoken);
        Audio.Stop(Listeners());
    }

    private void SetQuiet(bool isQuiet)
    {
        _isQuiet.Value = isQuiet;

        if (isQuiet)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId));
        }
    }

    private async Task StartTalkingAsync(int client)
    {
        Hush();
        await StopTalkingAsync(client);

        if (_ownerUser is not { } userId || !Has(userId, Costly.Second))
        {
            throw new UserException("The microphone has reached today's limit. You can type your question.");
        }

        var capture = ClientFunctions.StartAudioCaptureAsync(new ClientAudioCaptureOptions { CorrelationId = SmallWindow }, client);
        _capture = capture;
        await capture;
    }

    private async Task StopTalkingAsync(int client)
    {
        if (Interlocked.Exchange(ref _capture, null) is { } capture)
        {
            await ClientFunctions.StopCaptureAsync(await capture, client);
        }
    }
}

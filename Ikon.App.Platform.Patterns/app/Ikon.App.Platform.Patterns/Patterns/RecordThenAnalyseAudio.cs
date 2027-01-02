namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: record-then-analyse-audio — see docs/patterns/record-then-analyse-audio.md.
// The demo wires the microphone handlers once, so a take recorded in a running app gets its caption
// and feedback card; the gallery's mocks answer the speech recognition and the model.
internal sealed class RecordThenAnalyseAudio : IPatternDemo
{
    public string Slug => "record-then-analyse-audio";
    public string Title => "Record, then analyse";
    public string Category => "Voice & audio";

    private readonly IAppBase app;

    private Audio Audio { get; }

    public RecordThenAnalyseAudio(IAppBase app)
    {
        this.app = app;
        Audio = new Audio(app);
        WireRecording();
    }

    public void RenderDemo(IView view) => Render((UIView)view);

    #region example:pattern-record-then-analyse-audio
    // Audio is the app class's instance property (Audio Audio { get; } = new(app) there), not a static class
    private sealed record Take(string Id, string Transcript, string Feedback);

    // One take runs from opening the microphone to closing it. The samples are collected per stream.
    private readonly ConcurrentDictionary<(int Client, string Stream), List<float>> _recording = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), (int SampleRate, int ChannelCount)> _formats = new();

    private readonly ClientReactiveList<Take> _takes = new();
    private readonly ClientReactive<bool> _analysing = new(false);

    // Five minutes of 48 kHz float samples is about 58 MB of memory per take
    private static readonly TimeSpan MaxTake = TimeSpan.FromMinutes(5);

    /// <summary>Call once from Main.</summary>
    private void WireRecording()
    {
        // The begin event carries the format; frames carry only samples
        Audio.AudioInputStreamBeginAsync += async args => _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        Audio.AudioInputFrameAsync += async args =>
        {
            var stream = (args.ClientSessionId, args.StreamId);

            if (args.IsFirst)
            {
                _recording[stream] = [];
            }

            if (!_recording.TryGetValue(stream, out var samples) || !_formats.TryGetValue(stream, out var format))
            {
                return;
            }

            if (samples.Count < MaxTake.TotalSeconds * format.SampleRate * format.ChannelCount)
            {
                samples.AddRange(args.Samples);
            }

            if (args.IsLast && _recording.TryRemove(stream, out var take))
            {
                // Analysis takes seconds, and the frame handler has to return at once
                var clientSessionId = args.ClientSessionId;
                Task.Run(() => AnalyseAsync(clientSessionId, [.. take], format.SampleRate, format.ChannelCount)).ObserveInBackground();
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            var stream = (args.ClientSessionId, args.StreamId);
            var hasFormat = _formats.TryRemove(stream, out var format);

            // A page that closes mid-take never sends IsLast, so the take is analysed as far as it got
            if (_recording.TryRemove(stream, out var take) && hasFormat && take.Count > 0)
            {
                var clientSessionId = args.ClientSessionId;
                Task.Run(() => AnalyseAsync(clientSessionId, [.. take], format.SampleRate, format.ChannelCount)).ObserveInBackground();
            }
        };
    }

    private async Task AnalyseAsync(int clientSessionId, float[] samples, int sampleRate, int channelCount)
    {
        _analysing.SetFor(clientSessionId, true);

        try
        {
            // The take is kept, so a person can listen to it again and a later analysis can reread it
            var id = Guid.NewGuid().ToString("N");
            using var wav = new WavFile(sampleRate, channelCount, WavFile.SampleFormat.Float);
            wav.AddSamples(samples);
            await app.Files.Private.WriteBytesAsync($"takes/{id}.wav", wav.AsArray(), "audio/wav");

            var transcript = await SpeechRecognizer.RecognizeAsync(samples, sampleRate, channelCount: channelCount);

            // A take with no speech can come back as stray punctuation ("."), not only as ""
            if (!transcript.Any(char.IsLetterOrDigit))
            {
                _takes.AddFor(clientSessionId, new Take(id, "", "No speech in that take"));
                return;
            }

            // Duration and speaking rate are computed here, and the model gets them along with the words
            var seconds = samples.Length / (double)(sampleRate * channelCount);
            var wordsPerMinute = transcript.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length / seconds * 60;

            var feedback = await Emerge.Run<string>(LLMModel.Claude55Sonnet, pass =>
            {
                pass.SystemPrompt = "You coach people on how they speak. Answer in two short sentences: one thing that worked, one thing to change.";
                pass.Command = $"Take of {seconds:F0} s at {wordsPerMinute:F0} words a minute. Transcript:\n{transcript}";
            });

            _takes.AddFor(clientSessionId, new Take(id, transcript, feedback));
        }
        catch (Exception ex)
        {
            Log.Instance.Warning($"Analysis of a take for client {clientSessionId} failed, the user can record again: {ex.Message}");
            _takes.AddFor(clientSessionId, new Take(Guid.NewGuid().ToString("N"), "", "Couldn't analyse that take. Try again."));
        }
        finally
        {
            _analysing.SetFor(clientSessionId, false);
        }
    }

    private void Render(UIView view)
    {
        view.Column(["gap-4 max-w-xl"], content: col =>
        {
            // The processing a call needs would change the sound being analysed, so it is all off.
            // Turn echo cancellation back on if the app plays sound out loud while recording.
            col.MicToggleButton(text: "Record", audioOptions: new ClientAudioCaptureOptions
            {
                AutoGainControl = false,
                NoiseSuppression = false,
                EchoCancellation = false,
            });

            if (_analysing.Value)
            {
                col.Text([Text.Caption], "Listening to your take");
            }

            foreach (var take in _takes)
            {
                col.Column([Card.Default, "gap-1 p-4"], key: take.Id, content: card =>
                {
                    card.Text([Text.Body], take.Feedback);
                    card.Text([Text.Caption], take.Transcript);
                });
            }
        });
    }
    #endregion
}

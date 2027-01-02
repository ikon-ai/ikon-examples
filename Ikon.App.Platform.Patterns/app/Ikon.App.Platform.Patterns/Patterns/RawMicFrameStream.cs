namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: raw-mic-frame-stream — see docs/patterns/raw-mic-frame-stream.md.
// The example region below is the canonical body the doc extracts.
internal sealed class RawMicFrameStream : IPatternDemo
{
    public string Slug => "raw-mic-frame-stream";
    public string Title => "Raw microphone frames";
    public string Category => "Voice & audio";
    public void RenderDemo(IView view) => Render(view);

    private Audio Audio => throw new NotImplementedException();

    #region example:pattern-raw-mic-frame-stream
    private readonly ClientReactive<double> _level = new(0);
    private readonly ClientReactive<int> _sampleRate = new(0);
    private readonly ConcurrentDictionary<(int Client, string Stream), long> _meterUpdatedAt = new();

    /// <summary>
    /// The frame events are the layer BELOW speech recognition: decoded float PCM, live. Reach for
    /// them for a level meter, a custom recognizer or a recording — not for transcription, which
    /// UseSpeechRecognition already does.
    ///
    /// Wire these once at setup, not per client.
    /// </summary>
    private void WireCapture()
    {
        // The BEGIN event carries the format. Samples in the frame event are at THIS rate -- the
        // server's decoder rate, whatever the client captured at -- and in the client's ChannelCount.
        // AsyncEventHandler<T> takes ONE argument. The (sender, args) shape from ordinary .NET
        // events is CS1593 here.
        Audio.AudioInputStreamBeginAsync += async args =>
        {
            _sampleRate.SetFor(args.ClientSessionId, args.SampleRate);
        };

        Audio.AudioInputFrameAsync += async args =>
        {
            var stream = (args.ClientSessionId, args.StreamId);

            // IsFirst/IsLast bracket ONE captured segment -- one push-to-talk press -- rather than
            // the whole session, so per-utterance state resets on IsFirst, not on stream begin.
            if (args.IsFirst)
            {
                _level.SetFor(args.ClientSessionId, 0);
            }

            // Every reactive write is a UI diff sent to the client, and frames arrive tens of times a
            // second. A meter needs about ten updates a second; visuals that need every frame go over
            // an unreliable .tp message to a custom canvas instead (realtime-game-loop).
            var now = Environment.TickCount64;

            if (!args.IsLast && now - _meterUpdatedAt.GetValueOrDefault(stream) < 100)
            {
                return;
            }

            _meterUpdatedAt[stream] = now;

            var sum = 0.0;

            foreach (var sample in args.Samples)
            {
                sum += sample * sample;
            }

            // A handler runs in the sending client's scope, so a bare .Value would write to that
            // client too; SetFor names the target explicitly.
            _level.SetFor(args.ClientSessionId, Math.Sqrt(sum / Math.Max(args.Samples.Length, 1)));
        };

        // CorrelationId is set by the CaptureButton or by ClientFunctions.StartAudioCaptureAsync
        // (a fresh id when none is given); it is null only for a capture the client started itself.
        Audio.AudioInputStreamEndAsync += async args =>
        {
            Log.Instance.Debug($"Stream ended for {args.ClientSessionId} ({args.CorrelationId ?? "ad-hoc"})");
            _meterUpdatedAt.TryRemove((args.ClientSessionId, args.StreamId), out _);
        };
    }

    private void Render(IView view)
    {
        view.Column(["gap-2"], content: col =>
        {
            col.Progress(value: _level.Value * 100, max: 100);
            col.Text(["text-muted-foreground text-xs"], text: $"{_sampleRate.Value} Hz");
        });
    }
    #endregion
}

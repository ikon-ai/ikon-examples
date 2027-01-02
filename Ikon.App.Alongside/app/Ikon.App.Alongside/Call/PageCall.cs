/// <summary>
/// A phone call whose other end is a browser page: its microphone is what the caller says, and its speaker is what they hear.
/// Ikon.Voice holds a conversation over it exactly as over a real phone line.
/// </summary>
public sealed class PageCall(Audio audio, int clientSessionId) : IVoiceCall
{
    // Speech is made faster than it plays. The whole answer may wait here, because Ikon.Voice hands over one sentence at a time
    private static readonly TimeSpan MostAhead = TimeSpan.FromSeconds(60);

    private readonly Channel<(float[] Samples, int Rate, int Channels)> _heard = Channel.CreateBounded<(float[], int, int)>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly TaskCompletionSource _microphone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _ended = new();
    private readonly SemaphoreSlim _speaking = new(1, 1);
    private LiveAudioPlayback? _speaker;
    private int _speakerRate;
    private DateTime _playsUntil;

    public string CallId { get; } = $"page-{Guid.NewGuid():N}"[..13];
    public string From => "the support page";
    public string To => "Morello support";
    public bool IsConnected => !_ended.IsCancellationRequested;
    public CancellationToken Ended => _ended.Token;

    /// <summary>Completes when the first sound comes from the microphone. Never completes for a person who only types.</summary>
    public Task Microphone => _microphone.Task;

    public void Hear(float[] samples, int rate, int channels)
    {
        _microphone.TrySetResult();
        _heard.Writer.TryWrite((samples, rate, channels));
    }

    public async IAsyncEnumerable<float[]> ListenAsync(int sampleRate = 16000, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var both = CancellationTokenSource.CreateLinkedTokenSource(ct, _ended.Token);

        while (await WaitAsync(both.Token))
        {
            while (_heard.Reader.TryRead(out var heard))
            {
                yield return Resample(heard.Samples, heard.Rate, sampleRate, heard.Channels);
            }
        }

        ct.ThrowIfCancellationRequested();
    }

    public async Task SpeakAsync(IAsyncEnumerable<AudioChunk> speech, CancellationToken ct = default)
    {
        await _speaking.WaitAsync(ct);

        try
        {
            await foreach (var chunk in speech.WithCancellation(ct))
            {
                if (!IsConnected)
                {
                    return;
                }

                if (chunk.Samples.Length == 0)
                {
                    continue;
                }

                if (_speaker == null)
                {
                    _speakerRate = chunk.SampleRate;
                    _speaker = audio.PlayLive(MediaTargets.To(clientSessionId), _speakerRate, options: new PlayOptions { Slot = "call" }, maxBufferAhead: MostAhead);
                }

                var samples = Resample(chunk.Samples, chunk.SampleRate, _speakerRate, chunk.ChannelCount);
                var now = DateTime.UtcNow;
                _playsUntil = (_playsUntil > now ? _playsUntil : now) + TimeSpan.FromSeconds((double)samples.Length / _speakerRate);
                await _speaker.WriteAsync(samples, ct);
            }
        }
        finally
        {
            _speaking.Release();
        }
    }

    public Task InterruptAsync(CancellationToken ct = default)
    {
        _speaker?.Clear();
        _playsUntil = DateTime.UtcNow;
        return Task.CompletedTask;
    }

    public async Task WaitForPlaybackAsync(CancellationToken ct = default)
    {
        if (_playsUntil - DateTime.UtcNow is { Ticks: > 0 } left)
        {
            await Task.Delay(left, ct);
        }
    }

    public async Task HangUpAsync(CancellationToken ct = default)
    {
        if (!IsConnected)
        {
            return;
        }

        try
        {
            await WaitForPlaybackAsync(ct);
        }
        finally
        {
            End();
        }
    }

    /// <summary>Ends the call now, in the middle of a word if need be.</summary>
    public void End()
    {
        if (!IsConnected)
        {
            return;
        }

        _ended.Cancel();
        _speaker?.Clear();
        _speaker?.Complete();
    }

    public ValueTask DisposeAsync()
    {
        End();
        return ValueTask.CompletedTask;
    }

    private async Task<bool> WaitAsync(CancellationToken ct)
    {
        try
        {
            return await _heard.Reader.WaitToReadAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // The call ended, or the listener stopped. ListenAsync tells which
            return false;
        }
    }

    private static float[] Resample(float[] samples, int from, int to, int channels)
    {
        if (from == to && channels == 1)
        {
            return samples;
        }

        var result = new float[AudioResampler.CalculateResampledFrameCount(samples.Length / channels, from, to)];
        AudioResampler.Resample(samples, result, from, to, channels, 1);
        return result;
    }
}

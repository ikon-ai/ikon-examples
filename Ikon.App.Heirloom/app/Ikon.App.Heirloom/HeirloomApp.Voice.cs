/// <summary>
/// The interviewer's voice. One of the interviewer's own lines is made into sound once and kept as a file, so it comes at once the next time and costs nothing.
/// A question that a model or a reader wrote is made into sound after its check, said once, and kept nowhere.
/// </summary>
public partial class HeirloomApp
{
    // Its provider keeps no lines and trains on none. Questions that a model wrote from what the teller said go there too
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;

    // A little slower than the voice's own pace, for a listener who is in no hurry
    private const double Pace = 0.92;
    private const string Slot = "interviewer";
    private const int MostClips = 80;
    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(9);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();
    private readonly ClientReactive<bool> _isMuted = new(false);

    // The line that is being spoken. Read and written with the gate held
    private CancellationTokenSource? _speech;

    /// <summary>The pages that play the voice: the teller's own pages with the sound on. A page that reads a shared book hears nothing.</summary>
    private int[] Ears() => [.. app.Clients.Where(c => c.Parameters.Book is not { Length: > 0 } && !_isMuted.ValueFor(c.SessionId)).Select(c => c.SessionId)];

    /// <summary>Stops whatever the interviewer is saying. Call it with the gate held.</summary>
    private void Hush()
    {
        _speech?.Cancel();
        _speech = null;
        Audio.Stop(MediaTargets.Everyone, Slot);
    }

    /// <summary>Says lines one after another, unless the teller starts to talk or another line takes over.</summary>
    /// <param name="lines">Each line with whether it is one of the interviewer's own, which is kept as a file. Any other counts towards the teller's day.</param>
    private async Task SayAsync(string userId, params (string Words, bool IsOwn)[] lines)
    {
        var speech = new CancellationTokenSource();
        Tongue tongue;

        lock (_gate)
        {
            tongue = _tongue;
            Hush();

            // Nobody talks over an open microphone
            if (_listening > 0)
            {
                speech.Dispose();
                return;
            }

            _speech = speech;
            Show(d => d with { IsSpeaking = true });
        }

        try
        {
            foreach (var (words, isOwn) in lines)
            {
                var clip = await (isOwn ? ClipAsync(words, tongue) : VoiceAsync(userId, words, tongue, speech.Token)).WaitAsync(LongestVoicing, speech.Token);
                var ears = Ears();

                if (clip != null && ears.Length > 0)
                {
                    await Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace }).Completion.WaitAsync(speech.Token);
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException)
        {
            // The teller began to talk, another line took over, or the voice did not come. The question is on the page
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A line was only shown and not spoken for user {userId}: {e.GetType().Name}");
        }
        finally
        {
            lock (_gate)
            {
                if (_speech == speech)
                {
                    _speech = null;
                    Show(d => d with { IsSpeaking = false });
                }
            }

            speech.Dispose();
        }
    }

    /// <summary>One of the interviewer's own lines as sound: from memory, from its file, or made now and kept.</summary>
    private Task<AudioClip?> ClipAsync(string words, Tongue tongue)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {Tongues.Voice(tongue)} {Pace.ToString(CultureInfo.InvariantCulture)} {words}")))[..32];

        if (_clips.Count > MostClips)
        {
            foreach (var old in _clips.Keys.Take(MostClips / 4))
            {
                _clips.TryRemove(old, out _);
            }
        }

        return _clips.GetOrAdd(name, _ => MakeClipAsync(name, words, tongue));
    }

    private async Task<AudioClip?> MakeClipAsync(string name, string words, Tongue tongue)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            var clip = await SpeakAsync(words, tongue, app.StoppingToken);
            KeepClipAsync(file, clip).ObserveInBackground();
            return clip;
        }
        catch (Exception e)
        {
            _clips.TryRemove(name, out _);
            Log.Instance.Warning($"One of the interviewer's own lines was only shown and not spoken: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>A question that a model or a reader wrote, as sound. It counts towards the teller's day.</summary>
    /// <returns>Null when there is no voice for it now. The question is on the page anyway.</returns>
    private async Task<AudioClip?> VoiceAsync(string userId, string words, Tongue tongue, CancellationToken stop)
    {
        try
        {
            return await WhyNotAsync(userId, Costly.Line) != null ? null : await SpeakAsync(words, tongue, stop);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A question was only shown and not spoken for user {userId}: {e.GetType().Name}");
            return null;
        }
    }

    private static async Task<AudioClip> SpeakAsync(string words, Tongue tongue, CancellationToken stop)
    {
        using var generator = new SpeechGenerator(Voices);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(LongestVoicing);
        var samples = new List<float>();
        var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

        await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = Tongues.Voice(tongue), Speed = Pace }, limit.Token))
        {
            samples.AddRange(chunk.Samples);
            (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
        }

        return new AudioClip(samples.ToArray(), rate, channels);
    }

    private async Task KeepClipAsync(string file, AudioClip clip)
    {
        try
        {
            await app.Files.Private.WriteBytesAsync(file, Wav(clip), "audio/wav");
        }
        catch (Exception e)
        {
            // The line has been said, and it is made again the next time an instance needs it
            Log.Instance.Warning($"One of the interviewer's own lines could not be kept as a file: {e.GetType().Name}");
        }
    }

    /// <summary>A sound file with 16 bits a sample.</summary>
    private static byte[] Wav(AudioClip clip)
    {
        var samples = clip.Samples.Span;
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        writer.Write("RIFF"u8);
        writer.Write(36 + samples.Length * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)clip.ChannelCount);
        writer.Write(clip.SampleRate);
        writer.Write(clip.SampleRate * clip.ChannelCount * 2);
        writer.Write((short)(clip.ChannelCount * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples.Length * 2);

        foreach (var sample in samples)
        {
            writer.Write((short)(Math.Clamp(sample, -1, 1) * short.MaxValue));
        }

        return memory.ToArray();
    }

    private async Task MuteAsync(bool isMuted)
    {
        _isMuted.Value = isMuted;

        if (isMuted)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId), Slot);
        }
    }
}

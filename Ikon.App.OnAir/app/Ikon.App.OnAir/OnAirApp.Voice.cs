/// <summary>
/// The two voices. A line that needs no model (the sample programme and the hosts' ready lines) is spoken once and kept as a file, so it comes at once the next time and costs nothing.
/// A line that a model wrote is made into sound while it is checked, said once, and kept nowhere.
/// </summary>
public partial class OnAirApp
{
    // Its provider keeps no lines and trains on none. Lines that a model wrote from a person's document go there too
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string Slot = "air";

    // What the ready lines are counted under in onair_used. It is nobody's user id
    private const string ReadyLines = "(ready lines)";

    // Lines kept in memory. The others are read from the files again
    private const int MostClips = 80;
    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();

    // Measures the voice, so that the levels on each page move with what that page plays
    private readonly VisemeAnalyzer _levels = new();

    // A browser is silent until its person presses something, so a page hears the programme once they pressed Listen
    private readonly ClientReactive<bool> _isListeningIn = new(false);

    /// <summary>The pages that play the voices.</summary>
    private int[] Ears() => [.. app.Clients.Where(c => _isListeningIn.ValueFor(c.SessionId)).Select(c => c.SessionId)];

    private void Hush() => Audio.Stop(MediaTargets.Everyone, Slot);

    /// <summary>A line that needs no model, as sound: from memory, from its file, or made now and kept.</summary>
    private Task<AudioClip?> ClipAsync(Presenter who, string words)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {who.VoiceId} {who.Pace.ToString(CultureInfo.InvariantCulture)} {words}")))[..32];

        if (_clips.Count > MostClips)
        {
            foreach (var old in _clips.Keys.Take(MostClips / 4))
            {
                _clips.TryRemove(old, out _);
            }
        }

        return _clips.GetOrAdd(name, _ => MakeClipAsync(name, who, words));
    }

    /// <summary>Has the lines ready that a host says the moment somebody breaks in, so the first break-in does not wait for a voice.</summary>
    private void WarmReadyLines()
    {
        foreach (var host in Hosts.All)
        {
            for (var i = 0; i < 3; i++)
            {
                ClipAsync(host, Plain.Bridge(i)).ObserveInBackground();
            }

            ClipAsync(host, Plain.BackToIt).ObserveInBackground();
        }
    }

    private async Task<AudioClip?> MakeClipAsync(string name, Presenter who, string words)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            // Each of these lines is made once and kept as a file. Should the files fail to be kept, every studio would make them again,
            // so they are counted for the whole app and day, and past the limit a ready line is only shown
            if (await WhyNotAsync(ReadyLines, Costly.Clip) != null)
            {
                _clips.TryRemove(name, out _);
                return null;
            }

            var clip = await SpeakAsync(who, words, app.StoppingToken);
            KeepClipAsync(file, clip).ObserveInBackground();
            return clip;
        }
        catch (Exception e)
        {
            _clips.TryRemove(name, out _);
            Log.Instance.Warning($"A ready line was only shown and not spoken by {who.Key}: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>A line that a model wrote, as sound. It counts towards the day of whoever pays for it.</summary>
    /// <returns>Null when there is no voice for it now. The line is on the page anyway.</returns>
    private async Task<AudioClip?> VoiceAsync(Presenter who, string words, string payer, CancellationToken stop)
    {
        try
        {
            // While no page plays the sound, no voice is made
            if (Ears().Length == 0 || await WhyNotAsync(payer, Costly.Line) != null)
            {
                return null;
            }

            Interlocked.Add(ref _voicedLetters, words.Length);
            return await SpeakAsync(who, words, stop);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A turn of {who.Key} in studio {Tag} was only shown and not spoken: {e.GetType().Name}");
            return null;
        }
    }

    // How many letters have been voiced for money since the programme was put on, for the line that the log gets when it ends
    private long _voicedLetters;

    private static async Task<AudioClip> SpeakAsync(Presenter who, string words, CancellationToken stop)
    {
        using var generator = new SpeechGenerator(Voices);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(LongestVoicing);
        var samples = new List<float>();
        var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

        await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = who.VoiceId, Speed = who.Pace }, limit.Token))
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
            Log.Instance.Warning($"A ready line could not be kept as {file}: {e.GetType().Name}");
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

    private async Task ListenInAsync(bool isOn)
    {
        _isListeningIn.Value = isOn;

        if (!isOn)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId), Slot);
        }
    }
}

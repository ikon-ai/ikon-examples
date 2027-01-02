/// <summary>The voices of the judge, the lawyers and the puppets. One of the court's own lines is spoken once and kept, so it comes at once the next time and costs nothing. A line that an AI wrote is spoken as it arrives and kept nowhere.</summary>
public partial class SmallClaimsApp
{
    // Its provider keeps no lines and trains on none. Lines that an AI wrote from what people said go there too
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string Slot = "court";

    // Lines kept in memory. The others are read from the files again
    private const int MostClips = 200;
    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(8);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();

    // The picture moves the speaker's mouth by it
    private readonly VisemeAnalyzer _lips = new();

    // The line that is being spoken. An objection cuts it short
    private CancellationTokenSource? _speech;

    /// <summary>The pages that play the voices now, by Cast.Ears.</summary>
    private int[] Ears()
    {
        var connected = app.Clients.ConnectedIds.ToHashSet();
        return [.. Cast.Ears([.. app.Clients.Where(c => connected.Contains(c.SessionId)).Select(c => (c.SessionId, IsStage(c.Parameters), _hasSound.ValueFor(c.SessionId)))])];
    }

    private static TimeSpan ReadingTime(string words) => TimeSpan.FromSeconds(1.2 + words.Length * 0.055);

    private CancellationTokenSource BeginSpeech(TimeSpan longest, CancellationToken stop)
    {
        var speech = CancellationTokenSource.CreateLinkedTokenSource(stop);
        speech.CancelAfter(longest);

        lock (_gate)
        {
            _speech = speech;
        }

        return speech;
    }

    private void EndSpeech(CancellationTokenSource speech)
    {
        lock (_gate)
        {
            if (_speech == speech)
            {
                _speech = null;
            }
        }

        speech.Dispose();
        Show(s => s with { IsSpeaking = false });
    }

    /// <summary>Cuts short whoever is speaking. Call it with the gate held.</summary>
    private void Interrupt() => _speech?.Cancel();

    private void Hush() => Audio.Stop(MediaTargets.Everyone, Slot);

    /// <summary>Says one of the court's own lines, and returns when it has been said, cut short or has run out of time.</summary>
    /// <param name="isAside">Said while the court waits for somebody, so it leaves the stage as soon as it is over, and a failure of it ends nothing.</param>
    private async Task SpeakReadyAsync(Character who, string words, TimeSpan longest, CancellationToken stop, bool isAside = false)
    {
        Show(s => s with { Speaker = who.Key, Words = words, IsSpeaking = true });
        var speech = BeginSpeech(longest, stop);

        try
        {
            var ears = Ears();

            var clock = Stopwatch.StartNew();

            if (ears.Length > 0 && await ClipAsync(who.Voice, words).WaitAsync(speech.Token) is { } clip)
            {
                await Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace, Analyzers = [_lips] }).Completion.WaitAsync(speech.Token);
            }

            // Without a voice, or when nobody could hear it, there has to be time to read the words
            if (ReadingTime(words) - clock.Elapsed is { } left && left > TimeSpan.Zero && clock.Elapsed < TimeSpan.FromSeconds(1))
            {
                await Task.Delay(left, speech.Token);
            }
        }
        catch (OperationCanceledException)
        {
            Hush();

            if (!isAside)
            {
                stop.ThrowIfCancellationRequested();
            }
        }
        catch (Exception e) when (isAside)
        {
            Log.Instance.Warning($"An aside of {who.Key} in {Place} was not said: {e.GetType().Name}");
        }
        finally
        {
            EndSpeech(speech);

            // Whatever a side has said meanwhile stays on the stage
            if (isAside)
            {
                Show(s => s.Speaker == who.Key && s.Words == words ? s with { Speaker = "", Words = "" } : s);
            }
        }
    }

    /// <summary>Says a line that an AI wrote. The voice is made while the line is checked, and nobody hears or reads it before the check has passed.</summary>
    /// <param name="checking">Whether the words may be said.</param>
    /// <param name="onHeard">Runs when the words may be shown: with the first sound, or without one when there is no voice.</param>
    /// <returns>False when the line may not be said, so that another has to be.</returns>
    private async Task<bool> SpeakWrittenAsync(Character who, string words, Task<bool> checking, Action onHeard, CancellationToken stop)
    {
        var speech = BeginSpeech(Remaining(), stop);
        LiveAudioPlayback? voice = null;
        var isShown = false;

        async Task<bool> ShowAsync()
        {
            if (!isShown)
            {
                if (!await checking.WaitAsync(speech.Token))
                {
                    return false;
                }

                isShown = true;
                onHeard();
                Show(s => s with { Speaker = who.Key, Words = words, IsSpeaking = true });
            }

            return true;
        }

        try
        {
            var ears = Ears();

            if (ears.Length > 0)
            {
                try
                {
                    using var speaker = new SpeechGenerator(Voices);

                    await foreach (var chunk in speaker.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = who.Voice.Id, Speed = who.Voice.Pace / who.Voice.Pitch }, speech.Token))
                    {
                        if (!await ShowAsync())
                        {
                            return false;
                        }

                        // A voice that is played faster than it was made is higher
                        voice ??= Audio.PlayLive(MediaTargets.To(ears), (int)(chunk.SampleRate * who.Voice.Pitch), chunk.ChannelCount, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace, Analyzers = [_lips] }, maxBufferAhead: TimeSpan.FromSeconds(30));

                        if (!await voice.WriteAsync(chunk.Samples))
                        {
                            break;
                        }
                    }
                }
                catch (Exception e) when (e is not (OperationCanceledException or Guard.NotCheckedException))
                {
                    // The words can be read all the same
                    Log.Instance.Warning($"The voice of {who.Key} failed in {Place}: {e.GetType().Name}");
                }
            }

            if (!await ShowAsync())
            {
                return false;
            }

            var clock = Stopwatch.StartNew();
            voice?.Complete();

            if (voice != null)
            {
                await voice.Completion.WaitAsync(speech.Token);
            }

            if (voice == null || clock.Elapsed < TimeSpan.FromSeconds(0.3))
            {
                await Task.Delay(ReadingTime(words), speech.Token);
            }

            return true;
        }
        catch (Guard.NotCheckedException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            Hush();
            stop.ThrowIfCancellationRequested();

            // Cut short by an objection or by the clock. A line that nobody has heard yet is left unsaid
            return isShown;
        }
        finally
        {
            EndSpeech(speech);
        }
    }

    private Task<AudioClip?> ClipAsync(Voice voice, string words)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {voice} {words}")))[..32];

        if (_clips.Count > MostClips)
        {
            foreach (var old in _clips.Keys.Take(MostClips / 4))
            {
                _clips.TryRemove(old, out _);
            }
        }

        return _clips.GetOrAdd(name, _ => MakeClipAsync(name, voice, words));
    }

    /// <returns>The line as sound, or null when there is no voice for it now. It is on the screen anyway.</returns>
    private async Task<AudioClip?> MakeClipAsync(string name, Voice voice, string words)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            using var generator = new SpeechGenerator(Voices);
            using var limit = new CancellationTokenSource(LongestVoicing);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = voice.Id, Speed = voice.Pace / voice.Pitch }, limit.Token))
            {
                samples.AddRange(chunk.Samples);
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            }

            var clip = new AudioClip(samples.ToArray(), (int)(rate * voice.Pitch), channels);
            KeepClipAsync(file, clip).ObserveInBackground();
            return clip;
        }
        catch (Exception e)
        {
            _clips.TryRemove(name, out _);
            Log.Instance.Warning($"A line of the court was only shown and not spoken by {voice.Id}: {e.GetType().Name}");
            return null;
        }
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
            Log.Instance.Warning($"A line of the court could not be kept as {file}: {e.GetType().Name}");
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

    private void ToggleSound()
    {
        _hasSound.Value = !_hasSound.Value;

        if (!_hasSound.Value)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId), Slot);
        }
    }
}

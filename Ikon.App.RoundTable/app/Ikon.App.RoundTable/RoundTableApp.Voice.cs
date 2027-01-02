/// <summary>
/// The five voices. One of the table's own lines is spoken once and kept as a file, so it comes at once the next time and costs nothing.
/// A line that a model wrote is made into sound while it is checked, said once, and kept nowhere.
/// </summary>
public partial class RoundTableApp
{
    // Its provider keeps no lines and trains on none. Lines that a model wrote from what the person said go there too
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string Slot = "table";

    // Lines kept in memory. The others are read from the files again
    private const int MostClips = 120;
    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(9);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();

    // Measures the voice, so that the picture can move the speaker with it
    private readonly VisemeAnalyzer _lips = new();

    private readonly ClientReactive<bool> _isMuted = new(false);

    // The line that is being spoken. The person cuts it short by cutting in
    private CancellationTokenSource? _speech;

    /// <summary>The pages that play the voices: everybody who is at the table and has the sound on.</summary>
    private int[] Ears() => [.. app.Clients.Where(c => c.Parameters.Memo is not { Length: > 0 } && !_isMuted.ValueFor(c.SessionId)).Select(c => c.SessionId)];

    private static TimeSpan ReadingTime(string words) => TimeSpan.FromSeconds(Math.Clamp(1.2 + words.Length * 0.055, 1.5, 14));

    /// <summary>Cuts short whoever is speaking. Call it with the gate held.</summary>
    private void Interrupt()
    {
        if (_speech is { } speech)
        {
            // The sound stops here and not when the cancelled line notices: by then the next line may already be playing
            speech.Cancel();
            Hush();
        }
    }

    private void Hush() => Audio.Stop(MediaTargets.Everyone, Slot);

    /// <summary>Plays a line that the pages already show, and returns when it has been said.</summary>
    /// <returns>False when the person cut it short.</returns>
    private async Task<bool> SayAsync(int number, Task<AudioClip?> voice, string words, CancellationToken stop)
    {
        var speech = CancellationTokenSource.CreateLinkedTokenSource(stop);

        lock (_gate)
        {
            // The person may have cut in between the moment the line went on the page and now
            if (_number != number || !_table.Value.IsSpeaking)
            {
                speech.Dispose();
                return false;
            }

            _speech = speech;
        }

        try
        {
            var ears = Ears();
            var clock = Stopwatch.StartNew();

            if (ears.Length > 0 && await voice.WaitAsync(LongestVoicing, speech.Token) is { } clip)
            {
                await Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace, Analyzers = [_lips] }).Completion.WaitAsync(speech.Token);
            }

            // Without a voice, or when nobody could hear it, there has to be time to read the words
            if (clock.Elapsed < TimeSpan.FromSeconds(1))
            {
                await Task.Delay(ReadingTime(words), speech.Token);
            }

            return true;
        }
        catch (TimeoutException)
        {
            // The voice did not come. The words are on the page, and they get their time
            await Task.Delay(ReadingTime(words), stop);
            return true;
        }
        catch (OperationCanceledException)
        {
            // Whoever cancelled it has stopped the sound
            stop.ThrowIfCancellationRequested();
            return false;
        }
        finally
        {
            lock (_gate)
            {
                if (_speech == speech)
                {
                    _speech = null;
                }

                if (_number == number && _table.Value.Words == words)
                {
                    Show(v => v with { IsSpeaking = false });
                }
            }

            speech.Dispose();
        }
    }

    /// <summary>One of the table's own lines, said by an adviser while the table waits for something. It leaves the page when it is over, and when it fails, the debate goes on.</summary>
    /// <param name="isOverThePerson">Said while the floor is the person's, because it answers what they have just added.</param>
    private async Task AsideAsync(int number, Seat seat, string words, CancellationToken stop, bool isOverThePerson = false)
    {
        lock (_gate)
        {
            // A line that only fills a wait is not started over a person who is talking. One that answers what they have just said is
            if (_number != number || _floor.IsThePersons && !isOverThePerson)
            {
                return;
            }

            Show(v => v with { Speaker = Table.Of(seat).Key, To = "", Words = words, IsSpeaking = true });
        }

        try
        {
            await SayAsync(number, ClipAsync(Table.Of(seat), words), words, stop);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Instance.Warning($"An aside of {seat} at the table of user {UserId} was not said: {e.GetType().Name}");
        }
        finally
        {
            lock (_gate)
            {
                if (_number == number && _table.Value.Words == words)
                {
                    Show(v => v with { Speaker = "", Words = "", IsSpeaking = false });
                }
            }
        }
    }

    /// <summary>One of the table's own lines as sound: from memory, from its file, or made now and kept.</summary>
    private Task<AudioClip?> ClipAsync(Adviser who, string words)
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

    private async Task<AudioClip?> MakeClipAsync(string name, Adviser who, string words)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            var clip = await SpeakAsync(who, words, app.StoppingToken);
            KeepClipAsync(file, clip).ObserveInBackground();
            return clip;
        }
        catch (Exception e)
        {
            _clips.TryRemove(name, out _);
            Log.Instance.Warning($"A line of the table's own was only shown and not spoken by {who.Key}: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>A line that a model wrote, as sound. It counts towards the day of whoever the table sits for.</summary>
    /// <returns>Null when there is no voice for it now. The line is on the page anyway.</returns>
    private async Task<AudioClip?> VoiceAsync(Adviser who, string words, string payer, CancellationToken stop)
    {
        try
        {
            if (await WhyNotAsync(payer, Costly.Line) != null)
            {
                return null;
            }

            return await SpeakAsync(who, words, stop);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A turn of {who.Key} at the table of user {payer} was only shown and not spoken: {e.GetType().Name}");
            return null;
        }
    }

    private static async Task<AudioClip> SpeakAsync(Adviser who, string words, CancellationToken stop)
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
            Log.Instance.Warning($"A line of the table's own could not be kept as {file}: {e.GetType().Name}");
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

/// <summary>The voice on the intercom. A ready line that has been said once is kept as sound, so it comes at once the next time and costs nothing.</summary>
public partial class BlackoutApp
{
    // Its provider keeps no lines and trains on none. Lines that a model wrote go there too, after they are checked
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string VoiceId = "en-GB-SoniaNeural";
    private const string VoiceLanguage = "en-GB";
    private const double VoicePace = 1.05;
    private const string VoiceSlot = "intercom";

    // Lines kept in memory. The others are read from the files again
    private const int MostClips = 200;

    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(8);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();
    private readonly ClientReactive<bool> _isMuted = new(false);

    /// <summary>The voice says a line: everybody at the table reads it, and hears it unless they turned the voice off.</summary>
    /// <param name="payer">The user whose day the sound counts for, when the line is made for this game only. Null for a ready line.</param>
    private void Say(Table table, string words, string? payer = null)
    {
        long line;

        lock (table.Gate)
        {
            line = ++table.Moments;
            table.Line = (line, words);
        }

        Show(table);
        SpeakAsync(table, line, words, payer).ObserveInBackground();
    }

    private int[] Ears(Table table) => [.. Clients(table).Where(c => !_isMuted.ValueFor(c.SessionId)).Select(c => c.SessionId)];

    /// <param name="line">The number of the line at its table. A sound that is ready only after the voice has said something else is not played.</param>
    /// <param name="payer">The user whose day it counts for, when a line is only said for this game. Null for the game's own lines, which are kept and so paid for once.</param>
    private async Task SpeakAsync(Table table, long line, string words, string? payer)
    {
        if (Ears(table).Length == 0 || await ClipAsync(words, payer) is not { } clip)
        {
            return;
        }

        lock (table.Gate)
        {
            // Making the sound took a while: the lock may have opened, the game ended or the table been cleared since
            if (table.Line?.Id != line)
            {
                return;
            }
        }

        // Asked again, because a page may have turned the voice off or left meanwhile
        if (Ears(table) is { Length: > 0 } ears)
        {
            Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = VoiceSlot, Mode = AudioMixMode.Replace, Volume = 1 });
        }
    }

    private Task<AudioClip?> ClipAsync(string words, string? payer)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {VoiceId} {VoicePace.ToString(CultureInfo.InvariantCulture)} {words}")))[..32];

        if (_clips.Count > MostClips)
        {
            foreach (var old in _clips.Keys.Take(MostClips / 4))
            {
                _clips.TryRemove(old, out _);
            }
        }

        return _clips.GetOrAdd(name, _ => MakeClipAsync(name, words, payer));
    }

    /// <returns>The line as sound, or null when there is no voice for it now. It is on the screen anyway.</returns>
    private async Task<AudioClip?> MakeClipAsync(string name, string words, string? payer)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (payer == null && await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            // A line that is made for one game is paid for by somebody, or it is only shown
            if (payer != null && (payer.Length == 0 ? "" : await WhyNotAsync(payer, Costly.Line)) is { } reason)
            {
                _clips.TryRemove(name, out _);

                // The line is on every page. Whoever it was made for learns why nobody hears it
                if (reason.Length > 0)
                {
                    foreach (var client in app.Clients.Where(c => c.UserId == payer))
                    {
                        _problem.SetFor(client.SessionId, reason);
                    }
                }

                return null;
            }

            using var generator = new SpeechGenerator(Voices);
            using var limit = new CancellationTokenSource(LongestVoicing);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = VoiceId, Language = VoiceLanguage, Speed = VoicePace }, limit.Token))
            {
                samples.AddRange(chunk.Samples);
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            }

            var clip = new AudioClip(samples.ToArray(), rate, channels);

            // What is said in one game only is not kept
            if (payer == null)
            {
                try
                {
                    await app.Files.Private.WriteBytesAsync(file, Wav(clip), "audio/wav");
                }
                catch (Exception e)
                {
                    // The line is spoken now from memory, and is made once more only if this instance has dropped it by the next time
                    Log.Instance.Warning($"A ready line in {Place} was spoken and could not be kept as a file: {e.GetType().Name}");
                }
            }

            return clip;
        }
        catch (Exception e)
        {
            _clips.TryRemove(name, out _);
            Log.Instance.Warning($"A line in {Place} was only shown and not spoken: {e.GetType().Name}");
            return null;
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
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId));
        }
    }
}

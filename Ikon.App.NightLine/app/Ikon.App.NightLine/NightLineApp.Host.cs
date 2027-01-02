/// <summary>The host: what her AI writes, how it is checked, and her voice.</summary>
public partial class NightLineApp
{
    private const LLMModel Mind = LLMModel.Claude55Haiku;

    // Its provider keeps no lines and trains on none
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string VoiceId = "en-GB-SoniaNeural";
    private const double VoicePace = 0.94;
    private const string HostSlot = "host";

    // Ready lines kept in memory. The others are read from their files again
    private const int MostClips = 120;

    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(9);

    // A link that was written ahead is said within this long, or never: its minutes would be wrong
    private static readonly TimeSpan WrittenLasts = TimeSpan.FromMinutes(3);

    public sealed class HostLine
    {
        public string Say { get; set; } = "";
    }

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();
    private int _payerTurn;

    private static double Seconds(AudioClip clip) => clip.Samples.Length / (double)(clip.SampleRate * Math.Max(1, clip.ChannelCount));

    /// <summary>
    /// While the music plays, the host's AI writes the next link, and it is checked and given a voice, so it is ready when the music ends.
    /// It is only done while somebody is tuned in, and it counts for one of them, each in turn. When none of them has anything left today, the host has her ready lines.
    /// </summary>
    private async Task WriteAheadAsync()
    {
        if (Interlocked.Exchange(ref _writing, 1) == 1)
        {
            return;
        }

        try
        {
            LinkKind kind;
            int number;
            string played;
            string next;

            lock (_gate)
            {
                (kind, number, played, next) = (_station.NextLink, _station.LinkNumber, _station.Track.Name, _station.NextTrack.Name);
            }

            if (_written is { } ready && ready.Number == number && DateTimeOffset.UtcNow - ready.At < WrittenLasts / 2)
            {
                return;
            }

            var listeners = app.Clients.Where(c => _isTuned.ValueFor(c.SessionId)).Select(c => c.UserId).Distinct().ToList();

            if (listeners.Count == 0 || await PayerAsync(listeners) == null)
            {
                return;
            }

            var (facts, told) = Night.Brief(kind, _seed, number, DateTimeOffset.UtcNow, played, next);
            var line = await ThinkAsync(Script.Link, facts);

            if (line == null || !Lines.MayBeSaid(line, told) || await JudgeAsync(line) != Verdict.Fine)
            {
                Log.Instance.Debug($"Link {number} ({kind}) was not written, so a ready line is said");
                return;
            }

            var clip = await MakeClipAsync(line);
            _written = new Written(number, kind, line, clip, DateTimeOffset.UtcNow);
        }
        finally
        {
            Volatile.Write(ref _writing, 0);
        }
    }

    /// <returns>The listener whose day this link counts for, or null when nobody who listens has one left, or the count can't be saved.</returns>
    private async Task<string?> PayerAsync(List<string> listeners)
    {
        for (var attempt = 0; attempt < Math.Min(3, listeners.Count); attempt++)
        {
            var payer = listeners[(int)((uint)Interlocked.Increment(ref _payerTurn) % listeners.Count)];

            if (await WhyNotAsync(payer, Costly.Link) == null)
            {
                return payer;
            }
        }

        return null;
    }

    /// <returns>What the AI says as the host, in one line, or null when it fails or takes too long. The host then says a ready line.</returns>
    private async Task<string?> ThinkAsync(string guide, string about)
    {
        try
        {
            async Task<HostLine> Think() => await Emerge.Run<HostLine>(Mind, pass =>
            {
                pass.SystemPrompt = guide;
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestThought;
            });

            // The model's own limit does not count the time it takes to connect
            var line = await Think().WaitAsync(LongestThought);
            return line.Say.Trim() is { Length: > 0 } say ? Regex.Replace(say, @"\s+", " ") : null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The host's AI wrote nothing: {e.GetType().Name}");
            return null;
        }
    }

    /// <returns>What a safety model makes of the words. What it could not read counts as not checked, and goes nowhere.</returns>
    private async Task<Verdict> JudgeAsync(string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestThought);
                var verdict = Friendly.Judge(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));

                if (verdict != Verdict.NotChecked)
                {
                    return verdict;
                }
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check some words failed: {e.GetType().Name}");
            }
        }

        return Verdict.NotChecked;
    }

    /// <returns>Whether a caller's words could lead somebody to a person, in any language. The moderation model does not look for that. What could not be read counts as not checked.</returns>
    private async Task<Verdict> ReachAsync(string words)
    {
        try
        {
            async Task<ReachDraft> Read() => await Emerge.Run<ReachDraft>(Mind, pass =>
            {
                pass.SystemPrompt = Script.Reach;
                pass.Command = $"«{words}»";
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestThought;
            });

            return Friendly.Reach(await Read().WaitAsync(LongestThought));
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Some words could not be read for contact details, so they don't go out: {e.GetType().Name}");
            return Friendly.Reach(null);
        }
    }

    /// <summary>The voice of one of the host's ready lines. It is made once and kept as a file, so it comes at once the next time and costs nothing.</summary>
    private Task<AudioClip?> ReadyClipAsync(string words)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {VoiceId} {VoicePace.ToString(CultureInfo.InvariantCulture)} {words}")))[..32];

        if (_clips.Count > MostClips)
        {
            foreach (var old in _clips.Keys.Take(MostClips / 4))
            {
                _clips.TryRemove(old, out _);
            }
        }

        return _clips.GetOrAdd(name, _ => ReadyClipAsync(name, words));
    }

    private async Task<AudioClip?> ReadyClipAsync(string name, string words)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }
        }
        catch (Exception e)
        {
            // The line is made again below, which costs a little and works without the file
            Log.Instance.Warning($"A kept voice line could not be read: {e.GetType().Name}");
        }

        var clip = await MakeClipAsync(words);

        if (clip == null)
        {
            _clips.TryRemove(name, out _);
            return null;
        }

        try
        {
            await app.Files.Private.WriteBytesAsync(file, Wav(clip), "audio/wav");
        }
        catch (Exception e)
        {
            // It is in memory for this instance, and the next one makes it again
            Log.Instance.Warning($"A voice line could not be kept: {e.GetType().Name}");
        }

        return clip;
    }

    /// <returns>The words as sound, or null when there is no voice for them now. They are on the paper anyway.</returns>
    private static async Task<AudioClip?> MakeClipAsync(string words)
    {
        try
        {
            using var generator = new SpeechGenerator(Voices);
            using var limit = new CancellationTokenSource(LongestVoicing);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = VoiceId, Language = "en-GB", Speed = VoicePace }, limit.Token))
            {
                samples.AddRange(chunk.Samples);
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            }

            return samples.Count == 0 ? null : new AudioClip(samples.ToArray(), rate, channels);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A line was only written and not spoken: {e.GetType().Name}");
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
}

/// <summary>The voice that reads the job aloud, so the phone need not be looked at. A line of the app's own that has been said once is kept as sound, so it comes at once the next time and costs nothing.</summary>
public partial class LooseScrewApp
{
    // Its provider keeps no lines and trains on none. Never put one here that keeps what it is sent or trains on it. 'ikon model show' says what a model does
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string VoiceId = "en-GB-RyanNeural";
    private const string VoiceLanguage = "en-GB";
    private const double VoicePace = 1.0;
    private const string VoiceSlot = "voice";

    // Lines kept in memory. The others are read from the files again, or made again
    private const int MostClips = 120;

    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(15);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();

    /// <summary>The sound of lines with a model's words in them, for the open job only. It leaves memory with the job, and is never written to a file.</summary>
    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _jobClips = new();
    private readonly ClientReactive<bool> _isMuted = new(false);

    /// <summary>The line being spoken: the page stops listening for as long as it takes, so the voice does not hear itself.</summary>
    private (long Id, double Seconds)? _line;
    private long _lines;

    /// <summary>Says what the job has come to: the question, the card, the step, the verdict of a check.</summary>
    private void SayWhereWeAre()
    {
        string? words;
        string? payer;

        lock (_gate)
        {
            if (_job is not { } job)
            {
                return;
            }

            // What a model wrote is spoken for this person only and counts for their day. The app's own lines, the sample jobs among them, are kept and paid for once
            payer = job.Sample == null ? UserId : null;

            (words, payer) = job.Phase switch
            {
                Phase.Asking when job.Asked is { } asked => ($"{(job.Answers.Count == 0 ? $"{job.Seen!.Says} " : "")}{asked.Text}", payer),
                Phase.Card => (FormattableString.Invariant($"{job.Card!.Fault} About {job.Card.Minutes} minutes. Tick what you have, then start."), payer),
                Phase.Steps when job.Check is { } check => ($"{Verdicts[check.Looks]} {check.Says}".Trim(), check.Says.Length > 0 ? UserId : null),
                Phase.Steps => (FormattableString.Invariant($"Step {job.StepIndex + 1}. {job.Card!.Steps[job.StepIndex].Do}{(job.Card.Steps[job.StepIndex].Caution is { Length: > 0 } caution ? $" Careful. {caution}" : "")}"), payer),
                Phase.Done => ("That was the last step. Job done.", null),
                Phase.Refused => ($"Stop. This is a job for a professional. {Safety.Refuse(job.Hazards[0]).Why}", null),
                Phase.Unsure => ("I'm not sure what I'm looking at. Take another photo, closer and in good light.", null),
                Phase.NoCard => ("I can see it, but I can't tell what is wrong with it. I won't guess.", null),
                _ => (null, null),
            };
        }

        Say(words, payer);
    }

    private static readonly Dictionary<Looks, string> Verdicts = new() { [Looks.Right] = "Looks right.", [Looks.NotYet] = "Not yet.", [Looks.CantTell] = "I can't tell from this photo." };

    private int[] Ears() => [.. app.Clients.Where(c => IsBench(c) && !_isMuted.ValueFor(c.SessionId)).Select(c => c.SessionId)];

    /// <param name="words">Null when the job has come to a place with nothing to say. A line that is still being made for the place before is then not played either.</param>
    /// <param name="payer">The user whose day the sound counts for, when the line holds a model's words. Null for the app's own lines.</param>
    private void Say(string? words, string? payer)
    {
        long line;

        lock (_gate)
        {
            line = ++_lines;
            _line = null;
        }

        if (words != null)
        {
            SpeakAsync(line, words, payer).ObserveInBackground();
        }
    }

    private async Task SpeakAsync(long line, string words, string? payer)
    {
        if (Ears().Length == 0 || await ClipAsync(words, payer) is not { } clip)
        {
            return;
        }

        lock (_gate)
        {
            // Making the sound took a while: the job may have moved on or ended since
            if (_lines != line || _job == null)
            {
                return;
            }

            _line = (line, clip.Samples.Length / (double)(clip.SampleRate * Math.Max(1, clip.ChannelCount)));
        }

        // Asked again, because a page may have turned the voice off or left meanwhile
        if (Ears() is { Length: > 0 } ears)
        {
            Show();
            Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = VoiceSlot, Mode = AudioMixMode.Replace, Volume = 1 });
        }
    }

    private void Hush()
    {
        if (Benches.ToArray() is { Length: > 0 } pages)
        {
            Audio.Stop(MediaTargets.To(pages));
        }
    }

    private Task<AudioClip?> ClipAsync(string words, string? payer)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {VoiceId} {VoicePace.ToString(CultureInfo.InvariantCulture)} {words}")))[..32];

        var clips = payer == null ? _clips : _jobClips;

        if (clips.Count > MostClips)
        {
            foreach (var old in clips.Keys.Take(MostClips / 4))
            {
                clips.TryRemove(old, out _);
            }
        }

        return clips.GetOrAdd(name, _ => MakeClipAsync(clips, name, words, payer));
    }

    /// <returns>The line as sound, or null when there is no voice for it now. It is on the screen anyway.</returns>
    private async Task<AudioClip?> MakeClipAsync(ConcurrentDictionary<string, Task<AudioClip?>> clips, string name, string words, string? payer)
    {
        var file = $"voices/{name}.wav";

        try
        {
            // A file without sound in it is made again
            if (payer == null && await app.Files.Private.ExistsAsync(file) && AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file)) is { Samples.Length: > 0 } kept)
            {
                return kept;
            }

            if (payer != null && await WhyNotAsync(Costly.Line) is { } reason)
            {
                clips.TryRemove(name, out _);
                // The line is on the page. The person learns why nobody reads it out
                Tell(reason);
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

            if (samples.Count == 0)
            {
                // An answer without sound is a failure. Kept as a file it would make this line silent for everybody
                throw new InvalidOperationException("The voice answered without sound");
            }

            var clip = new AudioClip(samples.ToArray(), rate, channels);

            // A line with a model's words in it is for one person's job. It is held in memory until that job ends, and is never written to a file
            if (payer == null)
            {
                try
                {
                    await app.Files.Private.WriteBytesAsync(file, Wav(clip), "audio/wav");
                }
                catch (Exception e)
                {
                    // The line is spoken now from memory, and is made once more only if this instance has dropped it by the next time
                    Log.Instance.Warning($"A line of the app's own was spoken and could not be kept as a file: {e.GetType().Name}");
                }
            }

            return clip;
        }
        catch (Exception e)
        {
            clips.TryRemove(name, out _);
            Log.Instance.Warning($"A line for user {UserId} was only shown and not spoken: {e.GetType().Name}");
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

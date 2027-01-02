/// <summary>The coach's voice. A ready line that has been said once is kept as sound, so it comes at once the next time and costs nothing.</summary>
public partial class GoodFormApp
{
    // Its provider keeps no lines and trains on none. Lines that a model wrote go there too, after they are checked
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string VoiceId = "en-GB-SoniaNeural";
    private const string VoiceLanguage = "en-GB";
    private const double VoicePace = 0.95;
    private const string VoiceSlot = "coach";

    // Where the sound of the ready lines is kept. Files under "voices", which earlier builds wrote, are not read
    private const string ReadyLines = "ready-lines";

    // Lines kept in memory. A ready line that is no longer there is read from its file again, and a model's line is made again
    private const int MostClips = 300;

    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(8);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _voiceClips = new();

    /// <summary>The coach says what the rules chose: the page shows it, and the voice says it unless it is turned off.</summary>
    /// <param name="no">The set it belongs to. A line for a set that is over is neither shown nor said.</param>
    private void Say(Session session, Cue cue, int no)
    {
        Line line;

        lock (session.Gate)
        {
            if (session.No != no)
            {
                return;
            }

            // The warning is said once on each page, with the greeting of its first set by camera
            var withWarning = cue.Kind == CueKind.Ready && session.IsCamera && !session.HasWarned;
            line = Lines.Choose(session.Movement, cue, session.Sheet, session.Telling.Turn(no), withWarning);
            session.HasWarned |= withWarning;
        }

        var tone = cue.Kind switch
        {
            CueKind.Count or CueKind.HoldTime => "count",
            CueKind.Fix => "fix",
            CueKind.Fixed => "good",
            CueKind.NotCounted or CueKind.Lost or CueKind.Hidden => "warn",
            _ => "info",
        };
        SayLine(session, line.Text, tone, no, line.IsReady);
    }

    /// <param name="isReady">One of the app's own lines, the same for everybody, which is kept as sound. Any other is a model's, made for this person: it is counted for their day and its sound is kept nowhere.</param>
    private void SayLine(Session session, string text, string tone, int no, bool isReady)
    {
        int line;
        bool isHeard;

        lock (session.Gate)
        {
            if (session.No != no)
            {
                return;
            }

            // The first screen plays its sample without a voice
            (line, isHeard) = session.Telling.Next(no, text, isCount: tone == "count", isSilent: session.IsMuted || session.Stage == Stage.Home, DateTimeOffset.UtcNow);
            session.Cue = (text, line, tone);
        }

        Show(session);

        if (isHeard)
        {
            SpeakAsync(session, no, line, text, isReady ? null : session.UserId).ObserveInBackground();
        }
    }

    /// <param name="no">The set the line belongs to, and <paramref name="line"/> its number in that set. A sound that is ready only after the page moved on, or after something else was to be heard, is not played.</param>
    /// <param name="payer">The person a model's line was made for. Null for a ready line.</param>
    private async Task SpeakAsync(Session session, int no, int line, string words, string? payer)
    {
        if (await (payer == null ? ReadyClipAsync(words) : MakeClipAsync("", words, payer)) is not { } clip)
        {
            return;
        }

        lock (session.Gate)
        {
            // Making the sound took a while: the page may be in another set, the coach may have said something else, the voice may be off or the page gone
            if (!session.Telling.MayPlay(no, line, session.No) || session.IsMuted || !_sessions.ContainsKey(session.Client))
            {
                return;
            }

            session.Telling.Plays(DateTimeOffset.UtcNow, clip.Samples.Length / (double)(clip.SampleRate * clip.ChannelCount));
        }

        Audio.Play(MediaTargets.To(session.Client), clip, new PlayOptions { Slot = VoiceSlot, Mode = AudioMixMode.Replace, Volume = 1 });
    }

    /// <summary>The sound of one of the app's own lines, from memory, from its file, or made now. Only these are kept, because they are the same for everybody.</summary>
    private Task<AudioClip?> ReadyClipAsync(string words)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {VoiceId} {VoicePace.ToString(CultureInfo.InvariantCulture)} {words}")))[..32];

        if (_voiceClips.Count > MostClips)
        {
            foreach (var old in _voiceClips.Keys.Take(MostClips / 4))
            {
                _voiceClips.TryRemove(old, out _);
            }
        }

        return _voiceClips.GetOrAdd(name, _ => MakeClipAsync(name, words, null));
    }

    /// <param name="name">The name a ready line is kept under. Not used for a model's line.</param>
    /// <param name="payer">The person a model's line was made for. Null for a ready line.</param>
    /// <returns>The line as sound, or null when there is no voice for it now. It is on the page anyway.</returns>
    private async Task<AudioClip?> MakeClipAsync(string name, string words, string? payer)
    {
        var file = $"{ReadyLines}/{name}.wav";

        try
        {
            if (payer == null && await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            // A line made for one person is counted for their day, or it is only shown
            if (payer != null && !Allowance.IsWithin(Costly.Voice, await CountAsync(payer, Costly.Voice)))
            {
                Tell(payer, "You've reached today's limit for speaking the lines the coach writes for you. They are still on the page, and the standard lines are still spoken.");
                return null;
            }

            using var generator = new SpeechGenerator(Voices);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(LongestVoicing);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = VoiceId, Language = VoiceLanguage, Speed = VoicePace }, limit.Token))
            {
                samples.AddRange(chunk.Samples);
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            }

            var clip = new AudioClip(samples.ToArray(), rate, channels);

            // What is said to one person is kept neither in memory nor as a file
            if (payer == null)
            {
                try
                {
                    await app.Files.Private.WriteBytesAsync(file, Wav(clip), "audio/wav");
                }
                catch (Exception e)
                {
                    // The line is spoken now from memory, and is made once more only if this instance has dropped it by the next time
                    Log.Instance.Warning($"Ready line {name} was spoken and could not be kept as a file: {e.GetType().Name}");
                }
            }

            return clip;
        }
        catch (Exception e)
        {
            if (payer == null)
            {
                _voiceClips.TryRemove(name, out _);
            }

            Log.Instance.Warning($"{(payer == null ? $"Ready line {name}" : $"A line for user {payer}")} was only shown and not spoken: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>Puts a note on every page a person has open.</summary>
    private void Tell(string userId, string note)
    {
        foreach (var session in _sessions.Values.Where(s => s.UserId == userId))
        {
            lock (session.Gate)
            {
                session.Note = note;
            }

            Show(session);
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

    private async Task MuteAsync(Session session, bool isMuted)
    {
        lock (session.Gate)
        {
            session.IsMuted = isMuted;
        }

        if (isMuted)
        {
            Audio.Stop(MediaTargets.To(session.Client), VoiceSlot);
        }

        Show(session);

        try
        {
            await SaveMuteAsync(session.UserId, isMuted);
        }
        catch (Exception e)
        {
            // It holds for this page. The next visit starts with the voice as it was saved before
            Log.Instance.Warning($"Whether user {session.UserId} wants the voice could not be saved: {e.GetType().Name}");
        }
    }
}

/// <summary>
/// The voices. A line of the app's own (an opener, a line said when a model's words were refused, the sample) is made once and kept as a file, so it comes at once the next time and costs nothing.
/// Should the files fail to be kept, such lines are not made again for every visitor: the whole app has one count of them a day, and past it they are shown as text.
/// A line that a model wrote is made into sound, said once, and kept nowhere. Nothing a person says is ever made into a file.
/// </summary>
public partial class DryRunApp
{
    // Its provider keeps no lines and trains on none. Lines that a model wrote after what the person said go there too
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string Slot = "table";

    // Lines kept in memory. The others are read from the files again
    private const int MostClips = 120;
    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(8);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();

    // Measures the voice that plays, so that the picture can move with it
    private readonly VisemeAnalyzer _lips = new();

    private readonly ClientReactive<bool> _isMuted = new(false);

    // The line that is being spoken. The person cuts it short by speaking. Read and written with the gate held
    private CancellationTokenSource? _speech;

    // The line that was spoken last, with its sound, so that it can be said again when what stopped it had no words. Read and written with the gate held
    private Voiced? _voiced;

    /// <param name="IsRepeated">It has been said again once. A second time it is only unmarked, or its own echo would start it over and over.</param>
    private sealed record Voiced(int Line, IReadOnlyList<string> Parts, IReadOnlyList<Task<AudioClip?>> Voices, bool IsRepeated = false);

    // The app's own lines could not be made into sound, so the page says that they are shown as text
    private readonly Reactive<bool> _isSilent = new(false);

    // Whose count the app's own lines go to: nobody's
    private const string ReadyLines = "(ready lines)";

    /// <summary>The pages that play the voices: everybody who is in the room and has the sound on.</summary>
    private int[] Ears() => [.. app.Clients.Where(c => c.Parameters.Debrief is not { Length: > 0 } && !_isMuted.ValueFor(c.SessionId)).Select(c => c.SessionId)];

    private static TimeSpan ReadingTime(string words) => TimeSpan.FromSeconds(Math.Clamp(1.2 + words.Length * 0.055, 1.5, 14));

    private void Hush() => Audio.Stop(MediaTargets.Everyone, Slot);

    private static TimeSpan LengthOf(AudioClip clip) => TimeSpan.FromSeconds(clip.Samples.Length / (double)(clip.SampleRate * Math.Max(1, clip.ChannelCount)));

    /// <summary>The other side says a line: it goes on the record with its move, and its voice plays. Returns when it has been said.</summary>
    /// <param name="parts">The line in the parts in which it is voiced.</param>
    /// <param name="voices">Each part as sound. The first is waited for; a part that does not come in time is shown for as long as it takes to read.</param>
    /// <param name="isAnswer">It answers the person, so the time since their last word is measured.</param>
    /// <returns>False when the person cut it short, or when it was not said at all because they were speaking.</returns>
    private async Task<bool> TheySayAsync(int number, string words, Move? move, bool isOwn, IReadOnlyList<string> parts, IReadOnlyList<Task<AudioClip?>> voices, CancellationToken stop, bool isAnswer = true)
    {
        var first = await ClipOrNothingAsync(voices[0], stop);
        var speech = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Task playing;
        int line;
        int[] ears;

        lock (_gate)
        {
            // The person may have begun to speak while the line was written or voiced. Then it is not said: what they say next gets its own answer.
            // No line starts while another is being said, and the opener is dropped when the person spoke first: their line gets an answer instead
            if (_number != number || Now != Stage.Live || stop.IsCancellationRequested || _open > 0 || _speech != null || !isAnswer && _take.Lines.Count > 0)
            {
                speech.Dispose();
                return false;
            }

            ears = Ears();

            // How long the line will take is known when all its parts are voiced. Until then it is an estimate, and the true end is written when it has been said
            var length = (first != null ? LengthOf(first) : ReadingTime(parts[0])) + TimeSpan.FromSeconds(parts.Skip(1).Sum(p => ReadingTime(p).TotalSeconds));
            var startMs = ClockMs;
            line = _take.Lines.Count;
            _take = _take.TheySay(_scene, new Said(Who.Them, startMs, startMs + (int)length.TotalMilliseconds, words, IsOwn: isOwn), move);
            _turns++;
            _speech = speech;
            _voiced = new Voiced(line, parts, voices);
            var replyMs = 0;

            if (isAnswer && _heardAt != 0)
            {
                replyMs = (int)Stopwatch.GetElapsedTime(_heardAt).TotalMilliseconds;
                _measured.ReplyMs.Add(replyMs);
                _heardAt = 0;
            }

            // The sound starts with the gate held, so a person who begins to speak either finds it playing and stops it, or is noticed above
            playing = Play(first, parts[0], ears, speech.Token);
            Draw(v => v with { Notice = null, ReplyMs = replyMs > 0 ? replyMs : v.ReplyMs, Beat = v.Beat + 1 });
        }

        return await SayOnAsync(number, line, parts, voices, 1, playing, speech);
    }

    /// <summary>Says the rest of a line whose first part is playing, and writes its true end on the record.</summary>
    /// <param name="next">The part that follows the one that is playing.</param>
    private async Task<bool> SayOnAsync(int number, int line, IReadOnlyList<string> parts, IReadOnlyList<Task<AudioClip?>> voices, int next, Task playing, CancellationTokenSource speech)
    {
        try
        {
            await playing;

            for (var i = next; i < parts.Count; i++)
            {
                var clip = await ClipOrNothingAsync(voices[i], speech.Token);

                lock (_gate)
                {
                    speech.Token.ThrowIfCancellationRequested();

                    // Whoever turned the sound off while the line was said does not hear the rest of it
                    playing = Play(clip, parts[i], Ears(), speech.Token);
                }

                await playing;
            }

            lock (_gate)
            {
                if (_number == number)
                {
                    _take = _take.TheyEnded(line, ClockMs);
                }
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            // Whoever cancelled it has stopped the sound and marked the line as cut short
            return false;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A line was shown and not heard to its end in the rehearsal of user {UserId}: {e.GetType().Name}");
            return true;
        }
        finally
        {
            lock (_gate)
            {
                if (_speech == speech)
                {
                    _speech = null;
                    _quietAt = Stopwatch.GetTimestamp();

                    if (_number == number)
                    {
                        Draw();
                    }
                }
            }

            speech.Dispose();
        }
    }

    /// <summary>
    /// What stopped the other side turned out to have no words: a cough, a knock, its own echo. Its line is no longer marked as cut short, and it says the line again from the start.
    /// A line that ended the conversation ends it when it has been said.
    /// </summary>
    private async Task SayAgainAsync(int number)
    {
        CancellationTokenSource speech;
        Voiced voiced;
        Task playing;

        lock (_gate)
        {
            if (_number != number || Now != Stage.Live || _isEnding || _run == null || _speech != null || _open > 0 || _voiced is not { } last || last.Line != _take.Lines.Count - 1 || _take.Lines[^1] is not { Who: Who.Them, IsCutShort: true })
            {
                return;
            }

            voiced = last;
            _take = _take.Uncut();

            if (voiced.IsRepeated)
            {
                Draw();
                return;
            }

            _voiced = voiced with { IsRepeated = true };
            speech = _speech = CancellationTokenSource.CreateLinkedTokenSource(_run.Token);
            var first = voiced.Voices[0].IsCompletedSuccessfully ? voiced.Voices[0].Result : null;
            playing = Play(first, voiced.Parts[0], Ears(), speech.Token);
            Draw(v => v with { Beat = v.Beat + 1 });
        }

        var wasSaid = await SayOnAsync(number, voiced.Line, voiced.Parts, voiced.Voices, 1, playing, speech);
        bool isOver;

        lock (_gate)
        {
            isOver = wasSaid && _number == number && Now == Stage.Live && _take.Mind.IsOver;
        }

        if (isOver)
        {
            await EndAsync(number, null);
        }
    }

    /// <summary>Starts one part of a line and gives the task that ends when it has had its time: as long as its sound, or as long as it takes to read when no page hears it.</summary>
    private Task Play(AudioClip? clip, string words, int[] ears, CancellationToken stop)
    {
        if (clip == null || ears.Length == 0)
        {
            return Task.Delay(clip != null ? LengthOf(clip) : ReadingTime(words), stop);
        }

        // The part has the floor for as long as its sound is, whatever the player reports
        var playback = Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace, Analyzers = [_lips] });
        return Task.WhenAll(playback.Completion.WaitAsync(stop), Task.Delay(LengthOf(clip), stop));
    }

    /// <summary>A voice, or nothing when it did not come in time.</summary>
    private static async Task<AudioClip?> ClipOrNothingAsync(Task<AudioClip?> voice, CancellationToken stop)
    {
        try
        {
            return await voice.WaitAsync(LongestVoicing, stop);
        }
        catch (TimeoutException)
        {
            // The words are on the page, and they get their time
            return null;
        }
    }

    /// <summary>One of the app's own lines, said by the other side.</summary>
    private Task<bool> TheySayOwnAsync(int number, Scene scene, string words, Move? move, CancellationToken stop, bool isAnswer = true) =>
        TheySayAsync(number, words, move, isOwn: true, [words], [ClipAsync(scene.VoiceId, scene.Pace, words)], stop, isAnswer);

    private Task<AudioClip?> SampleVoice(Cue cue) => cue.Who == Who.You ? ClipAsync(Sample.YourVoice, Sample.YourPace, cue.Text) : ClipAsync(Sample.Scene.VoiceId, Sample.Scene.Pace, cue.Text);

    /// <summary>One of the app's own lines as sound: from memory, from its file, or made now and kept.</summary>
    private Task<AudioClip?> ClipAsync(string voiceId, double pace, string words)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {voiceId} {pace.ToString(CultureInfo.InvariantCulture)} {words}")))[..32];

        if (_clips.Count > MostClips)
        {
            foreach (var old in _clips.Keys.Take(MostClips / 4))
            {
                _clips.TryRemove(old, out _);
            }
        }

        return _clips.GetOrAdd(name, _ => MakeClipAsync(name, voiceId, pace, words));
    }

    private async Task<AudioClip?> MakeClipAsync(string name, string voiceId, double pace, string words)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            // Each of these lines is made once and kept as a file. Should the files fail to be kept, every visitor's instance would make them again,
            // so they are counted for the whole app and day, and past that count a ready line is only shown
            if (_isSilent.Value || await WhyNotAsync(ReadyLines, Costly.Clip) != null)
            {
                _clips.TryRemove(name, out _);
                _isSilent.Value = true;
                return null;
            }

            var clip = await SpeakAsync(voiceId, pace, words, app.StoppingToken);
            KeepClipAsync(file, clip).ObserveInBackground();
            return clip;
        }
        catch (Exception e)
        {
            _clips.TryRemove(name, out _);
            Log.Instance.Warning($"A line of the app's own was only shown and not spoken: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>A line that a model wrote, as sound, one voice for each of its parts. It counts once towards the day of whoever rehearses.</summary>
    /// <param name="counted">The day's count for this line.</param>
    /// <returns>For each part its voice, or null when there is no voice for it now. The line is on the page anyway.</returns>
    private static IReadOnlyList<Task<AudioClip?>> VoiceAsync(string voiceId, double pace, IReadOnlyList<string> parts, string payer, Task<string?> counted, CancellationToken stop) =>
        [.. parts.Select(part => VoicePartAsync(voiceId, pace, part, payer, counted, stop))];

    private static async Task<AudioClip?> VoicePartAsync(string voiceId, double pace, string words, string payer, Task<string?> allowed, CancellationToken stop)
    {
        try
        {
            if (await allowed != null)
            {
                return null;
            }

            return await SpeakAsync(voiceId, pace, words, stop);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A line in the rehearsal of user {payer} was only shown and not spoken: {e.GetType().Name}");
            return null;
        }
    }

    private static async Task<AudioClip> SpeakAsync(string voiceId, double pace, string words, CancellationToken stop)
    {
        using var generator = new SpeechGenerator(Voices);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(LongestVoicing);
        var samples = new List<float>();
        var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

        await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = voiceId, Speed = pace }, limit.Token))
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
            // The line has been said. Without its file every instance would pay for it again, so the day's count of such lines is used up here,
            // and until tomorrow they are shown as text
            Log.Instance.Error($"A line of the app's own could not be kept as {file}, so no more are made today: {e.GetType().Name}");
            _isSilent.Value = true;
            await SpendClipsAsync();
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

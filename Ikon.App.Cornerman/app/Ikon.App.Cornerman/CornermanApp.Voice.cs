/// <summary>The voices of the announcer and the fighters. A ready line that has been said once is kept, so it comes at once the next time and costs nothing.</summary>
public partial class CornermanApp
{
    // Its provider keeps no lines and trains on none. Lines with names that people chose, and lines that an AI wrote for them, go there too
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private static readonly Voice Announcer = new("en-US-AdamMultilingualNeural", Pitch: 1.03, Pace: 1.15);

    // The announcer goes quiet under somebody who shouts
    private const float AnnouncerVolume = 0.62f;
    private const float AnnouncerUnderVoice = 0.12f;

    // Lines kept in memory. The others are read from the files again
    private const int MostClips = 160;

    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(6);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();

    /// <summary>Everybody at a ring who wants to hear voices. A phone in front of the big screen stays quiet.</summary>
    private int[] Ears(Hall hall) => [.. Clients(hall).Where(c => !IsPhone(c.Parameters) && !_coach.ValueFor(c.UserId).IsMuted).Select(c => c.SessionId)];

    /// <summary>The announcer calls something that has happened.</summary>
    /// <param name="who">The corner that did it.</param>
    /// <param name="isUrgent">Breaks off the line that is running.</param>
    private void Call(Hall hall, string occasion, int who, bool isUrgent = false, int number = 0)
    {
        var now = DateTimeOffset.UtcNow;
        var isSomebodyTalking = hall.Corners.Any(c => c.IsPerson && _ears.TryGetValue(c.Client!.Value, out var ear) && ear.IsHeld);

        if (!isUrgent && (now < hall.CallsUntil || isSomebodyTalking))
        {
            return;
        }

        // On one screen everybody hears the same announcer, in the language of the first corner
        var language = hall.Corners[hall.Corners[0].IsPerson || !hall.Corners[1].IsPerson ? 0 : 1].Language;
        var lines = PackOf(language).Calls.GetValueOrDefault(occasion) is { Count: > 0 } own ? own : English.Calls[occasion];
        var words = lines[Random.Shared.Next(lines.Count)].Replace("{a}", hall.Corners[who].Fighter.Name).Replace("{b}", hall.Corners[1 - who].Fighter.Name).Replace("{n}", $"{number}");
        hall.CallsUntil = now + ReadingTime(words) + TimeSpan.FromSeconds(0.4);
        Send(hall, new BoutCue { Kind = (int)Said.Announcer, Who = -1, Words = words, Seconds = (float)ReadingTime(words).TotalSeconds });
        SpeakAsync(Ears(hall), Announcer, words, language, "announcer", AnnouncerVolume, HasOwnNames(hall) ? null : PayerOf(hall)).ObserveInBackground();
    }

    /// <summary>A fighter calls something back over the shoulder, with one of the ready lines.</summary>
    private void Answer(Hall hall, int who, string occasion, bool isUrgent = false)
    {
        var corner = hall.Corners[who];
        var pack = PackOf(corner.Language).Fighter;
        var lines = pack.GetValueOrDefault($"{corner.Fighter.Kind}.{occasion}") is { Count: > 0 } own ? own : pack.GetValueOrDefault(occasion) is { Count: > 0 } any ? any : English.Fighter[occasion];
        FighterSays(hall, who, lines[Random.Shared.Next(lines.Count)], isUrgent, isReady: true);
    }

    /// <param name="isPrivate">Only the own coach hears it.</param>
    /// <param name="isReady">One of the game's own lines, and nothing that an AI wrote for this person.</param>
    private void FighterSays(Hall hall, int who, string words, bool isUrgent = false, bool isPrivate = false, bool isReady = false)
    {
        var corner = hall.Corners[who];
        var now = DateTimeOffset.UtcNow;

        if (!isUrgent && now < corner.QuietUntil)
        {
            return;
        }

        var reading = ReadingTime(words);
        corner.QuietUntil = now + reading + TimeSpan.FromSeconds(1.5);
        var cue = new BoutCue { Bout = hall.Number, Kind = (int)Said.Fighter, Who = who, Words = words, Seconds = (float)reading.TotalSeconds };
        int[] own = corner.Client is { } client ? [client] : [];
        app.SendMessageAsync(cue, isPrivate ? own : ClientIds(hall)).AsTask().ObserveInBackground();
        SpeakAsync(isPrivate ? [.. Ears(hall).Intersect(own)] : Ears(hall), corner.Fighter.Creature.Voice, words, corner.Language, $"fighter{who}", 1, isReady ? null : corner.UserId).ObserveInBackground();
    }

    /// <summary>Both fighters have the names that the game gave them, so no name that a person chose is in the announcer's lines.</summary>
    private static bool HasOwnNames(Hall hall) => hall.Corners.All(c => c.Fighter.Name == c.Fighter.Creature.Name);

    /// <summary>The coach whose fighter has a name of its own, or else anybody who coaches here.</summary>
    private static string PayerOf(Hall hall) => (hall.Corners.FirstOrDefault(c => c.IsPerson && c.Fighter.Name != c.Fighter.Creature.Name) ?? hall.Corners.FirstOrDefault(c => c.IsPerson))?.UserId ?? "";

    private static TimeSpan ReadingTime(string words) => TimeSpan.FromSeconds(Math.Clamp(0.5 + words.Length / 15.0, 1.1, 9));

    /// <param name="payer">The user whose day it counts for, when a line is only said for them. Null for the game's own lines, which are kept and so paid for once.</param>
    private async Task SpeakAsync(int[] ears, Voice voice, string words, Language language, string slot, float volume, string? payer)
    {
        if (ears.Length == 0)
        {
            return;
        }

        if (await ClipAsync(voice, words, language, payer) is { } clip)
        {
            Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = slot, Mode = AudioMixMode.Replace, Volume = volume });
        }
    }

    private Task<AudioClip?> ClipAsync(Voice voice, string words, Language language, string? payer)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voices} {voice} {language.Code} {words}")))[..32];

        if (_clips.Count > MostClips)
        {
            foreach (var old in _clips.Keys.Take(MostClips / 4))
            {
                _clips.TryRemove(old, out _);
            }
        }

        return _clips.GetOrAdd(name, _ => MakeClipAsync(name, voice, words, language, payer));
    }

    /// <returns>The line as sound, or null when there is no voice for it now. It is on the screen anyway.</returns>
    private async Task<AudioClip?> MakeClipAsync(string name, Voice voice, string words, Language language, string? payer)
    {
        var file = $"voices/{name}.wav";

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                return AudioClip.FromWav(await app.Files.Private.ReadBytesAsync(file));
            }

            if (payer != null && await WhyNotAsync(payer, Costly.Line) != null)
            {
                _clips.TryRemove(name, out _);
                return null;
            }

            using var generator = new SpeechGenerator(Voices);
            using var limit = new CancellationTokenSource(LongestVoicing);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = voice.Id, Language = language.Code, Speed = voice.Pace / voice.Pitch }, limit.Token))
            {
                samples.AddRange(chunk.Samples);
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            }

            // A voice that is played faster than it was made is higher
            var clip = new AudioClip(samples.ToArray(), (int)(rate * voice.Pitch), channels);

            // What an AI wrote for somebody, and names that people chose, must not outlive "Delete my data"
            if (payer == null)
            {
                await app.Files.Private.WriteBytesAsync(file, Wav(clip), "audio/wav");
            }

            return clip;
        }
        catch (Exception e)
        {
            _clips.TryRemove(name, out _);
            Log.Instance.Warning($"A line in {Place} was only shown and not spoken by {voice.Id}: {e.Message}");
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
        _coach.Update(c => c with { IsMuted = isMuted });

        if (isMuted)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId));
        }

        await SaveCoachAsync(ReactiveScope.UserId, "is_muted");
    }
}

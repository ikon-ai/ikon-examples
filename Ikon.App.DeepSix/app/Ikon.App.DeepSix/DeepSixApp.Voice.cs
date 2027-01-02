/// <summary>The captain's voice. A ready line that has been said once is kept, so it comes at once the next time and costs nothing.</summary>
public partial class DeepSixApp
{
    // Its provider keeps no lines and trains on none. Lines that an AI wrote go there too
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.AzureSpeechService;
    private const string VoiceId = "en-GB-RyanNeural";
    private const double VoicePace = 1.12;
    private const string CaptainSlot = "captain";

    // Lines kept in memory. The others are read from the files again
    private const int MostClips = 200;

    private static readonly TimeSpan LongestVoicing = TimeSpan.FromSeconds(8);

    private readonly ConcurrentDictionary<string, Task<AudioClip?>> _clips = new();
    private readonly ClientReactive<bool> _isMuted = new(false);

    /// <summary>Everybody on a boat who hears the captain. In front of a big screen the phones stay quiet, or he would speak from every pocket.</summary>
    private int[] Ears(Boat boat)
    {
        var clients = Clients(boat).Where(c => !_isMuted.ValueFor(c.SessionId)).ToList();
        var stages = clients.Where(c => IsStage(c.Parameters)).ToList();
        return [.. (stages.Count > 0 ? stages : clients).Select(c => c.SessionId)];
    }

    private static TimeSpan ReadingTime(string words) => TimeSpan.FromSeconds(Math.Clamp(0.6 + words.Length / 14.0, 1.2, 9));

    /// <param name="payer">The user whose day it counts for, when a line is only said for this dive. Null for the game's own lines, which are kept and so paid for once.</param>
    private async Task SpeakAsync(int[] ears, string words, string? payer)
    {
        if (ears.Length == 0)
        {
            return;
        }

        if (await ClipAsync(words, payer) is { } clip)
        {
            Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = CaptainSlot, Mode = AudioMixMode.Replace, Volume = 1 });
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

            // A line that an AI wrote is paid for by somebody, or it is only shown
            if (payer != null && (payer.Length == 0 || await WhyNotAsync(payer, Costly.Line) != null))
            {
                _clips.TryRemove(name, out _);
                return null;
            }

            using var generator = new SpeechGenerator(Voices);
            using var limit = new CancellationTokenSource(LongestVoicing);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = VoiceId, Language = "en-GB", Speed = VoicePace }, limit.Token))
            {
                samples.AddRange(chunk.Samples);
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            }

            var clip = new AudioClip(samples.ToArray(), rate, channels);

            // What an AI wrote for one dive is not kept
            if (payer == null)
            {
                await app.Files.Private.WriteBytesAsync(file, Wav(clip), "audio/wav");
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

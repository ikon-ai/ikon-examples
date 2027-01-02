/// <summary>Makes the boss's voice: an ordinary voice, played slower and lower, so that it comes from something enormous.</summary>
public sealed class Voice
{
    private const SpeechGeneratorModel Model = SpeechGeneratorModel.ElevenFlash25;
    private const string Name = "George";

    public const string Slot = "boss";

    // Lower is bigger and slower
    private const double Depth = 0.84;

    private sealed record Sound(float[] Samples, int Rate, int Channels);

    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    // The ready lines without a name come again and again
    private readonly ConcurrentDictionary<string, Sound> _kept = new();

    /// <summary>Plays a line and waits until it has been heard.</summary>
    /// <param name="isReady">The same words will be said again, so the sound is kept.</param>
    /// <param name="onStart">Called when the sound begins.</param>
    public async Task SayAsync(Audio audio, IReadOnlyList<int> ears, string line, string language, bool isReady, Action onStart, CancellationToken stop)
    {
        var key = $"{language} {line}";

        if (!_kept.TryGetValue(key, out var sound))
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(Longest);
            sound = await MakeAsync(line, language, limit.Token);

            if (isReady)
            {
                _kept[key] = sound;
            }
        }

        onStart();
        var playback = audio.Play(MediaTargets.To([.. ears]), sound.Samples, (int)(sound.Rate * Depth), sound.Channels, new PlayOptions
        {
            Slot = Slot,
            Effects = [ReverbAudioEffect.Room(0.6f, 0.45f, 0.5f, 0.16f)],
        });

        if (await playback.Completion == AudioPlaybackOutcome.Failed)
        {
            throw new InvalidOperationException("The voice could not be played", playback.Error);
        }
    }

    private static async Task<Sound> MakeAsync(string line, string language, CancellationToken stop)
    {
        using var generator = new SpeechGenerator(Model);
        var samples = new List<float>();
        var (rate, channels) = (0, 1);

        await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = line, VoiceId = Name, Language = language }, stop))
        {
            samples.AddRange(chunk.Samples);
            (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
        }

        return samples.Count > 0 ? new Sound([.. samples], rate, channels) : throw new InvalidOperationException("The voice made no sound");
    }
}

/// <summary>Wick's voice: a light voice that speaks a little fast, as something small would.</summary>
public static class Voice
{
    // Azure keeps nothing of what it is asked to say and trains on none of it. Wick's remarks are built on people's words
    private const SpeechGeneratorModel Model = SpeechGeneratorModel.AzureSpeechService;

    // One of the voices that speak many languages and tell the language from the words
    private const string Name = "en-US-AvaMultilingualNeural";

    public const string Slot = "wick";

    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(20);

    /// <summary>Says a line to some pages and waits until it has been heard.</summary>
    /// <exception cref="InvalidOperationException">The line could not be spoken.</exception>
    public static async Task SayAsync(Audio audio, IReadOnlyList<int> ears, string line, CancellationToken stop)
    {
        var playback = audio.Speak(MediaTargets.To([.. ears]), line, new SpeechOptions { Model = Model, Voice = Name, Speed = 1.15 }, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace });
        var ended = await Task.WhenAny(playback.Completion, Task.Delay(Longest, stop));

        if (ended != playback.Completion || playback.Error != null)
        {
            throw new InvalidOperationException("The voice could not be played", playback.Error);
        }
    }
}

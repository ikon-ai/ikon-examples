/// <summary>The teacher's voice, and the time of every word in it.</summary>
/// <param name="Times">When each word begins, in milliseconds.</param>
public sealed record Voice(AudioClip? Clip, int[] Times, int Length);

// A voice is made once and kept beside its lesson after the words have been checked, so a lesson that is opened again costs nothing.
public partial class ChalkApp
{
    private const SpeechGeneratorModel Speaker = SpeechGeneratorModel.ElevenFlash25;
    private const string SpeakerVoice = "Charlie";

    // Tells when each word is said in the voice that has just been made
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;

    // For reading the words when there is no voice
    private const int SilentMsPerLetter = 62;

    private static readonly TimeSpan LongestMaking = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan LongestHearing = TimeSpan.FromSeconds(8);

    private sealed record KeptTimes(int[] Times, int Length);

    /// <summary>Where the voices of a lesson are kept.</summary>
    /// <param name="Since">When the lesson was opened or its writing began. A voice that is ready after the lesson was deleted is not kept.</param>
    private sealed record Place(string Folder, DateTimeOffset Since);

    /// <summary>The voice of some words: the kept one, or a new one that is then kept.</summary>
    /// <param name="place">Null when the voice isn't kept, or not yet.</param>
    /// <param name="name">What it is called there.</param>
    private async Task<Voice> VoiceAsync(string words, string language, Place? place, string name)
    {
        var path = $"{place?.Folder}/{name}";

        if (place != null && await KeptVoiceAsync(path) is { } kept)
        {
            return kept;
        }

        var pieces = Script.WordsOf(words);

        try
        {
            var clock = Stopwatch.StartNew();
            var clip = await SpeakAsync(words, language);
            var spoken = clock.Elapsed.TotalSeconds;
            var length = (int)clip.Duration.TotalMilliseconds;
            var voice = new Voice(clip, Timing.Align(pieces, await HearAsync(clip, language, path), length), length);
            Log.Instance.Info($"Made the voice {path} at board {Room}: {length / 1000.0:0.0} s of speech in {spoken:0.0} s, and the times of its words were ready after {clock.Elapsed.TotalSeconds:0.0} s");

            if (place != null)
            {
                KeepVoiceAsync(voice, place, name).ObserveInBackground();
            }

            return voice;
        }
        catch (Exception e)
        {
            // The words show under the drawing, so the lesson goes on without the voice
            Log.Instance.Warning($"The voice {path} at board {Room} could not be made: {e}");
            var length = Math.Max(1500, words.Length * SilentMsPerLetter);
            return new Voice(null, Timing.Align(pieces, [], length), length);
        }
    }

    private static async Task<AudioClip> SpeakAsync(string words, string language)
    {
        using var stop = new CancellationTokenSource(LongestMaking);
        using var speaker = new SpeechGenerator(Speaker);
        var (samples, rate, channels) = (new List<float>(), 0, 1);

        await foreach (var chunk in speaker.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, Language = language, VoiceId = SpeakerVoice }, stop.Token))
        {
            samples.AddRange(chunk.Samples);
            (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
        }

        return samples.Count > 0 ? new AudioClip(samples.ToArray(), rate, channels) : throw new InvalidOperationException("The voice came back empty");
    }

    private async Task<IReadOnlyList<Heard>> HearAsync(AudioClip clip, string language, string path)
    {
        try
        {
            using var ears = new SpeechRecognizer(Ears);
            var heard = await ears.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig
            {
                Samples = clip.Samples.ToArray(),
                SampleRate = clip.SampleRate,
                ChannelCount = clip.ChannelCount,
                Language = language,
                Timestamps = SpeechTimestamps.Word,
                Timeout = LongestHearing,
            });
            return [.. heard.Words.Select(w => new Heard(w.Text, (int)w.Start.TotalMilliseconds, (int)w.End.TotalMilliseconds))];
        }
        catch (Exception e)
        {
            // The words then share the time by their length, which is close enough to go on
            Log.Instance.Warning($"The words of voice {path} at board {Room} got no exact times: {e.Message}");
            return [];
        }
    }

    private async Task<Voice?> KeptVoiceAsync(string path)
    {
        try
        {
            if (!await app.Files.Private.ExistsAsync($"{path}.json"))
            {
                return null;
            }

            // The lessons that come with the app have small mp3 files
            var isShipped = await app.Files.Private.ExistsAsync($"{path}.mp3");
            var times = JsonSerializer.Deserialize<KeptTimes>(await app.Files.Private.ReadTextAsync($"{path}.json"))!;
            var sound = await app.Files.Private.ReadBytesAsync(isShipped ? $"{path}.mp3" : $"{path}.wav");
            return new Voice(isShipped ? await AudioClip.DecodeAsync(sound, "audio/mpeg") : AudioClip.FromWav(sound), times.Times, times.Length);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The kept voice {path} at board {Room} could not be read, so it is made again: {e.Message}");
            return null;
        }
    }

    private async Task KeepVoiceAsync(Voice voice, Place place, string name)
    {
        if (voice.Clip is not { } clip)
        {
            return;
        }

        try
        {
            using var file = new WavFile(clip.SampleRate, clip.ChannelCount, WavFile.SampleFormat.Short);
            file.AddSamples(clip.Samples.Span);
            await _library.KeepVoiceAsync($"{place.Folder}/{name}", file.AsArray(), JsonSerializer.Serialize(new KeptTimes(voice.Times, voice.Length)), place.Since);
        }
        catch (Exception e)
        {
            // The voice is made again the next time the lesson is opened
            Log.Instance.Warning($"The voice {place.Folder}/{name} at board {Room} was not kept: {e.Message}");
        }
    }
}

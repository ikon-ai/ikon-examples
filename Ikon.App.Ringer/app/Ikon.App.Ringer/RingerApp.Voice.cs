/// <summary>The Ringer's voice and the sounds. It has a voice of its own, and never speaks in anybody else's.</summary>
public partial class RingerApp
{
    private const SpeechGeneratorModel Voice = SpeechGeneratorModel.Gemini38FlashTts;

    /// <summary>What writes down what people say into a microphone. Its company keeps nothing of it.</summary>
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;
    private const string VoiceName = "Charon";
    private static readonly TimeSpan LongestSpeaking = TimeSpan.FromSeconds(15);

    /// <summary>Plays a sound, and says something after it if there is a voice for it, on the pages with sound.</summary>
    private void Play(Sound sound, string voice = "", string words = "") => _cue.Value = new Cue(sound, voice, words, _cue.Value.Number + 1);

    /// <summary>One of the Ringer's ready lines. Its words are shown at once, and its voice follows when it is there.</summary>
    private void Say(Sound sound, string moment)
    {
        var language = _game.Value.Phase == Phase.Open || _game.Value.Players.Any(p => p.IsMadeUp) ? "en" : _language.Value;
        var words = _library.Line(moment, language, Random.Shared);
        Play(sound, words: words);
        SpeakAsync(language, words, _cue.Value.Number).ObserveInBackground();
    }

    private async Task ReadAloudAsync(Question question, CancellationToken stop)
    {
        Play(Sound.Ding);
        var number = _cue.Value.Number;
        stop.ThrowIfCancellationRequested();
        await SpeakAsync(_game.Value.Players.Any(p => p.IsMadeUp) ? "en" : _language.Value, question.Text, number);
    }

    private async Task SpeakAsync(string language, string words, int number)
    {
        try
        {
            var voice = await VoiceOfAsync(language, words);

            // Another sound has come meanwhile, and the line has missed its moment
            if (_cue.Value.Number == number)
            {
                _cue.Value = _cue.Value with { Voice = voice };
            }
        }
        catch (Exception e)
        {
            // Everybody can read it on the page
            Log.Instance.Warning($"A line of the Ringer was not spoken: {e.Message}");
        }
    }

    /// <summary>
    /// The address of a ready line, spoken. Each is made once for everybody and kept, so only the app's own lines may come here, never what somebody wrote.
    /// </summary>
    private async Task<string> VoiceOfAsync(string language, string words)
    {
        var path = $"voice/{language}/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{Voice}{VoiceName}{words}")))[..20]}.wav";

        if (!await app.Files.Public.ExistsAsync(path))
        {
            using var late = new CancellationTokenSource(LongestSpeaking);
            using var generator = new SpeechGenerator(Voice);
            var samples = new List<float>();
            var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

            await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = VoiceName, Instructions = Script.Voice }, late.Token))
            {
                (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
                samples.AddRange(chunk.Samples);
            }

            using var wav = new WavFile(rate, channels, WavFile.SampleFormat.Short);
            wav.AddSamples([.. samples]);
            await app.Files.Public.WriteBytesAsync(path, wav.AsArray(), "audio/wav");
        }

        return await app.Files.Public.GetUrlAsync(path);
    }
}

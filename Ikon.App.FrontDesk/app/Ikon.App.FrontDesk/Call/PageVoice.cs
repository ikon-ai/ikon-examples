/// <summary>
/// Speaks the receptionist's words to the caller. Those words often repeat what the caller said, so they go to a speech service that keeps
/// nothing and trains on nothing. The phone line of Ikon.Voice always speaks with a voice of another service, so the page uses
/// that line only to listen, and this class to speak.
/// </summary>
public sealed class PageVoice(PageCall call, VoiceLanguage language)
{
    public const SpeechGeneratorModel Model = SpeechGeneratorModel.GoogleChirp3;
    public const string Voice = "Aoede";

    // "One moment" and other filler words, made into sound once and used for everybody. The words come from Ikon.Voice, so they hold nothing that a caller said
    private static readonly ConcurrentDictionary<string, Task<Rendered>> Words = new();

    public void Prepare(string word) => Words.AddOrUpdate(Key(word), _ => PrepareAsync(word), (_, earlier) => earlier.IsFaulted ? PrepareAsync(word) : earlier);

    public bool IsPrepared(string word) => Prepared(word) != null;

    public async Task<Rendered> RenderAsync(string text, CancellationToken ct) => Prepared(text) ?? await RenderAsync(text, language, ct);

    public Task SendAsync(Rendered rendered, CancellationToken ct) => call.SpeakAsync(Again(rendered.Audio), ct);

    /// <summary>Says the text as its sound arrives, so the first word doesn't wait for the last one.</summary>
    public async Task<TimeSpan> SpeakNowAsync(string text, CancellationToken ct)
    {
        if (Prepared(text) is { } word)
        {
            await SendAsync(word, ct);
            return word.Duration;
        }

        var seconds = 0.0;

        async IAsyncEnumerable<AudioChunk> Counted()
        {
            using var generator = new SpeechGenerator(Model);

            await foreach (var chunk in generator.GenerateSpeechAsync(Says(text, language), ct))
            {
                seconds += Seconds(chunk);
                yield return chunk;
            }
        }

        await call.SpeakAsync(Counted(), ct);
        return TimeSpan.FromSeconds(seconds);
    }

    private Rendered? Prepared(string word) => Words.TryGetValue(Key(word), out var prepared) && prepared is { IsCompletedSuccessfully: true, Result.Audio.Count: > 0 } ? prepared.Result : null;

    private string Key(string word) => $"{language.Tag}\u001f{word}";

    private Task<Rendered> PrepareAsync(string word)
    {
        var tag = language.Tag;
        var preparing = RenderAsync(word, language, CancellationToken.None);

        // Nobody waits for this, so a failure would otherwise be lost. The call goes on without the word
        preparing.ContinueWith(failed => Log.Instance.Warning($"Preparing a filler word in {tag} failed: {failed.Exception?.GetBaseException().GetType().Name}"), TaskContinuationOptions.OnlyOnFaulted);
        return preparing;
    }

    private static async Task<Rendered> RenderAsync(string text, VoiceLanguage language, CancellationToken ct)
    {
        using var generator = new SpeechGenerator(Model);
        var chunks = new List<AudioChunk>();

        await foreach (var chunk in generator.GenerateSpeechAsync(Says(text, language), ct))
        {
            // Copied, because the samples of a chunk may lie in a buffer that the next chunk reuses
            chunks.Add(new AudioChunk(chunk.Id, chunk.Samples.ToArray(), chunk.SampleRate, chunk.ChannelCount, chunk.IsFirst, chunk.IsLast));
        }

        return new Rendered(text, TimeSpan.FromSeconds(chunks.Sum(Seconds)), chunks);
    }

    private static SpeechGeneratorConfig Says(string text, VoiceLanguage language) => new() { Text = language.ForVoice(text), VoiceId = Voice, Language = language.Tag };

    private static double Seconds(AudioChunk chunk) => (double)chunk.Samples.Length / Math.Max(1, chunk.SampleRate * chunk.ChannelCount);

    private static async IAsyncEnumerable<AudioChunk> Again(IReadOnlyList<AudioChunk> chunks)
    {
        foreach (var chunk in chunks)
        {
            yield return chunk;
        }

        await Task.CompletedTask;
    }
}

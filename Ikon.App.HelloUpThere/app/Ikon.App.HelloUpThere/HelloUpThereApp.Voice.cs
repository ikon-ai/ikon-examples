/// <summary>Who speaks, one at a time, each with a voice of their own.</summary>
public partial class HelloUpThereApp
{
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.Gemini38FlashLiteTts;
    private const double WordsPerSecond = 2.7;

    private static readonly TimeSpan LongestLine = TimeSpan.FromSeconds(16);
    private static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(5);

    // Heard before it is seen, or the browser is not ready to play right after the first press
    private static readonly TimeSpan AfterFirstPress = TimeSpan.FromSeconds(1);

    private async Task SpeakLinesAsync(LiveWorld live)
    {
        while (!live.Closed.IsCancellationRequested)
        {
            try
            {
                if (await live.NextToSayAsync(live.Closed) is { } speech)
                {
                    await SpeakAsync(live, speech);
                }
            }
            catch (OperationCanceledException) when (live.Closed.IsCancellationRequested)
            {
                // The last one who looked at this world has left
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"A line in world {live.Id} was not said: {e}");
            }
        }
    }

    private async Task SpeakAsync(LiveWorld live, Speech speech)
    {
        var clients = live.Clients;

        if (clients.Count == 0)
        {
            return;
        }

        var words = speech.Words;
        var isReady = speech.Line.Length > 0;

        if (isReady && live.Read(w => w.Language) is var language && language != "English")
        {
            isReady = false;
            words = await TranslateAsync(live, speech.Line, words, language);
        }

        var who = Cast.Of(speech.Who);
        var targets = MediaTargets.To(clients);
        var options = new PlayOptions { Slot = "speech", Mode = AudioMixMode.Replace };
        var file = $"voices/{speech.Line}.ogg";
        var hasFile = isReady && await app.Files.Private.ExistsAsync(file);

        if (!hasFile && !await MayAsync(live, Costly.Voice))
        {
            await app.SendMessageAsync(CueOf(speech, words, out var seconds), live.Clients);
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            return;
        }

        var playback = hasFile
            ? Audio.Play(targets, await AudioClip.DecodeAsync(await app.Files.Private.ReadBytesAsync(file), "audio/ogg"), options)
            : Audio.Speak(targets, words, new SpeechOptions { Model = Voices, Voice = who.Voice, Instructions = who.VoiceHow }, options);
        live.Playing = playback;

        // The words come up when the voice begins, or without it when it takes too long
        await Task.WhenAny(playback.Started, playback.Completion, Task.Delay(LongestSilence));
        await app.SendMessageAsync(CueOf(speech, words, out var reading), live.Clients);
        var read = Task.Delay(TimeSpan.FromSeconds(reading));
        await Task.WhenAny(playback.Completion, Task.Delay(LongestLine));

        if (playback.Error is { } error)
        {
            // The words are on the screen all the same
            Log.Instance.Warning($"The voice of {who.Name} in world {live.Id} failed: {error.Message}");
            await read;
        }
    }

    /// <param name="seconds">How long it takes to say or read.</param>
    private static SkyCue CueOf(Speech speech, string words, out double seconds)
    {
        seconds = Math.Clamp(words.Split(' ').Length / WordsPerSecond, 1.8, LongestLine.TotalSeconds);
        return new SkyCue { Kind = (int)CueKind.Say, Who = speech.Who, Color = -1, Words = words, Seconds = (float)seconds, Asks = speech.Asks };
    }

    /// <summary>Shows and sounds what just happened.</summary>
    private async Task PlayAsync(LiveWorld live, Cue cue, IReadOnlyList<int> clients)
    {
        if (cue.Kind == CueKind.Say)
        {
            if (Lines.Words(cue.Line) is { } words)
            {
                live.Say(new Speech(cue.Who, words, cue.Line, IsUrgent: true));
            }

            return;
        }

        if (cue.Kind == CueKind.Chat)
        {
            Overhear(live, cue.Who, cue.Other);
        }

        await app.SendMessageAsync(new SkyCue { Kind = (int)cue.Kind, Who = cue.Who, Other = cue.Other, X = cue.At.X, Y = cue.At.Y, Z = cue.At.Z, Color = live.Read(_ => live.ColorOf(cue.God)) }, clients);
    }

    /// <summary>A browser plays nothing before the first press, so whoever asks for something asks again after it.</summary>
    private async Task RepeatAsync(LiveWorld live)
    {
        await Task.Delay(AfterFirstPress);

        if (live.Read(w => w.Prayer is { Words.Length: > 0 } p ? new Speech(p.Who, p.Words, p.Words == Lines.Words(p.Line) ? p.Line : "", Asks: true) : null) is { } again)
        {
            live.Say(again);
        }
    }
}

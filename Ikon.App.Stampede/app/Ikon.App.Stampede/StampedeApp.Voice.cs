/// <summary>The commentator. The rules find what happened, a ready line says it at once, and after a round a language model writes one more line from the rules' numbers.</summary>
public partial class StampedeApp
{
    private static readonly TimeSpan LongestLine = TimeSpan.FromSeconds(9);
    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(6);

    public sealed class Spoken
    {
        [Description("The one line to say aloud")]
        public string Say { get; set; } = "";
    }

    /// <param name="Line">What to say.</param>
    /// <param name="At">When it became news.</param>
    /// <param name="Show">The show it belongs to.</param>
    private sealed record Waiting(Line Line, long At, int Show);

    private readonly Lock _voiceGate = new();
    private readonly SemaphoreSlim _lineWaits = new(0);
    private Waiting? _waiting;
    private Dice _callDice = new((uint)Random.Shared.Next(1, int.MaxValue));

    // The show that is on. Start and End change them holding _gate
    private bool _isVoiced;
    private int _showNumber;
    private int _spoken;
    private int _written;

    private int[] HostScreens()
    {
        lock (_gate)
        {
            var host = _host.Value;
            return [.. app.Clients.Where(c => _pages.GetValueOrDefault(c.SessionId) && c.UserId == host).Select(c => c.SessionId)];
        }
    }

    /// <summary>Puts the ready line for a piece of news on the big screens, and offers it to the voice.</summary>
    /// <param name="sheet">What a language model may know to write one more line, or null when the news gets none.</param>
    private void Call(News news, string? sheet, Truth? truth)
    {
        if (Caller.Ready(news, ref _callDice) is { } line)
        {
            ShowLineAsync(line.Text, isSpoken: false).ObserveInBackground();
            Offer(line);
        }

        if (sheet != null && InRoom)
        {
            int show, round;

            lock (_gate)
            {
                (show, round) = (_showNumber, _show.Round);
            }

            WriteAsync(sheet, truth, show, round).ObserveInBackground();
        }
    }

    private void Offer(Line line)
    {
        lock (_voiceGate)
        {
            // A new line takes the place of the one that waits, unless that one is heavier. The one being said goes on
            if (_waiting != null && _waiting.Line.Weight > line.Weight)
            {
                return;
            }

            _waiting = new Waiting(line, Stopwatch.GetTimestamp(), _showNumber);
        }

        if (_lineWaits.CurrentCount == 0)
        {
            _lineWaits.Release();
        }
    }

    private async Task ShowLineAsync(string text, bool isSpoken)
    {
        var screens = _screens;

        if (screens.Length > 0)
        {
            await app.SendMessageAsync(new HerdCall { Text = text, IsSpoken = isSpoken }, screens);
        }
    }

    /// <summary>Writes a line about the round that ended, and offers it when it holds, has passed the check and is still about the round that is on the screen.</summary>
    private async Task WriteAsync(string sheet, Truth? truth, int show, int round)
    {
        var stop = app.StoppingToken;

        lock (_gate)
        {
            if (!_isVoiced || show != _showNumber || _written >= Allowance.WrittenLines)
            {
                return;
            }

            _written++;
        }

        try
        {
            var written = await Emerge.Run<Spoken>(LLMModel.Grok420NonReasoning, pass =>
            {
                pass.SystemPrompt = Script.Commentator;
                pass.Command = sheet;
            }).AsTask().WaitAsync(LongestWriting, stop);
            var say = written.Say.Trim();

            if (!Caller.Holds(say, sheet, truth))
            {
                Log.Instance.Warning($"A written line in room {RoomTag} was left out, because it said something that the rules did not count");
                return;
            }

            // The line is said aloud to a hall, so it is checked first. A line that is unfit or that nobody could check is not said
            if (await ModerateAsync(say, stop) != true)
            {
                Log.Instance.Warning($"A written line in room {RoomTag} was left out, because it did not pass the check");
                return;
            }

            lock (_gate)
            {
                // The next round has opened or the show has ended meanwhile, and the line is about what is gone
                if (show != _showNumber || round != _show.Round)
                {
                    Log.Instance.Debug($"A written line in room {RoomTag} came after its round and was left out");
                    return;
                }
            }

            await ShowLineAsync(say, isSpoken: false);
            Offer(new Line(say, 3));
            Log.Instance.Debug($"A written line for room {RoomTag} passed its checks");
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            // The ready line has been said, so nothing is missing
            Log.Instance.Warning($"Could not write a line for room {RoomTag}: {e.GetType().Name}");
        }
    }

    /// <summary>Says the lines that wait, one after another, for as long as the room lives.</summary>
    private async Task SpeakAsync()
    {
        var stop = app.StoppingToken;

        while (!stop.IsCancellationRequested)
        {
            await _lineWaits.WaitAsync(stop);
            Waiting? next;

            lock (_voiceGate)
            {
                (next, _waiting) = (_waiting, null);
            }

            if (next == null || Stopwatch.GetElapsedTime(next.At).TotalSeconds > next.Line.Fresh)
            {
                continue;
            }

            lock (_gate)
            {
                // A line of a show that has ended, a show without a voice, or one line too many
                if (!_isVoiced || next.Show != _showNumber || _spoken >= Allowance.SpokenLines)
                {
                    continue;
                }

                _spoken++;
            }

            var screens = HostScreens();

            if (screens.Length == 0)
            {
                continue;
            }

            try
            {
                await ShowLineAsync(next.Line.Text, isSpoken: true);
                var line = Audio.Speak(MediaTargets.To(screens), next.Line.Text, new SpeechOptions
                {
                    Model = SpeechGeneratorModel.Gemini38FlashLiteTts,
                    Voice = "Fenrir",
                    Instructions = Script.VoiceHow,
                });

                if (await line.Completion.WaitAsync(LongestLine, stop) == AudioPlaybackOutcome.Failed)
                {
                    Log.Instance.Warning($"Could not speak a line in room {RoomTag}: {line.Error?.GetType().Name}");
                }
            }
            catch (TimeoutException)
            {
                Log.Instance.Warning($"The commentator of room {RoomTag} talked too long and was cut off");
                Audio.Stop(MediaTargets.To(screens), "speech");
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"Could not speak a line in room {RoomTag}: {e.GetType().Name}");
            }
        }
    }

    /// <summary>Stops the voice at once, when a show is ended.</summary>
    private void Hush()
    {
        lock (_voiceGate)
        {
            _waiting = null;
        }

        var screens = HostScreens();

        if (screens.Length > 0)
        {
            Audio.Stop(MediaTargets.To(screens), "speech");
        }
    }
}

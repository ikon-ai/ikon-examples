/// <summary>The court's own ear on the microphone of whoever it waits for. The page gives what somebody said only when they let go, so somebody who still holds the microphone two seconds after the clock of their turn has run out is heard from here: what they have said so far is written down, checked and put on the record, and the judge moves on.</summary>
public partial class SmallClaimsApp
{
    // Nobody speaks longer than this in one turn
    private static readonly TimeSpan LongestTake = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(5);

    /// <summary>What a page's microphone has sent since it was pressed.</summary>
    private sealed class Held(int client, string userId)
    {
        public int Client { get; } = client;

        public string UserId { get; } = userId;

        public List<float> Samples { get; } = [];
    }

    // The sound of each microphone as its page said it would come. A microphone that is opened again says so only sometimes, so this is kept between presses
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _held = new();

    // Whose microphone the court has closed and heard, so that what their page sends when they let go is not heard twice. Guarded by the gate
    private string? _closedFor;

    private void Listen()
    {
        Audio.AudioInputStreamBeginAsync += args =>
        {
            _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, Math.Max(1, args.ChannelCount));
            return Task.CompletedTask;
        };
        Audio.AudioInputStreamEndAsync += args =>
        {
            _formats.TryRemove((args.ClientSessionId, args.StreamId), out _);
            _held.TryRemove((args.ClientSessionId, args.StreamId), out _);
            return Task.CompletedTask;
        };

        // Only collects: the court reads the next message from any page when this returns
        Audio.AudioInputFrameAsync += args =>
        {
            var key = (args.ClientSessionId, args.StreamId);
            var trial = _trial.Value;

            // A press begins at its first frame, whether or not the microphone said that it opened
            if (args.IsFirst)
            {
                _held.TryRemove(key, out _);

                if (trial.Step is { IsForPerson: true } step && !trial.IsDone && !trial.IsCut && trial.SideOf(args.UserId) == step.Side)
                {
                    _held[key] = new Held(args.ClientSessionId, args.UserId);
                }
            }

            if (_held.TryGetValue(key, out var held))
            {
                var (rate, channels) = _formats.GetValueOrDefault(key, (48000, 1));

                lock (held)
                {
                    if (held.Samples.Count < LongestTake.TotalSeconds * rate * channels)
                    {
                        held.Samples.AddRange(args.Samples);
                    }
                }

                if (args.IsLast)
                {
                    _held.TryRemove(key, out _);
                }
            }

            return Task.CompletedTask;
        };
    }

    /// <summary>The court has closed the microphone of whoever held it past the end of their turn. What it heard so far is written down and goes the way of anything else that is said.</summary>
    private void HearSoFar(string userId)
    {
        if (_held.FirstOrDefault(h => h.Value.UserId == userId) is not { Value: { } held } taken || !_held.TryRemove(taken.Key, out _))
        {
            return;
        }

        float[] samples;

        lock (held)
        {
            samples = [.. held.Samples];
        }

        var (rate, channels) = _formats.GetValueOrDefault(taken.Key, (48000, 1));
        var hint = TalkHint(_trial.Value);

        lock (_gate)
        {
            _closedFor = userId;
        }

        _refusal.SetFor(held.Client, "The judge has heard you. You can let go now.");
        HearSoFarAsync(held.Client, userId, samples, rate, channels, hint).ObserveInBackground();
    }

    private async Task HearSoFarAsync(int client, string userId, float[] samples, int rate, int channels, string hint)
    {
        try
        {
            // This is a second paid reading of the same press, so it is counted as one
            if (samples.Length < rate * channels / 2 || await WhyNotAsync(userId, Costly.Talk) != null)
            {
                NotHeard(client, userId);
                return;
            }

            using var recognizer = new SpeechRecognizer(Listener);
            var said = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = samples, SampleRate = rate, ChannelCount = channels, Prompt = hint }).WaitAsync(LongestListening)).Text ?? "";

            if (Words.Content(said).Count > 0)
            {
                await SubmitAsync(client, userId, said);
            }
            else
            {
                NotHeard(client, userId);
            }
        }
        catch (UserException refused)
        {
            // The court had moved on. Their page says so, in place of "You can let go now", which the attempt has cleared
            _refusal.SetFor(client, refused.Message);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"What user {userId} said before the court closed their microphone in {Place} could not be written down: {e.GetType().Name}");
            NotHeard(client, userId);
        }
    }

    /// <summary>The court has not managed to hear what it closed the microphone on. What their page sends when they let go is taken after all, and they are no longer told that the judge has heard them.</summary>
    private void NotHeard(int client, string userId)
    {
        lock (_gate)
        {
            if (_closedFor == userId)
            {
                _closedFor = null;
            }
        }

        _refusal.SetFor(client, "The judge didn't catch that. Let go of the microphone, and it is heard again if there is time.");
    }
}

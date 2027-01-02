/// <summary>The captain: what he says of his own accord, and what he answers when the crew talks to him.</summary>
public partial class DeepSixApp
{
    private const LLMModel Mind = LLMModel.Claude55Haiku;

    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them. 'ikon model show' says what a model does
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    private const int LongestSaid = 300;

    // An order that an AI has put into the captain's words is said within this many seconds, or never
    private const double WrittenLasts = 25;
    private const double WriteEvery = 14;

    // An answer that comes later than this is about a boat that has moved on
    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(6);

    private static readonly string[] Brushoffs = ["Not now. Mind your station.", "Later. Eyes on your dials.", "Say again when we are out of this."];

    public sealed class CaptainLine
    {
        public string Say { get; set; } = "";
    }

    private readonly ClientReactive<bool> _isTyping = new(false);

    // What is held longer is cut off here, so one press never costs more than this much listening
    private static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(12);

    /// <summary>A press of the button to talk that is held down now.</summary>
    /// <param name="WhyNot">Why nobody listens to it, or null. The day's count is asked when the press begins, and is known by the time it ends.</param>
    private sealed record Held(string UserId, Press Press, Task<string?> WhyNot);

    // A page opens its microphone once and then sends one press after another on it, so the sound's format is kept between presses
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _presses = new();

    // The database is asked at every press, and nobody presses this often to say something
    private readonly Allowance _pressing = new(most: 12, TimeSpan.FromSeconds(30));

    private readonly Allowance _words = new(most: 8, TimeSpan.FromSeconds(40));

    /// <summary>The captain looks at the boat and says what he wants, if anything.</summary>
    private void Command(Boat boat)
    {
        var (order, words, payer) = boat.With(dive =>
        {
            // A person who has gone quiet at their station is called back once
            for (var i = 0; i < 4; i++)
            {
                if (boat.Holders[i] != null && boat.IsIdle((Station)i) && !boat.IsCalled[i] && dive.Time > Boat.IdleSeconds + 5)
                {
                    boat.IsCalled[i] = true;
                    var call = Captain.Remark(Need.IdleHand, (Station)i);
                    boat.Bridge.Said(call, dive.Time, 2);
                    return (call, Captain.Ready(call, Random.Shared), null);
                }
            }

            if (boat.Bridge.Next(dive, s => boat.Holders[(int)s] != null && !boat.IsIdle(s)) is not { } next)
            {
                return (null, "", null);
            }

            // The line that an AI wrote for this order, if the order has not changed since
            if (boat.Written.TryRemove(next.Key, out var written) && dive.Time - written.At < WrittenLasts && Lines.MayBeSaid(written.Words, next, dive))
            {
                return (next, written.Words, written.UserId);
            }

            return ((Order?)next, Captain.Ready(next, Random.Shared), (string?)null);
        });

        if (order != null)
        {
            Say(boat, words, order.To, isReady: payer == null, payer);
        }

        WriteAhead(boat);
    }

    /// <summary>Everybody on the boat reads the line, and hears it.</summary>
    /// <param name="isReady">One of the game's own lines, which is kept as sound and so paid for once.</param>
    private void Say(Boat boat, string words, Station to, bool isReady, string? payer = null)
    {
        var seconds = ReadingTime(words).TotalSeconds;
        Send(boat, new DiveCue { Kind = Boat.CaptainCue, Where = (int)to, Words = words, Seconds = (float)seconds });
        SpeakAsync(Ears(boat), words, isReady ? null : payer ?? "").ObserveInBackground();
    }

    /// <summary>Now and then an AI puts the most pressing order that is not urgent into the captain's own words, ahead of time. Urgent orders are said at once, with a ready line.</summary>
    private void WriteAhead(Boat boat)
    {
        var active = Enumerable.Range(0, 4).Where(i => boat.Holders[i] != null && !boat.IsIdle((Station)i)).Select(i => boat.HolderUsers[i]).FirstOrDefault();
        var order = boat.With(dive => boat.IsWriting || dive.Time - boat.WroteAt < WriteEvery ? null : Captain.Orders(dive).FirstOrDefault(o => o.Urgency <= 8 && !boat.Written.ContainsKey(o.Key)));

        if (active == null || order == null)
        {
            return;
        }

        (boat.IsWriting, boat.WroteAt) = (true, boat.With(d => d.Time));
        WriteAsync(boat, order, active).ObserveInBackground();
    }

    private async Task WriteAsync(Boat boat, Order order, string userId)
    {
        var number = boat.Number;

        try
        {
            var facts = boat.With(Facts.Of) ?? "";
            var ready = Captain.Ready(order, new Random(1));
            var line = await ThinkAsync<CaptainLine>(userId, Script.Order, $"{facts}\nThe order to say now, for {order.To}: {ready}");

            if (line?.Say.Trim() is not { Length: > 0 } say || boat.Number != number)
            {
                return;
            }

            // Checked against the boat as it is now, and again when it is said
            if (!boat.With(dive => Bridge.IsCurrent(order, dive) && Lines.MayBeSaid(say, order, dive)) || !await IsFriendlyAsync(say))
            {
                Log.Instance.Debug($"A written line for {order.Need} in {Place} was dropped");
                return;
            }

            if (boat.Number == number && boat.Crew.Contains(userId))
            {
                boat.Written[order.Key] = (say, boat.With(d => d.Time), userId);
            }
        }
        finally
        {
            if (boat.Number == number)
            {
                boat.IsWriting = false;
            }
        }
    }

    /// <summary>
    /// The app listens to the microphone itself, press by press. A page's stream of sound stays open between presses, so the first and the last frame of a press
    /// are what begins and ends it: each press is counted in the database when it begins, and no sound goes to the recognizer before the count has allowed it.
    /// </summary>
    private void ListenToCrew()
    {
        Audio.AudioInputStreamBeginAsync += async args => _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        Audio.AudioInputFrameAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);

            if (args.IsFirst)
            {
                BeginPress(key, args.ClientContext.UserId);
            }

            if (_presses.TryGetValue(key, out var talk))
            {
                lock (talk.Press)
                {
                    talk.Press.Add(args.Samples);
                }
            }

            if (args.IsLast)
            {
                EndPress(key, isHeard: true);
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);
            _formats.TryRemove(key, out _);
            EndPress(key, isHeard: false);
        };
    }

    private void BeginPress((int Client, string Stream) key, string userId)
    {
        // A press that never ended is dropped, with the count it has cost
        _presses.TryRemove(key, out _);

        if (!_boats.ContainsKey(key.Client) || !_formats.TryGetValue(key, out var format))
        {
            return;
        }

        var whyNot = _pressing.Take(userId, DateTimeOffset.UtcNow) ? WhyNotAsync(userId, Costly.Talk) : Task.FromResult<string?>("The captain can't keep up. Give him a moment.");
        _presses[key] = new Held(userId, new Press(format.Rate, format.Channels, LongestPress), whyNot);

        // The captain goes quiet under somebody who talks to him, for as long as the button is held
        Audio.SetSlotVolume(MediaTargets.To(key.Client), CaptainSlot, QuietVolume(isPressed: true));
    }

    /// <param name="isHeard">False when the page has gone, so that nobody is there to answer.</param>
    private void EndPress((int Client, string Stream) key, bool isHeard)
    {
        if (!_presses.TryRemove(key, out var talk))
        {
            return;
        }

        Audio.SetSlotVolume(MediaTargets.To(key.Client), CaptainSlot, QuietVolume(isPressed: false));

        if (isHeard)
        {
            ListenAsync(key.Client, talk).ObserveInBackground();
        }
    }

    private static float QuietVolume(bool isPressed) => isPressed ? 0.15f : 1;

    /// <summary>A page has left: what it held is forgotten, and its sound goes nowhere.</summary>
    private void DropPresses(int client)
    {
        foreach (var key in _presses.Keys.Where(k => k.Client == client).ToList())
        {
            _presses.TryRemove(key, out _);
        }

        foreach (var key in _formats.Keys.Where(k => k.Client == client).ToList())
        {
            _formats.TryRemove(key, out _);
        }
    }

    /// <summary>Somebody has let go of the button: when the day's count allows it, what they said is written down and the captain hears it.</summary>
    private async Task ListenAsync(int client, Held talk)
    {
        var reason = await talk.WhyNot;
        Log.Instance.Debug($"A press to talk in {Place} ended after {talk.Press.Length.TotalSeconds:0.0} s{(reason == null ? "" : " and was not listened to")}");

        // The page may have been closed while the button was held
        if (app.Clients[client] == null)
        {
            return;
        }

        if (reason != null)
        {
            // Nothing of the voice was sent on, and the person is told why
            _problem.SetFor(client, reason);
            return;
        }

        float[] sound;

        lock (talk.Press)
        {
            if (!talk.Press.IsWorthHearing)
            {
                return;
            }

            sound = talk.Press.Sound();
        }

        string text;

        try
        {
            using var recognizer = new SpeechRecognizer(Recognizer);
            text = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = sound, SampleRate = talk.Press.Rate, ChannelCount = talk.Press.Channels, Language = "en" }).WaitAsync(LongestListening)).Text ?? "";
        }
        catch (Exception e)
        {
            // The person can say it again or type it. Their press stays counted, so a recognizer that fails cannot be pressed for nothing all day
            Log.Instance.Warning($"A press to talk of user {talk.UserId} in {Place} was not written down: {e.GetType().Name}");
            _problem.SetFor(client, "The captain didn't catch that. Say it again, or type it.");
            return;
        }

        // Noise comes back as a note in brackets, such as "(coughs)"
        var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();

        if (words.Any(char.IsLetterOrDigit))
        {
            await HearAsync(client, talk.UserId, words);
        }
    }

    private async Task TypeAsync(string words)
    {
        if (words.Trim() is { Length: > 0 } said)
        {
            await HearAsync(ReactiveScope.ClientId, ReactiveScope.UserId, said);
        }
    }

    /// <summary>Somebody has said or typed something to the captain.</summary>
    private async Task HearAsync(int client, string userId, string said)
    {
        if (!_boats.TryGetValue(client, out var boat) || boat.Dive is not { Ending: Ending.None })
        {
            return;
        }

        said = (said.Length > LongestSaid ? said[..LongestSaid] : said).Replace('«', '"').Replace('»', '"');

        if (!_words.Take(userId, DateTimeOffset.UtcNow))
        {
            _problem.SetFor(client, "The captain can't keep up. Give him a moment.");
            return;
        }

        // One answer at a time: the captain has one mouth
        if (boat.IsAnswering)
        {
            _problem.SetFor(client, "The captain is answering somebody else. Say it again in a moment.");
            return;
        }

        boat.IsAnswering = true;
        var number = boat.Number;

        try
        {
            var station = Array.IndexOf(boat.Holders, client);
            var who = station >= 0 ? $"The crew member at {(Station)station}" : "A crew member who stands at no station";
            var (facts, told) = boat.With(dive => (Facts.Of(dive), Lines.NumbersOf(dive)));
            var asked = Stopwatch.StartNew();
            var line = await ThinkAsync<CaptainLine>(userId, Script.Answer, $"{facts}\n{who} says to you: «{said}»");
            var say = line?.Say.Trim() ?? "";
            var fault = say.Length == 0 ? "nothing came" : asked.Elapsed >= LongestThought ? "too late" : !boat.With(dive => Lines.MayBeSaid(say, null, dive, told)) ? "against the rules for his lines" : !await IsFriendlyAsync(say) ? "not passed by the safety check" : null;
            var isGood = fault == null;

            // The dive may have ended or begun again while he thought, and the person may have left
            if (boat.Number != number || boat.Dive is not { Ending: Ending.None } || !_boats.ContainsKey(client))
            {
                return;
            }

            Log.Instance.Debug($"The captain answered in {Place} after {asked.ElapsedMilliseconds} ms with {(isGood ? "his own words" : $"a ready line ({fault})")}");
            var words = isGood ? say : Brushoffs[Random.Shared.Next(Brushoffs.Length)];
            boat.With(dive =>
            {
                boat.Bridge.Said(null, dive.Time, ReadingTime(words).TotalSeconds);
                return true;
            });
            // Without a station the line has no station's colour: the pages draw any other number plain
            Say(boat, words, (Station)station, isReady: !isGood, payer: userId);
        }
        finally
        {
            if (boat.Number == number)
            {
                boat.IsAnswering = false;
            }
        }
    }

    /// <returns>What the AI makes of it, or null when it fails, takes too long or has thought enough for today. The dive goes on without it.</returns>
    private async Task<T?> ThinkAsync<T>(string userId, string guide, string about) where T : class
    {
        if (await WhyNotAsync(userId, Costly.Thought) != null)
        {
            return null;
        }

        try
        {
            async Task<T> Think() => await Emerge.Run<T>(Mind, pass =>
            {
                pass.SystemPrompt = guide;
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestThought;
            });

            // The model's own limit does not count the time it takes to connect
            return await Think().WaitAsync(LongestThought);
        }
        catch (Exception e)
        {
            // Every caller has ready words for this
            Log.Instance.Warning($"No {typeof(T).Name} in {Place}: {e.GetType().Name}");
            return null;
        }
    }

    /// <returns>False also when it could not be checked. What nobody could check is not said.</returns>
    private async Task<bool> IsFriendlyAsync(string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestThought);
                return Friendly.MayShow(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check a line in {Place} failed: {e.GetType().Name}");
            }
        }

        return false;
    }
}

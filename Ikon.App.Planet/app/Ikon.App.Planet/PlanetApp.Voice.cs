using Planet.Feeds;
using Planet.Fusion;
using Planet.Gibs;
using Planet.Rooms;
using Planet.Voice;

public partial class PlanetApp
{
    // The interpretation started while the speaker was still talking, keyed by the turn it belongs
    // to. When the turn is confirmed with the same id the answer is usually already here, which is
    // what makes the camera start moving on the last syllable rather than a second after it.
    //
    // Guarded because it is written from the speculative handler and taken from the recognised one,
    // and a nullable tuple is wider than a word — an unguarded read could pair one turn's id with
    // another turn's work.
    private readonly object _speculativeLock = new();
    private (int TurnId, Task<VoiceCommand> Work)? _speculative;

    // The utterance currently being generated, and the words it is made of.
    //
    // The first is what barge-in cancels. The second is what tells a turn apart from an echo of the
    // narration, since the microphone stays open right through it.
    private readonly object _speechLock = new();
    private CancellationTokenSource? _utterance;
    private string _spoken = "";

    // The microphones that are open, by page: the stream to close, whose it is, and when it last
    // heard an instruction.
    private sealed record OpenMic(string StreamId, string UserId, DateTimeOffset UsefulUtc);

    private readonly ConcurrentDictionary<int, OpenMic> _mics = new();

    // Requests are capped by the text field in the browser, and here for whoever sends without one.
    private const int LongestRequest = 300;

    private string RestingState => _mics.IsEmpty ? "off" : "idle";

    internal async Task OnMicOpened(MediaCaptureEvent e)
    {
        if (e.ClientSessionId is not { } client)
        {
            return;
        }

        var userId = e.UserId ?? "";

        _mics[client] = new OpenMic(e.StreamId, userId, DateTimeOffset.UtcNow);
        _micOn.SetFor(client, true);
        _voiceState.Value = "idle";

        // A turn is counted only once it is written down. Somebody whose day is used up gets no
        // microphone, or every reopening would have one more turn written down.
        if (await WhyNoMoreAsync(userId, Costly.Hear) is { } why)
        {
            await CloseMicAsync(client, why);
        }
    }

    internal async Task OnMicClosed(MediaCaptureEvent e)
    {
        if (e.ClientSessionId is { } client)
        {
            ForgetMic(client);
        }

        await Task.CompletedTask;
    }

    private void ForgetMic(int client)
    {
        _mics.TryRemove(client, out _);

        if (app.Clients[client] != null)
        {
            _micOn.SetFor(client, false);
        }

        if (_voiceState.Value is "idle" or "off" or "listening")
        {
            _voiceState.Value = RestingState;
        }
    }

    // Closes a microphone from the server: one that was left open, or whose owner has used up the day.
    private async Task CloseMicAsync(int client, string note)
    {
        if (!_mics.TryGetValue(client, out var mic))
        {
            return;
        }

        ForgetMic(client);
        _ownNote.SetFor(mic.UserId, note);

        try
        {
            await ClientFunctions.StopCaptureAsync(mic.StreamId, client);
        }
        catch (Exception ex)
        {
            // The page has gone, or closed the stream itself a moment ago. Either way nothing is listening.
            Log.Instance.Debug($"A microphone in room {Short.Hash(Room)} was already closed: {ex.GetType().Name}");
        }
    }

    // A microphone that heard no instruction for a while is closed, so a forgotten one does not go
    // on writing down the room.
    private async Task CloseForgottenMicsAsync()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var (client, mic) in _mics)
        {
            if (MicRules.IsForgotten(mic.UsefulUtc, now))
            {
                await CloseMicAsync(client, MicRules.ClosedLine);
            }
        }
    }

    private void SetUpVoice()
    {
        // The microphone stays open while the app speaks, so it can be interrupted. What it hears itself
        // say is dropped by SelfHearing.
        Audio.UseTurnDetection(
            SpeechRecognizerModel.WhisperLarge3Turbo,
            language: "en-US",
            config: new TurnDetectorConfig
            {
                // Longer than the default 600 ms, because people pause to look at the map mid-sentence.
                // Not much longer, or a turn stays open across the app's own narration.
                TurnEndSilence = TimeSpan.FromMilliseconds(800),
            },
            speculative: true,
            pauseWhileAppSpeaking: false);

        Audio.TurnStartedAsync += async args =>
        {
            _voiceState.Value = "listening";
            await Task.CompletedTask;
        };

        Audio.TurnSpeculativeAsync += async args =>
        {
            if (IsOwnVoice(args.Text))
            {
                StopListening();
                return;
            }

            // Nothing that was heard is shown yet: it may be talk in the room and not meant for the app.
            _voiceState.Value = "thinking";

            var work = InterpretAsync(args.UserId, args.Text, args.CancellationToken);

            lock (_speculativeLock)
            {
                _speculative = (args.TurnId, work);
            }

            // The earliest honest moment to stop talking. Not when sound arrives — the room is
            // allowed to cough, and a wall that flinches at every noise is worse than one that
            // talks over you — but the instant the words turn out to be an instruction, which is
            // usually while the speaker is still finishing it.
            _ = HushIfCommandAsync(work);

            await Task.CompletedTask;
        };

        Audio.SpeechRecognizedAsync += OnSpeechRecognisedAsync;

        Audio.SpeechNotRecognizedAsync += async args =>
        {
            _voiceState.Value = RestingState;
            await Task.CompletedTask;
        };
    }

    private async Task OnSpeechRecognisedAsync(SpeechRecognizedEventArgs args)
    {
        if (IsOwnVoice(args.Text))
        {
            StopListening();
            return;
        }

        if (await WhyNotAsync(args.UserId, Costly.Hear) is { } why)
        {
            await CloseMicAsync(args.ClientSessionId, why);
            StopListening();
            return;
        }

        var acted = await RunAsync(args.UserId, args.Text, () => ClaimSpeculativeAsync(args.UserId, args.TurnId, args.Text));

        if (acted && _mics.TryGetValue(args.ClientSessionId, out var mic))
        {
            _mics[args.ClientSessionId] = mic with { UsefulUtc = DateTimeOffset.UtcNow };
        }

        // That was the day's last turn: the microphone closes now, not after one more was written down.
        if (await WhyNoMoreAsync(args.UserId, Costly.Hear) is { } last)
        {
            await CloseMicAsync(args.ClientSessionId, last);
        }
    }

    // The turn is over and nothing came of it: it was the app's own voice, or its speaker has used up
    // the day. Left at "listening" or "thinking", the globe would not move again by itself.
    private void StopListening()
    {
        lock (_speechLock)
        {
            _voiceState.Value = _utterance != null ? "speaking" : RestingState;
        }
    }

    // The same sentence typed or tapped instead of spoken.
    private async Task AskAsync(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var userId = ReactiveScope.UserId;

            await RunAsync(userId, text, () => InterpretAsync(userId, Clip(text), CancellationToken.None));
        }
    }

    private static string Clip(string text)
    {
        var trimmed = text.Trim();

        return trimmed.Length <= LongestRequest ? trimmed : trimmed[..LongestRequest];
    }

    // True when the words were an instruction and the room acted on it.
    private async Task<bool> RunAsync(string userId, string text, Func<Task<VoiceCommand>> interpret)
    {
        var words = Clip(text);
        var room = new RoomSide(this);

        _voiceState.Value = "thinking";
        LastInteractionUtc = DateTimeOffset.UtcNow;

        try
        {
            return await new Exchange(room).RunAsync(userId, words, interpret);
        }
        catch (OperationCanceledException)
        {
            // The speaker carried on, so this turn was superseded.
            return false;
        }
        catch (Exception ex)
        {
            // The words stay out of the log: only the person who said them is told.
            Log.Instance.Warning($"A request in room {Short.Hash(Room)} failed: {ex.GetType().Name}: {ex.StackTrace}");

            if (!room.IsForgotten)
            {
                _ownWords.SetFor(userId, words);
                _ownNote.SetFor(userId, "Something went wrong. Try again");
            }

            return false;
        }
        finally
        {
            lock (_speechLock)
            {
                if (_utterance == null)
                {
                    _voiceState.Value = RestingState;
                }
            }
        }
    }

    // What Exchange may do to the room. A class of its own, so none of it is a public method of the app.
    private sealed class RoomSide(PlanetApp planet) : Exchange.IRoom
    {
        private readonly int _forgetsAtStart = Volatile.Read(ref planet._forgets);

        public bool IsForgotten => Volatile.Read(ref planet._forgets) != _forgetsAtStart;

        public void ShowToAsker(string userId, string words, string note)
        {
            planet._ownWords.SetFor(userId, words);
            planet._ownNote.SetFor(userId, note);
        }

        public void ShowToRoom(string userId, string words)
        {
            planet.ClearWords();
            planet._lastUtterance.Value = words;
        }

        public Task<Fit> CheckAsync(string words)
        {
            return Guard.CheckAsync(words);
        }

        public async Task ActAsync(string userId, VoiceCommand command)
        {
            await planet.ExecuteAsync(userId, command);

            if (IsForgotten)
            {
                return;
            }

            // Recorded after acting, so the thread carries what was done rather than what was asked:
            // the two differ whenever a place could not be found or a layer was substituted.
            planet._recentTurns.Add(planet._lastUtterance.Value, planet.DescribeAction(command), DateTimeOffset.UtcNow);
        }

        public async Task<LookupResult?> LookUpAsync(string userId, string question)
        {
            if (await planet.WhyNotAsync(userId, Costly.Look) is { } why)
            {
                throw new UsedUpException(why);
            }

            planet.Hush();
            planet._voiceState.Value = "thinking";
            planet._lastReply.Value = "Looking it up";

            return await Lookup.AskAsync(question, DateTimeOffset.UtcNow, CancellationToken.None);
        }

        public async Task AnswerAsync(string userId, string question, LookupResult found)
        {
            await planet.ShowLookupAsync(userId, question, found);

            if (IsForgotten)
            {
                return;
            }

            planet._recentTurns.Add(planet._lastUtterance.Value, $"looked it up and said “{Shorten(found.Answer)}”", DateTimeOffset.UtcNow);
        }

        public Task SayAsync(string userId, string line)
        {
            return planet.SayAsync(userId, line);
        }
    }

    private async Task<VoiceCommand> ClaimSpeculativeAsync(string userId, int turnId, string text)
    {
        (int TurnId, Task<VoiceCommand> Work)? pending;

        lock (_speculativeLock)
        {
            pending = _speculative;
            _speculative = null;
        }

        if (pending is { } speculative && speculative.TurnId == turnId)
        {
            try
            {
                return await speculative.Work;
            }
            catch (OperationCanceledException)
            {
                // The speculative pass was cancelled because speech resumed, but this turn has since
                // been confirmed — so interpret the confirmed text rather than dropping the turn.
            }
        }

        return await InterpretAsync(userId, text, CancellationToken.None);
    }

    // Every sentence a model reads is counted for whoever said it, the early reading of a spoken turn
    // too. The commands matched in code cost nothing and are not counted.
    private async Task<VoiceCommand> InterpretAsync(string userId, string utterance, CancellationToken cancellationToken)
    {
        var words = Clip(utterance);

        if (CommandInterpreter.FastPath(words) is { } fast)
        {
            return fast;
        }

        if (words.Length < 3)
        {
            return VoiceCommand.Nothing;
        }

        if (await WhyNotAsync(userId, Costly.Ask) is { } why)
        {
            throw new UsedUpException(why);
        }

        var frame = ActiveFrame;

        return await CommandInterpreter.InterpretAsync(words, new VoiceContext
        {
            Viewport = _viewport.Value,
            Layer = ActiveLayer,
            ImageryWhen = frame.SpokenAge,
            Watchlist = _briefings.Select(b => $"{b.Headline} — {b.Where}").ToArray(),
            CurrentBriefing = _shown.Value is { } focused ? $"{focused.Headline}. {focused.Synthesis}" : null,
            Recent = _recentTurns.Lines(DateTimeOffset.UtcNow),
            LookingAt = Gazetteer.Describe(_viewport.Value.Latitude, _viewport.Value.Longitude),
        }, cancellationToken);
    }

    private async Task ExecuteAsync(string userId, VoiceCommand command)
    {
        // Stops the app's speech, because the app chose it before this instruction came.
        Hush();

        switch (command.Intent)
        {
            case VoiceIntent.ZoomIn:
            case VoiceIntent.ZoomOut:
                await ZoomAsync(userId, command);
                return;

            case VoiceIntent.Pan:
                await PanAsync(userId, command);
                return;

            case VoiceIntent.GoToPlace:
                await GoToPlaceAsync(userId, command);
                return;

            case VoiceIntent.FocusBriefing:
                await FocusByNameAsync(userId, command);
                return;

            case VoiceIntent.NextBriefing:
                await StepBriefingAsync(userId, 1);
                return;

            case VoiceIntent.PreviousBriefing:
                await StepBriefingAsync(userId, -1);
                return;

            case VoiceIntent.SetLayer:
                await SetLayerAsync(userId, command);
                return;

            case VoiceIntent.SetTime:
                await SetTimeAsync(userId, command);
                return;

            case VoiceIntent.SetFocus:
                await SetFocusAsync(userId, command);
                return;

            case VoiceIntent.ListWatchlist:
                await SayWatchlistAsync(userId);
                return;

            case VoiceIntent.HoldAmbient:
                _ambient.Value = false;
                await SayAsync(userId, "Holding here");
                return;

            case VoiceIntent.ResumeAmbient:
                _ambient.Value = true;
                await SayAsync(userId, "Carrying on");
                return;

            case VoiceIntent.Quiet:
                // Said before the flag takes effect, so the room hears the acknowledgement it asked
                // for and nothing after it.
                await SayAsync(userId, "Going quiet");
                _narration.Value = false;
                return;

            case VoiceIntent.Answer:
                await SayAsync(userId, command.Reply ?? "I do not have that");
                return;

            case VoiceIntent.Research:
                // A question to look up is answered by Exchange. Only one without words comes here.
                await SayAsync(userId, "I did not catch the question");
                return;
        }
    }

    private async Task ZoomAsync(string userId, VoiceCommand command)
    {
        var current = _viewport.Value;
        var step = Camera.ZoomStep(command.Magnitude) * (command.Intent == VoiceIntent.ZoomIn ? 1 : -1);
        var (zoom, clamped) = Camera.Zoom(current, step, ActiveLayer);

        MoveCamera(current.Latitude, current.Longitude, zoom, seconds: 1.4);

        if (!clamped)
        {
            return;
        }

        // Saying nothing here is the failure people report as "it ignored me". The imagery genuinely
        // stops, and naming the resolution is what turns a dead control into an answer.
        await SayAsync(userId, command.Intent == VoiceIntent.ZoomIn
            ? $"That is as close as {ActiveLayer.Title} goes"
            : "That is the whole planet");
    }

    private async Task PanAsync(string userId, VoiceCommand command)
    {
        if (command.Direction == PanDirection.None)
        {
            return;
        }

        var current = _viewport.Value;
        var (latitude, longitude) = Camera.Pan(current, command.Direction, command.Magnitude);

        MoveCamera(latitude, longitude, current.Zoom, seconds: 1.6);
        await Task.CompletedTask;
    }

    private async Task GoToPlaceAsync(string userId, VoiceCommand command)
    {
        if (command.Latitude is not { } latitude || command.Longitude is not { } longitude)
        {
            return;
        }

        var span = command.SpanKilometres ?? 600;

        // Flying somewhere a geostationary layer cannot see arrives at the right coordinates over a
        // black frame. The layer changes before the camera does, for the same reason it does when a
        // briefing is focused: MoveCamera clamps against whichever layer is active when it runs.
        if (!ActiveLayer.Covers(latitude, longitude))
        {
            var visible = GibsCatalog.BaseLayers.FirstOrDefault(l => l.Category == ActiveLayer.Category && l.Covers(latitude, longitude))
                          ?? GibsCatalog.Default;

            _baseLayerId.Value = visible.Id;
        }

        MoveCamera(latitude, longitude, Camera.ZoomForSpan(span, latitude), seconds: 2.4);

        // If something on the watchlist is inside the shot, say so — that is the answer to the
        // question they were really asking when they said "show me the Baltic".
        var here = _briefings
            .Where(b => Camera.DistanceKilometres(latitude, longitude, b.Latitude, b.Longitude) < span / 2)
            .OrderByDescending(b => b.Priority)
            .FirstOrDefault();

        if (here != null)
        {
            ClearAsked();
            _shown.Value = here;
            await NarrateAsync(userId, here);
            return;
        }

        var frame = ActiveFrame;
        var place = command.Place ?? "There";

        ShowAsked(place, "", "");
        await SpeakAsync(userId, $"{place}. {frame.Label}");
    }

    private async Task FocusByNameAsync(string userId, VoiceCommand command)
    {
        var query = command.BriefingQuery ?? command.Place;

        if (string.IsNullOrWhiteSpace(query))
        {
            await StepBriefingAsync(userId, 1);
            return;
        }

        var match = _briefings.FirstOrDefault(b =>
            b.Headline.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            b.Where.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            query.Contains(b.Where, StringComparison.OrdinalIgnoreCase));

        if (match == null)
        {
            await SayAsync(userId, $"I have no story about {query}");
            return;
        }

        FocusBriefing(match, close: true);
        await NarrateAsync(userId, match);
    }

    private async Task StepBriefingAsync(string userId, int delta)
    {
        if (_briefings.Count == 0)
        {
            await SayAsync(userId, "No stories yet");
            return;
        }

        var current = _briefings.ToList().FindIndex(b => b.Id == _shown.Value?.Id);
        var briefing = _briefings[Math.Max(0, current + delta + _briefings.Count) % _briefings.Count];

        LastInteractionUtc = DateTimeOffset.UtcNow;
        FocusBriefing(briefing, close: true);
        await NarrateAsync(userId, briefing);
    }

    private async Task SetLayerAsync(string userId, VoiceCommand command)
    {
        var layer = GibsCatalog.MatchSpoken(command.LayerQuery ?? "");

        if (layer == null)
        {
            await SayAsync(userId, "I do not have that view");
            return;
        }

        if (layer.IsOverlay)
        {
            _overlayIds.Remove(layer.Id);

            if (!command.Off)
            {
                _overlayIds.Add(layer.Id);
            }

            await SayAsync(userId, command.Off ? $"{layer.Title} off" : $"{layer.Title} on");
            return;
        }

        // "Night lights over Europe" is both a kind of imagery and a place to look.
        if (command.Latitude is { } latitude && command.Longitude is { } longitude && layer.Covers(latitude, longitude))
        {
            _baseLayerId.Value = layer.Id;
            ShowAsked(command.Place ?? layer.Title, "", "");
            MoveCamera(latitude, longitude, Camera.ZoomForSpan(command.SpanKilometres ?? 1500, latitude), seconds: 2.4);
            await SpeakAsync(userId, ActiveFrame.Label);
            return;
        }

        var applied = ApplyBaseLayer(layer);
        var frame = ActiveFrame;

        if (applied.Id != layer.Id)
        {
            // If the imagery changed without a word, the app would seem to have ignored the instruction.
            await SayAsync(userId, $"{layer.Title} cannot see where we are looking, so this is {frame.Label}");
            return;
        }

        await SpeakAsync(userId, frame.Label);
    }

    private async Task SetTimeAsync(string userId, VoiceCommand command)
    {
        var days = command.DaysBack ?? 0;
        _daysBack.Value = days;

        var frame = ActiveFrame;
        await SpeakAsync(userId, frame.Label);
    }

    private async Task SetFocusAsync(string userId, VoiceCommand command)
    {
        ApplyFocus(command.Focus, command.Topic);

        var topic = _focusTopic.Value;
        var focus = _focus.Value;

        if (!string.IsNullOrWhiteSpace(topic))
        {
            await SayAsync(userId, $"Following {topic}. New stories about it will come first");
            return;
        }

        await SayAsync(userId, focus == WatchFocus.Everything
            ? "Showing everything"
            : $"Only {WatchFocusRules.Label(focus).ToLowerInvariant()}");
    }

    // The answer to a question that was looked up and has passed the check.
    private async Task ShowLookupAsync(string userId, string question, LookupResult found)
    {
        // The camera follows the answer, because this is a map before it is an assistant.
        if (found.Latitude is { } latitude && found.Longitude is { } longitude)
        {
            var span = found.SpanKilometres ?? 40;

            if (!ActiveLayer.Covers(latitude, longitude))
            {
                _baseLayerId.Value = GibsCatalog.BaseLayers.FirstOrDefault(l => l.Category == ActiveLayer.Category && l.Covers(latitude, longitude))?.Id
                                     ?? GibsCatalog.Default.Id;
            }

            MoveCamera(latitude, longitude, Camera.ZoomForSpan(span, latitude), seconds: 2.4);
        }

        _lastReply.Value = "";
        ShowAsked(Shorten(question), found.Place ?? "", found.Answer);
        _lookupSources.ReplaceAll(found.Publishers);

        await SpeakAsync(userId, found.Answer);
    }

    private async Task SayWatchlistAsync(string userId)
    {
        if (_briefings.Count == 0)
        {
            await SayAsync(userId, "Nothing yet, still looking");
            return;
        }

        var top = _briefings.Take(4).Select(b => $"{b.Headline}, {b.Where}");
        await SayAsync(userId, $"{_briefings.Count} stories. {string.Join(". ", top)}");
    }

    // Only the story: how it is sourced is on screen for anyone who wants it.
    private Task NarrateAsync(string userId, Briefing briefing)
    {
        return SpeakAsync(userId, $"{briefing.Where}. {briefing.Synthesis}");
    }

    // Azure keeps no lines and trains on none. The lines can repeat what a visitor said, so the route
    // is named here and never left to the platform's default.
    private static readonly SpeechOptions WallVoice = new()
    {
        Model = SpeechGeneratorModel.AzureSpeechService,
        Voice = "en-US-AvaMultilingualNeural",
    };

    // Said and shown.
    private Task SayAsync(string userId, string text)
    {
        _lastReply.Value = text;
        return SpeakAsync(userId, text);
    }

    // Said only, because the caption already shows it. One utterance at a time: Speak replaces whatever
    // was speaking, which is what makes interrupting it work.
    //
    // Counted for whoever asked for it. When their day is used up the line stays on screen, unspoken.
    private async Task SpeakAsync(string userId, string text)
    {
        if (!_narration.Value || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (await WhyNotAsync(userId, Costly.Say) is { } why)
        {
            _ownNote.SetFor(userId, why);
            return;
        }

        var utterance = new CancellationTokenSource();

        lock (_speechLock)
        {
            _utterance = utterance;
            _spoken = text;
        }

        _voiceState.Value = "speaking";

        try
        {
            var playback = Audio.Speak(MediaTargets.Everyone, text, WallVoice);
            _ = WarnIfSpeechFailedAsync(playback);

            // A cancel before the sentence starts playing is an interruption on purpose: somebody
            // said something newer than this sentence.
            using (utterance.Token.Register(() => playback.Stop()))
            {
                await playback.Started;
            }
        }
        finally
        {
            lock (_speechLock)
            {
                if (ReferenceEquals(_utterance, utterance))
                {
                    _utterance = null;
                }
            }

            utterance.Dispose();
            _voiceState.Value = RestingState;
        }
    }

    private static async Task WarnIfSpeechFailedAsync(AudioPlayback playback)
    {
        if (await playback.Completion == AudioPlaybackOutcome.Failed)
        {
            // The briefing is on screen either way; losing the voice is a degraded wall, not a
            // broken one, and there is nobody at a keyboard to tell about it.
            Log.Instance.Warning($"Speech generation failed: {playback.Error?.GetType().Name}");
        }
    }

    // Stop talking, now. Cancels the sentence if it has not started playing and fades the speech
    // slot if it has: SayAsync returns when the utterance starts rather than when it has been
    // heard, so most of a briefing is playing out with nothing left to cancel.
    private void Hush()
    {
        lock (_speechLock)
        {
            // Disposal happens outside this lock and only after the field has been cleared, so a
            // reference read here is always live.
            _utterance?.Cancel();
            _spoken = "";
        }

        Audio.Stop(MediaTargets.Everyone, "speech");
    }

    private async Task HushIfCommandAsync(Task<VoiceCommand> work)
    {
        try
        {
            if ((await work).Intent != VoiceIntent.None)
            {
                Hush();
            }
        }
        catch (OperationCanceledException)
        {
            // The speaker carried on, so this reading was superseded. Whatever replaces it decides
            // for itself whether to interrupt.
        }
        catch (Exception ex)
        {
            // Only the early stop is lost. The confirmed turn interprets the same words again and
            // reports its own failure.
            Log.Instance.Debug($"Speculative interpretation failed: {ex.GetType().Name}");
        }
    }

    private string DescribeAction(VoiceCommand command)
    {
        var reply = _lastReply.Value;
        var said = string.IsNullOrWhiteSpace(reply) ? "" : $" and said “{Shorten(reply)}”";

        return command.Intent switch
        {
            VoiceIntent.None => "did not take it as an instruction",
            VoiceIntent.GoToPlace => $"went to {command.Place ?? "there"}{said}",
            VoiceIntent.Research => $"looked it up{said}",
            VoiceIntent.SetLayer => $"changed the imagery{said}",
            VoiceIntent.SetFocus => $"changed what it is watching{said}",
            _ => $"{command.Intent.ToString().ToLowerInvariant()}{said}",
        };
    }

    private static string Shorten(string text)
    {
        return text.Length <= 120 ? text : text[..120] + "…";
    }

    private bool IsOwnVoice(string text)
    {
        lock (_speechLock)
        {
            return SelfHearing.IsEcho(text, _spoken);
        }
    }
}

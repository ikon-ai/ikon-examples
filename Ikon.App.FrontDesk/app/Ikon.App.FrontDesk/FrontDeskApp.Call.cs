/// <summary>A line on the screen: what was said, or what the receptionist did.</summary>
public sealed record Caption(CaptionKind Kind, string Text);

public enum CaptionKind
{
    Caller,
    Desk,
    Done,
}

/// <summary>One call: from pressing Call to what the desk remembers afterwards.</summary>
public partial class FrontDeskApp
{
    private static readonly TimeSpan LongestCall = TimeSpan.FromMinutes(10);

    private sealed record Talk(PageCall Call, PageLine Line, VoiceConversation Conversation, int ClientSessionId, int Began);

    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _microphones = new();
    private readonly Lock _callLock = new();
    private Talk? _talk;

    // The pages that were closed. A handful for one person, and gone with the instance
    private readonly HashSet<int> _left = [];

    private readonly Reactive<int?> _caller = new(null);
    private readonly Reactive<bool> _talking = new(false);
    private readonly Reactive<IReadOnlyList<Caption>> _captions = new([]);

    // A new value puts a new button on the page, which lets go of the microphone when the receptionist hangs up
    private readonly Reactive<int> _callNumber = new(0);

    private void ListenToMicrophones()
    {
        Audio.AudioInputStreamBeginAsync += async args => _microphones[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);
        Audio.AudioInputStreamEndAsync += async args => _microphones.TryRemove((args.ClientSessionId, args.StreamId), out _);

        Audio.AudioInputFrameAsync += async args =>
        {
            if (_talk is { } talk && talk.ClientSessionId == args.ClientSessionId && _microphones.TryGetValue((args.ClientSessionId, args.StreamId), out var microphone))
            {
                talk.Call.Hear(args.Samples, microphone.Rate, microphone.Channels);
            }
        };
    }

    /// <summary>
    /// Starts a call from a page, unless the person is already on one. A new call takes its first minute from the person's day.
    /// Null when the page was closed while the minute was counted.
    /// </summary>
    private async Task<Talk?> CallAsync(int clientSessionId)
    {
        if (_talk == null && await UseMinuteAsync() is { } reason)
        {
            // A new button, so that the microphone this press opened closes again
            _callNumber.Value++;
            throw new UserException(reason);
        }

        Talk talk;

        lock (_callLock)
        {
            switch (CallRules.For(clientSessionId, _talk?.ClientSessionId, _left.Contains(clientSessionId)))
            {
                case Ring.Same:
                    return _talk;
                case Ring.Elsewhere:
                    throw new UserException("You are already on a call on another screen.");
                case Ring.Gone:
                    return null;
            }

            var began = _deletions.Count;
            var language = LanguageOf(Me.Language);
            var agent = new Reception(_hotel, language, Me.Memory, change => Booked(began, change)).Agent;
            var call = new PageCall(Audio, clientSessionId);
            var line = new PageLine(call, new PhoneLine(call, agent, CallTuning.For(agent)), new PageVoice(call, agent.Language));

            // Held by this app and not by app.Voice, which has no way to give a conversation its judge
            talk = _talk = new Talk(call, line, new VoiceConversation(line, agent) { Judge = new PauseJudge() }, clientSessionId, began);
        }

        _captions.Value = [];
        _caller.Value = clientSessionId;
        Task.Run(() => FollowAsync(talk)).ObserveInBackground();
        return talk;
    }

    /// <summary>A change of the bookings that a call asks for. A call from before the person deleted their data changes nothing.</summary>
    private string Booked(int began, Func<string> change)
    {
        var done = "";
        return _deletions.IfNoneSince(began, () => done = change()) ? done : throw new HotelException("The call has ended, and nothing was changed.");
    }

    /// <summary>The page was closed, and its call ends. The lock makes a call that is just beginning see it.</summary>
    private void Leave(int clientSessionId)
    {
        lock (_callLock)
        {
            _left.Add(clientSessionId);
        }

        HangUp(clientSessionId);
    }

    private void HangUp(int clientSessionId)
    {
        if (_talk is { } talk && talk.ClientSessionId == clientSessionId)
        {
            talk.Call.End();
        }
    }

    private async Task FollowAsync(Talk talk)
    {
        await using var work = await app.BackgroundWork.StartAsync(LongestCall + TimeSpan.FromMinutes(2), "call");
        using var longest = new CancellationTokenSource(LongestCall);
        await using var tooLong = longest.Token.Register(talk.Call.End);

        // The conversation takes seconds to finish its last turn, and the person who hung up shouldn't wait for it
        await using var ended = talk.Call.Ended.Register(Finish);
        CountMinutesAsync(talk).ObserveInBackground();
        var done = new List<(DateTime At, Caption Caption)>();

        // A conversation that could not begin tells nobody, so this stops waiting for what happens on it
        using var broken = new CancellationTokenSource();
        var held = HoldAsync(talk, broken);

        try
        {
            await foreach (var happened in talk.Conversation.WithCancellation(broken.Token))
            {
                switch (happened)
                {
                    case ToolCalled { Refused: false } tool when DoneBy(tool) is { } text:
                        done.Add((tool.AtUtc, new Caption(CaptionKind.Done, text)));
                        break;
                    case Snapshot { State: var state } when _talk == talk:
                        _captions.Value = Captions(state, done);
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (broken.IsCancellationRequested)
        {
            // Said by HoldAsync
        }
        finally
        {
            talk.Call.End();
            await held;
        }

        if (broken.IsCancellationRequested)
        {
            return;
        }

        await RememberAsync(await talk.Conversation, talk.Began);
    }

    private static async Task HoldAsync(Talk talk, CancellationTokenSource broken)
    {
        try
        {
            // Off the thread that follows the call
            await Task.Yield();
            await talk.Conversation.RunAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            // RunAsync ends an ordinary call itself, however it went. Only a call that could not begin comes here
            Log.Instance.Warning($"Call {talk.Call.CallId} could not be held: {e.GetType().Name}");
            talk.Call.End();
            broken.Cancel();
        }
    }

    /// <summary>The call's first minute was taken when it began. Each further minute is taken as it begins, and the call ends when none is left.</summary>
    private async Task CountMinutesAsync(Talk talk)
    {
        while (true)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), talk.Call.Ended);
            }
            catch (OperationCanceledException)
            {
                // The call is over
                return;
            }

            if (await UseMinuteAsync() != null)
            {
                // The page says why above the call button
                talk.Call.End();
                return;
            }
        }
    }

    private void Finish()
    {
        _talk = null;
        _caller.Value = null;
        _talking.Value = false;
        _callNumber.Value++;
    }

    private static IReadOnlyList<Caption> Captions(CallSnapshot state, List<(DateTime At, Caption Caption)> done)
    {
        var said = state.Lines.Where(l => l.Text.Length > 0).Select(l => (l.AtUtc, Caption: new Caption(l.FromCaller ? CaptionKind.Caller : CaptionKind.Desk, l.Text)));
        var lines = said.Concat(done).OrderBy(l => l.Item1).Select(l => l.Item2).ToList();

        // What the caller is saying now. The recognizer may still change it
        if (state.Pulse.Interim is { Length: > 0 } saying && lines.LastOrDefault(l => l.Kind == CaptionKind.Caller)?.Text.EndsWith(saying, StringComparison.Ordinal) != true)
        {
            lines.Add(new Caption(CaptionKind.Caller, saying));
        }

        return lines;
    }

    /// <summary>What a tool did, for the person to read. Null for a tool that only asked something back.</summary>
    private static string? DoneBy(ToolCalled tool) => tool.Name switch
    {
        "ListFreeRooms" => "Looked for free rooms",
        "ListFreeTimes" => "Looked for free times",
        "BookRoom" when tool.Result.StartsWith("BOOKED", StringComparison.Ordinal) => "Booked the room",
        "BookActivity" => "Booked the activity",
        "ChangeStay" or "ChangePeople" => "Changed the booking",
        "CorrectName" => "Corrected the name",
        "RemoveActivity" => "Removed the activity",
        "CancelBooking" when tool.Result.StartsWith("CANCELLED", StringComparison.Ordinal) => "Cancelled the booking",
        _ => null,
    };

    public sealed class CallNotes
    {
        [Description("The caller's name as they gave it. Empty if they didn't")]
        public string Name { get; set; } = "";

        [Description("At most four short notes that help at the next call: who they travel with, what they like, what they asked about and did not book. In English. Nothing sensitive and nothing guessed")]
        public List<string> Notes { get; set; } = [];
    }

    private async Task RememberAsync(VoiceOutcome outcome, int began)
    {
        if (outcome.CallerTurns < 2)
        {
            return;
        }

        try
        {
            var before = Me.Memory;
            var notes = await Emerge.Run<CallNotes>(LLMModel.Gpt63Astra, pass =>
            {
                pass.SystemPrompt = "You keep a hotel receptionist's notes on a guest. Join what was known with what this call showed. Drop what is no longer true, and leave out what the bookings already say.";
                pass.Command = $"Known before: {(before == null ? "nothing" : $"{before.Name}: {string.Join("; ", before.Notes)}")}\n\nBookings now: {Reception.Describe(_hotel.Bookings)}\n\nThe call:\n{outcome.Transcript}";
                pass.MaxWallTime = TimeSpan.FromSeconds(60);
            });

            // The notes come up to a minute after the call, and the person may have started over since
            _deletions.IfNoneSince(began, () => Keep(guest => guest with { Memory = Keeping.Remembered(before, notes.Name, notes.Notes) }));
        }
        catch (Exception e)
        {
            // The bookings are saved already. The desk only knows less at the next call
            Log.Instance.Warning($"Notes on a call failed for user {UserId}: {e.GetType().Name}");
        }
    }
}

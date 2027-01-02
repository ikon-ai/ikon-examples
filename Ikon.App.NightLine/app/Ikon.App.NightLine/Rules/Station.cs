/// <summary>What is going out: music alone, the host over the music, or a caller on the air.</summary>
public enum Phase
{
    Bed,
    Link,
    Call,
}

/// <summary>What the host talks about between two pieces of music.</summary>
public enum LinkKind
{
    Ident,
    Weather,
    Phones,
    Dedication,
    Musing,
}

public enum CallStep
{
    /// <summary>The host is putting the caller on the air.</summary>
    Greeting,

    /// <summary>The caller may talk.</summary>
    Open,

    /// <summary>What the caller said is being written down, checked and answered.</summary>
    Hearing,

    /// <summary>The host is answering.</summary>
    Answering,

    /// <summary>The call is over and the host says so.</summary>
    Farewell,
}

public enum CallEnd
{
    /// <summary>The caller had their turns.</summary>
    Done,
    HungUp,

    /// <summary>The caller said nothing for too long.</summary>
    Quiet,

    /// <summary>Three things the caller said could not go out. What they said before or between may have gone out.</summary>
    Lost,

    /// <summary>The call went on past the longest a call may last.</summary>
    TimeUp,
}

/// <summary>Something the station did in a step. The ones that end in Due ask for the host's voice: the app answers each with <see cref="Station.Speak"/>.</summary>
public abstract record Happening;

public sealed record BedBegan(Track Track) : Happening;

public sealed record LinkDue(LinkKind Kind) : Happening;

public sealed record GreetingDue(int Line, int Client) : Happening;

public sealed record FarewellDue(int Line, CallEnd Why) : Happening;

/// <summary>The caller may talk now.</summary>
public sealed record CallOpened(int Line, int Client) : Happening;

public sealed record CallOver(int Line, int Client, string UserId, CallEnd Why) : Happening;

/// <summary>Somebody on one of the phone lines.</summary>
/// <param name="Since">The station's time when they called in.</param>
public sealed record Caller(int Client, string UserId, int Line, double Since);

/// <summary>What the app holds while it works on something a caller said. An answer is only taken for the call and the turn it was made for.</summary>
/// <param name="IsLast">The host should say goodnight in this answer.</param>
public sealed record Turn(int Call, int Number, int Line, bool IsLast);

/// <summary>
/// The running order of the show: when the music plays, when the host talks and about what, who is on which phone line, who is on the air and for how long.
/// It has no clock of its own and no random source but its seed. Nothing here writes or speaks: it only says what is due.
/// </summary>
public sealed class Station(int seed)
{
    /// <summary>The numbers to tune, in seconds.</summary>
    public static class Feel
    {
        public const int Lines = 6;

        /// <summary>The first music after the station wakes is short, so whoever just came hears the host soon.</summary>
        public const double FirstBed = 4;
        /// <summary>How soon the host speaks after the first listener has tuned in.</summary>
        public const double Welcome = 3;
        public const double Bed = 32;
        public const double BedSpread = 14;

        /// <summary>However many people wait on the phones, the music gets at least this long.</summary>
        public const double ShortestBed = 8;

        /// <summary>A caller who is first in line waits no longer than this through music.</summary>
        public const double CallerWait = 6;

        /// <summary>The pause after the host has spoken.</summary>
        public const double Gap = 0.7;

        /// <summary>How long the station waits for a voice that was due before it goes on without it.</summary>
        public const double Patience = 5;
        public const double LongestSpeech = 40;

        /// <summary>A caller on the air who says nothing for this long is taken off.</summary>
        public const double Silence = 25;

        /// <summary>A button held longer than this no longer keeps the line open.</summary>
        public const double LongestHold = 26;

        /// <summary>When no answer has come after this long, the caller may talk again.</summary>
        public const double LongestHearing = 24;

        /// <summary>After this long on the air, the next answer is the last.</summary>
        public const double LongestCall = 150;

        /// <summary>However a caller spends it, a call is over after this long, once the host has finished her sentence.</summary>
        public const double CallEnds = 200;
        public const int Turns = 4;

        /// <summary>How many turns a caller gets while somebody else waits.</summary>
        public const int TurnsWhenBusy = 2;

        /// <summary>After this many things that could not go out, the call is over.</summary>
        public const int Misses = 3;

        /// <summary>After this many calls one after another there is music, whoever waits.</summary>
        public const int CallsInARow = 2;
    }

    private static readonly LinkKind[] Order = [LinkKind.Ident, LinkKind.Weather, LinkKind.Phones, LinkKind.Dedication, LinkKind.Musing, LinkKind.Phones];

    /// <summary>The number of the last link of a kind that was due before a link, or of the first one to come when there was none yet.</summary>
    /// <param name="before">The number of the link that comes next.</param>
    public static int LastLink(LinkKind kind, int before)
    {
        for (var number = before - 1; number >= 0 && number >= before - Order.Length; number--)
        {
            if (Order[number % Order.Length] == kind)
            {
                return number;
            }
        }

        return Array.IndexOf(Order, kind);
    }

    private readonly Caller?[] _lines = new Caller?[Feel.Lines];
    private readonly List<Happening> _happened = [];
    private int _rotation;
    private int _trackNumber;
    private int _calls;
    private int _callsInARow;
    private double _bedBegan;
    private double _bedEnds;
    private double _speechEnds;
    private bool _isAwaitingSpeech;

    // The call that is on the air
    private Caller? _onAir;
    private double _callBegan;
    private double _openSince;
    private double _heldSince;
    private double _hearingSince;
    private int _turns;
    private int _misses;
    private bool _isHeld;
    private bool _isLast;

    public double Time { get; private set; }

    public Phase Phase { get; private set; }

    public bool IsPaused { get; private set; } = true;

    public Track Track { get; private set; } = Tracks.Make(seed, 0);

    /// <summary>What the host talks about next, unless a caller comes first.</summary>
    public LinkKind NextLink => Order[_rotation % Order.Length];

    /// <summary>How many links the host has spoken. The app writes a link ahead for one number, and a link that was written for another is not said.</summary>
    public int LinkNumber => _rotation;

    /// <summary>The music after this one.</summary>
    public Track NextTrack => Tracks.Make(seed, _trackNumber + 1);

    /// <summary>Counts every voice the station has asked for. A voice that comes for an earlier number is not played.</summary>
    public int Due { get; private set; }

    public Caller? OnAir => _onAir;

    public CallStep Step { get; private set; }

    public bool IsHeld => _isHeld;

    public int Turns => _turns;

    /// <summary>Whether the host is speaking, or about to.</summary>
    public bool IsSpeaking => Phase == Phase.Link || (Phase == Phase.Call && Step is CallStep.Greeting or CallStep.Answering or CallStep.Farewell);

    public int Waiting => _lines.Count(c => c != null && c != _onAir);

    /// <summary>For each line: 0 when it is free, 1 when somebody waits on it, 2 when it is on the air.</summary>
    public int[] Lamps() => [.. _lines.Select(c => c == null ? 0 : c == _onAir ? 2 : 1)];

    public Caller? CallerOf(int client) => _lines.FirstOrDefault(c => c?.Client == client);

    /// <summary>How many callers go on the air before this one. 0 for whoever is next, and for whoever is on the air.</summary>
    public int Ahead(Caller caller) => _lines.Count(c => c != null && c != _onAir && c.Since < caller.Since);

    /// <returns>Why this person can't call in now, or null.</returns>
    public string? WhyNotCallIn(int client, string userId)
    {
        if (_lines.FirstOrDefault(c => c != null && (c.Client == client || c.UserId == userId)) is { } theirs)
        {
            return $"You are already on line {theirs.Line}.";
        }

        return _lines.All(c => c != null) ? "All six lines are busy. Try again after this call." : null;
    }

    /// <summary>Somebody takes the free line with the lowest number.</summary>
    /// <returns>Their line, or null when they can't call in.</returns>
    public Caller? CallIn(int client, string userId)
    {
        if (WhyNotCallIn(client, userId) != null)
        {
            return null;
        }

        var free = Array.FindIndex(_lines, c => c == null);

        // Two callers never share a time, so the order they called in is always clear
        var since = Math.Max(Time, _lines.Max(c => c?.Since ?? double.MinValue) + 0.001);
        return _lines[free] = new Caller(client, userId, free + 1, since);
    }

    /// <summary>A page hangs up or has gone.</summary>
    public IReadOnlyList<Happening> Leave(int client) => Drop(c => c.Client == client);

    /// <summary>Every line of a person is freed, whichever page they called from.</summary>
    public IReadOnlyList<Happening> LeaveUser(string userId) => Drop(c => c.UserId == userId);

    /// <summary>The app says how long the voice that was due takes. Without a voice it gives the time the words take to read.</summary>
    /// <param name="due">The number of what was due when the app began to fetch the voice.</param>
    /// <returns>False when the station no longer waits for this voice, so it is not played.</returns>
    public bool Speak(int due, double seconds)
    {
        if (!_isAwaitingSpeech || due != Due)
        {
            return false;
        }

        _isAwaitingSpeech = false;
        _speechEnds = Time + Math.Clamp(seconds, 0.3, Feel.LongestSpeech);
        return true;
    }

    /// <summary>The caller on the air holds the button to talk.</summary>
    /// <returns>False when this page is not the one that may talk now, so its sound is not listened to.</returns>
    public bool Hold(int client)
    {
        if (_onAir?.Client != client || Phase != Phase.Call || Step != CallStep.Open || _isHeld)
        {
            return false;
        }

        (_isHeld, _heldSince) = (true, Time);
        return true;
    }

    /// <summary>The button was let go without anything to hear.</summary>
    public void Release(int client)
    {
        if (_onAir?.Client == client && _isHeld)
        {
            (_isHeld, _openSince) = (false, Time);
        }
    }

    /// <summary>The caller on the air has said or typed something, and the app starts to work on it.</summary>
    /// <returns>What to hand back with the answer, or null when this page may not talk now.</returns>
    public Turn? Say(int client)
    {
        if (_onAir?.Client != client || Phase != Phase.Call || Step != CallStep.Open)
        {
            return null;
        }

        (Step, _isHeld, _hearingSince) = (CallStep.Hearing, false, Time);
        _isLast = _turns + 1 >= (Waiting > 0 ? Feel.TurnsWhenBusy : Feel.Turns) || Time - _callBegan >= Feel.LongestCall;
        return new Turn(_calls, _turns, _onAir.Line, _isLast);
    }

    /// <summary>Whether the station still waits for the answer to this turn.</summary>
    public bool IsHearing(Turn turn) => _onAir != null && Phase == Phase.Call && Step == CallStep.Hearing && turn.Call == _calls && turn.Number == _turns;

    /// <summary>The host answers what the caller said.</summary>
    /// <returns>False when the call has moved on since, so the answer is not said.</returns>
    public bool Answer(Turn turn, double seconds)
    {
        if (!IsHearing(turn))
        {
            return false;
        }

        _turns++;
        (Step, _isAwaitingSpeech) = (CallStep.Answering, false);
        _speechEnds = Time + Math.Clamp(seconds, 0.3, Feel.LongestSpeech);
        return true;
    }

    /// <summary>What the caller said could not go out. They may say something else, a few times.</summary>
    public IReadOnlyList<Happening> Unheard(Turn turn)
    {
        if (!IsHearing(turn))
        {
            return [];
        }

        if (++_misses >= Feel.Misses)
        {
            End(CallEnd.Lost);
            return Taken();
        }

        (Step, _openSince) = (CallStep.Open, Time);
        _happened.Add(new CallOpened(_onAir!.Line, _onAir.Client));
        return Taken();
    }

    /// <summary>The first listener has just tuned in, so the music gives way to the host soon and they hear her talk.</summary>
    public void Hurry()
    {
        if (!IsPaused && Phase == Phase.Bed)
        {
            _bedEnds = Math.Min(_bedEnds, Math.Max(Time, _bedBegan + Feel.FirstBed) + Feel.Welcome);
        }
    }

    /// <summary>Nobody is there to hear it, so the show stands still and costs nothing.</summary>
    public void Pause() => IsPaused = true;

    /// <summary>Somebody is there again. The show goes on with a new piece of music.</summary>
    public IReadOnlyList<Happening> Resume()
    {
        if (!IsPaused)
        {
            return [];
        }

        IsPaused = false;

        // Whoever was on the phones when the last listener left is gone too
        Array.Clear(_lines);
        (_onAir, _isHeld) = (null, false);
        _calls++;
        BeginBed(Feel.FirstBed);
        return Taken();
    }

    /// <summary>Moves the show on by a moment.</summary>
    public IReadOnlyList<Happening> Advance(double seconds)
    {
        if (IsPaused || seconds <= 0)
        {
            return [];
        }

        Time += seconds;

        // What one step ends, the next may begin at once, but never in a circle
        for (var i = 0; i < 4 && Move(); i++)
        {
        }

        return Taken();
    }

    private bool IsSpeechOver => _isAwaitingSpeech ? Time >= _speechEnds : Time >= _speechEnds + Feel.Gap;

    private Caller? Next() => _lines.Where(c => c != null && c != _onAir).MinBy(c => c!.Since);

    /// <returns>Whether anything changed.</returns>
    private bool Move()
    {
        switch (Phase)
        {
            case Phase.Bed:
                var ends = _bedEnds;

                if (Next() is { } waiting)
                {
                    ends = Math.Min(ends, Math.Max(_bedBegan + Feel.ShortestBed, waiting.Since + Feel.CallerWait));
                }

                if (Time < ends)
                {
                    return false;
                }

                if (Waiting > 0)
                {
                    BeginCall();
                }
                else
                {
                    Phase = Phase.Link;
                    AwaitSpeech();
                    _happened.Add(new LinkDue(NextLink));
                }

                return true;

            case Phase.Link:
                if (!IsSpeechOver)
                {
                    return false;
                }

                _rotation++;
                AfterTalk();
                return true;

            default:
                return MoveCall();
        }
    }

    private bool MoveCall()
    {
        // No way of holding the button, falling silent and starting again keeps a line for longer than this
        if (Step is CallStep.Open or CallStep.Hearing && Time - _callBegan > Feel.CallEnds)
        {
            End(CallEnd.TimeUp);
            return true;
        }

        switch (Step)
        {
            case CallStep.Greeting:
                if (!IsSpeechOver)
                {
                    return false;
                }

                Open();
                return true;

            case CallStep.Open:
                if (_isHeld && Time - _heldSince > Feel.LongestHold)
                {
                    (_isHeld, _openSince) = (false, Time);
                }

                if (_isHeld || Time - _openSince <= Feel.Silence)
                {
                    return false;
                }

                End(CallEnd.Quiet);
                return true;

            case CallStep.Hearing:
                if (Time - _hearingSince <= Feel.LongestHearing)
                {
                    return false;
                }

                // The answer never came. The turn is not counted, and whatever comes for it now is not said
                _calls++;
                Open();
                return true;

            case CallStep.Answering:
                if (!IsSpeechOver)
                {
                    return false;
                }

                if (_isLast)
                {
                    var caller = _onAir!;
                    Free(caller);
                    _happened.Add(new CallOver(caller.Line, caller.Client, caller.UserId, CallEnd.Done));
                    AfterCall();
                }
                else
                {
                    Open();
                }

                return true;

            default:
                if (!IsSpeechOver)
                {
                    return false;
                }

                AfterCall();
                return true;
        }
    }

    private void Open()
    {
        (Step, _openSince, _isHeld) = (CallStep.Open, Time, false);
        _happened.Add(new CallOpened(_onAir!.Line, _onAir.Client));
    }

    private void AwaitSpeech()
    {
        Due++;
        (_isAwaitingSpeech, _speechEnds) = (true, Time + Feel.Patience);
    }

    private void BeginBed(double? length = null)
    {
        _trackNumber++;
        Track = Tracks.Make(seed, _trackNumber);
        (Phase, _bedBegan, _callsInARow, _isAwaitingSpeech) = (Phase.Bed, Time, 0, false);
        _bedEnds = Time + (length ?? Feel.Bed + new Random(Track.Seed).NextDouble() * Feel.BedSpread);
        _happened.Add(new BedBegan(Track));
    }

    private void BeginCall()
    {
        _onAir = Next()!;
        _calls++;
        (Phase, Step, _callBegan, _turns, _misses, _isHeld, _isLast) = (Phase.Call, CallStep.Greeting, Time, 0, 0, false, false);
        AwaitSpeech();
        _happened.Add(new GreetingDue(_onAir.Line, _onAir.Client));
    }

    /// <summary>The call ends before its time, and the host says a word about it.</summary>
    private void End(CallEnd why)
    {
        var caller = _onAir!;
        Free(caller);
        _calls++;
        _happened.Add(new CallOver(caller.Line, caller.Client, caller.UserId, why));
        (Phase, Step) = (Phase.Call, CallStep.Farewell);
        AwaitSpeech();
        _happened.Add(new FarewellDue(caller.Line, why));
    }

    private void Free(Caller caller)
    {
        _lines[caller.Line - 1] = null;
        (_onAir, _isHeld) = (null, false);
    }

    private void AfterCall()
    {
        _callsInARow++;

        if (Waiting > 0 && _callsInARow < Feel.CallsInARow)
        {
            BeginCall();
        }
        else
        {
            BeginBed();
        }
    }

    private void AfterTalk()
    {
        if (Waiting > 0)
        {
            BeginCall();
        }
        else
        {
            BeginBed();
        }
    }

    private IReadOnlyList<Happening> Drop(Func<Caller, bool> who)
    {
        foreach (var caller in _lines.Where(c => c != null && who(c)).ToList())
        {
            if (caller == _onAir)
            {
                End(CallEnd.HungUp);
            }
            else
            {
                _lines[caller!.Line - 1] = null;
            }
        }

        return Taken();
    }

    private IReadOnlyList<Happening> Taken()
    {
        Happening[] taken = [.. _happened];
        _happened.Clear();
        return taken;
    }
}

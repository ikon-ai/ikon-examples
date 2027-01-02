using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Ikon.App.Stampede.Protocol;
using Ikon.Common.Core;
using Ikon.Common.Core.Protocol;
using Ikon.Sdk;

// A hall of phones in one program. Each client joins a running Stampede as a person of its own, hears the state as often as a phone does and
// plays the rounds like somebody in the hall. A thumb moves or taps 40 times a second here (a real one tells its page about 60 times), and
// what goes to the server from that is paced as the phone's page paces it (hands.ts): at most one message every 350 ms.
//
//   dotnet Stampede.Crowd.dll <app folder> <room code> [phones=300] [seconds=150] [joins a second=25] [host]
//
// Open the big screen of the room first (the page that "Host a stampede" opens), start this, and press Start on the big screen.
// With "host" the program is the room's big screen too: it opens the room, turns the voice off and presses Start when the phones are in.

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: Stampede.Crowd <app folder> <room code> [phones=300] [seconds=150] [joins a second=25] [host]");
    return 2;
}

var (appFolder, room) = (args[0], args[1]);
var phones = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 300;
var seconds = args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 150;
var joinsASecond = args.Length > 4 ? int.Parse(args[4], CultureInfo.InvariantCulture) : 25;
var isHost = args.Length > 5 && args[5] == "host";

Log.Instance.Filter = LogFilter.Warning;
var run = Stopwatch.StartNew();
var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
var crowd = new ConcurrentBag<Phone>();
var refused = 0;

IkonClient? screen = null;

if (isHost)
{
    // The first big screen of a room is its host's
    screen = new IkonClient(new IkonClientConfig
    {
        Local = LocalConfig.FromLocalRun(appFolder, userId: "crowd-host"),
        Parameters = new Dictionary<string, string> { ["room"] = room, ["stage"] = "1" },
        Description = "The big screen of the hall",
        // The big screens are a surface of their own, the only one with a media connection
        Surface = "screen",
    });
    await screen.ConnectAsync().WaitAsync(TimeSpan.FromSeconds(30), stop.Token);
    await VoiceOffAsync(screen, stop.Token);
}

Console.WriteLine($"{phones} phones join room {room}, {joinsASecond} a second");
List<Task> joining = [];

for (var i = 0; i < phones && !stop.IsCancellationRequested; i++)
{
    var number = i;
    joining.Add(Task.Run(async () =>
    {
        try
        {
            crowd.Add(await Phone.JoinAsync(appFolder, room, number, stop.Token));
        }
        catch (Exception e)
        {
            Interlocked.Increment(ref refused);

            if (Volatile.Read(ref refused) <= 3)
            {
                Console.WriteLine($"Phone {number} could not join: {e.GetType().Name}: {e.Message}");
            }
        }
    }));

    if (i % joinsASecond == joinsASecond - 1)
    {
        await Task.Delay(1000);
    }
}

await Task.WhenAll(joining);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{crowd.Count} joined and {refused} were refused, after {run.Elapsed.TotalSeconds:F1} s"));

if (screen != null)
{
    var pressed = Stopwatch.StartNew();
    var isPressed = await PressAsync(screen, "Start", TimeSpan.FromSeconds(4), stop.Token);
    Console.WriteLine(isPressed ? string.Create(CultureInfo.InvariantCulture, $"Start was pressed and answered in {pressed.Elapsed.TotalMilliseconds:F0} ms") : "A show is on already, and goes on");
}

try
{
    while (!stop.IsCancellationRequested)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), stop.Token);
        Report(crowd, run.Elapsed.TotalSeconds, isLast: false);
    }
}
catch (OperationCanceledException)
{
    // The time is up
}

Report(crowd, run.Elapsed.TotalSeconds, isLast: true);

foreach (var phone in crowd)
{
    await phone.DisposeAsync();
}

if (screen != null)
{
    await screen.DisposeAsync();
}

return refused == 0 ? 0 : 1;

// Turns the commentator's voice off, so that a measurement calls no AI
static async Task VoiceOffAsync(IkonClient screen, CancellationToken stop)
{
    using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stop);
    waiting.CancelAfter(TimeSpan.FromSeconds(6));

    try
    {
        var voice = await screen.UI.WaitForNodeAsync(node => node.Type == "std.switch" && node.Actions.Count > 0, waiting.Token);
        await screen.UI.CallActionAsync(voice, voice.Actions.Keys.First(), "false");
    }
    catch (OperationCanceledException) when (!stop.IsCancellationRequested)
    {
        Console.WriteLine("The big screen shows no switch for the voice now");
    }
}

// Presses a button of the big screen, as its person would. Returns false when the screen has no such button now
static async Task<bool> PressAsync(IkonClient screen, string label, TimeSpan patience, CancellationToken stop)
{
    bool IsIt(UINode node) => node.Type == "std.button" && node.GetActionId("onInvokeId") != null
        && (node.GetText("label") == label || node.GetText("aria-label") == label || node.DescendantsAndSelf().Any(n => n.GetText("content") == label));
    using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stop);
    waiting.CancelAfter(patience);

    try
    {
        var button = await screen.UI.WaitForNodeAsync(IsIt, waiting.Token);
        await screen.UI.CallActionAsync(button, "onInvokeId");
        return true;
    }
    catch (OperationCanceledException) when (!stop.IsCancellationRequested)
    {
        return false;
    }
}

static void Report(IReadOnlyCollection<Phone> crowd, double at, bool isLast)
{
    var gaps = crowd.SelectMany(p => p.TakeGaps()).Order().ToList();
    var (states, sent, most) = (crowd.Sum(p => p.TakeStates()), crowd.Sum(p => p.TakeSent()), crowd.Max(p => p.TakeMostInASecond()));
    var phase = crowd.GroupBy(p => p.Where).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "nothing";

    if (gaps.Count == 0)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{at,5:F0} s  {phase}: no state heard"));
        return;
    }

    double At(double share) => gaps[Math.Min(gaps.Count - 1, (int)(gaps.Count * share))];
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{at,5:F0} s  {phase,-14} {states,6} states heard, {sent,5} inputs sent, at most {most} from one phone in any second, ms between states: median {At(0.5):F0}, 95% {At(0.95):F0}, 99% {At(0.99):F0}, longest {gaps[^1]:F0}{(isLast ? "  (end)" : "")}"));
}

/// <summary>One phone in the hall.</summary>
internal sealed class Phone : IAsyncDisposable
{
    // The layout of HerdState.Data, as Herd/Wire.cs packs it
    private const int Header = 36;
    private const int Play = 2;
    private const int BeatPeriod = 12;

    private static readonly string[] Phases = ["lobby", "intro", "play", "result", "final"];
    private static readonly string[] Kinds = ["the run", "the rope", "the beat", "the muster"];

    private readonly IkonClient _client;
    private readonly Random _dice;
    private readonly float _skill;
    private readonly List<double> _gaps = [];
    private readonly Lock _gate = new();
    private long _heardAt;
    private int _states;
    private int _sent;

    // How the page paces what it sends (hands.ts): the shortest time between two messages, how long until a round's message is said again
    // when nothing changes, and how long between two messages that only say that the page is open
    private const double Gap = 350;
    private const double Again = 1000;
    private const double Hello = 3000;

    /// <summary>The time between two movements of the thumb, in ms.</summary>
    private const int Move = 25;

    // What this phone's person does in the round that is on
    private int _round = -1;
    private int _taps;
    private int _lastBeat = -1;
    private byte[] _beats = [];
    private bool _hold;
    private int _foundAt;
    private int _moves;

    // Where the thumb is on the track and where it is going, -1 to 1
    private float _thumb;
    private float _aim;

    // What was sent last, and when
    private string _told = "";
    private long _toldAt;
    private bool _isDue;
    private readonly Queue<long> _lately = new();
    private int _mostInASecond;

    private Phone(IkonClient client, int number)
    {
        _client = client;
        _dice = new Random(number * 7919 + 13);
        _skill = 0.2f + 0.8f * _dice.NextSingle();
    }

    public string Where { get; private set; } = "nothing";

    public static async Task<Phone> JoinAsync(string appFolder, string room, int number, CancellationToken stop)
    {
        var client = new IkonClient(new IkonClientConfig
        {
            Local = LocalConfig.FromLocalRun(appFolder, userId: $"crowd-phone-{number}"),
            Parameters = new Dictionary<string, string> { ["room"] = room },
            Description = "A phone in the hall",
        });
        var phone = new Phone(client, number);
        client.OnMessage<HerdState>(async (state, _) => phone.Hear(state));
        await client.ConnectAsync().WaitAsync(TimeSpan.FromSeconds(30), stop);
        _ = Task.Run(() => phone.PlayAsync(stop), stop);
        return phone;
    }

    public List<double> TakeGaps()
    {
        lock (_gate)
        {
            List<double> taken = [.. _gaps];
            _gaps.Clear();
            return taken;
        }
    }

    public int TakeStates() => Interlocked.Exchange(ref _states, 0);

    public int TakeSent() => Interlocked.Exchange(ref _sent, 0);

    /// <summary>The most inputs this phone sent within any one second.</summary>
    public int TakeMostInASecond() => Interlocked.Exchange(ref _mostInASecond, 0);

    public ValueTask DisposeAsync() => _client.DisposeAsync();

    private HerdState? _state;
    private long _stateAt;

    private void Hear(HerdState state)
    {
        var now = Stopwatch.GetTimestamp();

        lock (_gate)
        {
            if (_heardAt != 0)
            {
                _gaps.Add(Stopwatch.GetElapsedTime(_heardAt, now).TotalMilliseconds);
            }

            _heardAt = now;
            (_state, _stateAt) = (state, now);
        }

        Interlocked.Increment(ref _states);
    }

    /// <summary>Moves the thumb as a person in the round would, 40 times a second, and tells the server as the phone's page would.</summary>
    private async Task PlayAsync(CancellationToken stop)
    {
        // Phones are not in step with each other
        await Task.Delay(_dice.Next(0, 350), stop);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Move));

        while (await timer.WaitForNextTickAsync(stop))
        {
            HerdState? state;
            long stateAt;

            lock (_gate)
            {
                (state, stateAt) = (_state, _stateAt);
            }

            if (state == null || state.Data.Length < Header)
            {
                continue;
            }

            var data = state.Data;
            var (phase, kind) = (data[0], data[1]);
            Where = phase == Play && kind < Kinds.Length ? Kinds[kind] : phase < Phases.Length ? Phases[phase] : "nothing";

            if (phase != Play)
            {
                _round = -1;
                await TellAsync(new HerdInput { Round = state.Round }, "", isNow: false, isPlay: false);
                continue;
            }

            if (state.Round != _round)
            {
                (_round, _taps, _lastBeat, _beats, _hold, _thumb, _aim, _moves) = (state.Round, 0, -1, [], false, 0, 0, 0);
                _foundAt = (int)(20 * (3 + 18 * _dice.NextSingle() * (1.3f - _skill)));
            }

            // The step of the round now: the phone keeps the time itself between two states
            var at = BitConverter.ToUInt16(data, 6) - BitConverter.ToUInt16(data, 4) + Stopwatch.GetElapsedTime(stateAt).TotalSeconds * 20;
            var isNow = false;

            // A person makes up their mind about three times a second, and the thumb follows
            var isThinking = _moves++ % 14 == 0;

            switch (kind)
            {
                case 0 when data.Length >= Header + 8 + 16:
                    if (isThinking)
                    {
                        var x = BitConverter.ToInt16(data, Header) / 10000f;
                        var next = data[Header + 5];
                        var need = next < 8 ? (sbyte)data[Header + 8 + 2 * next] / 100f - x : 0;
                        var before = _aim;
                        _aim = Math.Abs(need) < 0.06f ? 0 : _dice.NextSingle() < 0.4f + 0.5f * _skill ? Math.Sign(need) * 0.9f : _dice.Next(-1, 2) * 0.6f;

                        // Letting go of the track steers straight at once, and says so at once
                        if (_aim == 0 && before != 0)
                        {
                            _thumb = 0;
                            isNow = true;
                        }
                    }

                    if (_aim != 0)
                    {
                        // The thumb slides to where it is going and never lies still, so the steer changes with every movement
                        _thumb = Math.Clamp(_thumb + Math.Clamp(_aim - _thumb, -0.1f, 0.1f) + (_dice.NextSingle() - 0.5f) * 0.04f, -1, 1);
                    }

                    break;
                case 1:
                    // From two to eight taps a second, each one a press of its own
                    _taps += _dice.NextSingle() < (2 + 6 * _skill) * Move / 1000 ? 1 : 0;
                    break;
                case 2:
                    // Each beat once, a little early or late, when its moment comes
                    var beat = (int)Math.Round(at / BeatPeriod);

                    if (beat != _lastBeat && _dice.NextSingle() < 0.6f + 0.35f * _skill)
                    {
                        var off = (int)((_dice.NextSingle() + _dice.NextSingle() - 1f) * (60 + 120 * (1 - _skill)));
                        _beats = [.. _beats, (byte)beat, unchecked((byte)(sbyte)Math.Clamp(off / 2, -127, 127))];
                        _beats = _beats[Math.Max(0, _beats.Length - 6)..];
                        isNow = true;
                    }

                    _lastBeat = beat;
                    break;
                default:
                    if (isThinking)
                    {
                        var hold = at >= _foundAt && _dice.NextSingle() > 0.05f;
                        (isNow, _hold) = (hold != _hold, hold);
                    }

                    break;
            }

            var steer = (int)MathF.Round(_thumb * 100);
            var input = new HerdInput { Round = _round, Steer = steer, Taps = _taps, Hold = _hold, Beats = _beats };
            await TellAsync(input, string.Create(CultureInfo.InvariantCulture, $"{_round}/{steer}/{_taps}/{_hold}/{Convert.ToHexString(_beats)}"), isNow, isPlay: true);
        }
    }

    /// <summary>The page's pacing (Hands.tell in hands.ts): what is new in a round goes, but never sooner than <see cref="Gap"/> after the last message.</summary>
    private async Task TellAsync(HerdInput input, string what, bool isNow, bool isPlay)
    {
        var since = Stopwatch.GetElapsedTime(_toldAt).TotalMilliseconds;
        _isDue |= isNow || (isPlay && what != _told) || since >= (isPlay ? Again : Hello);

        // Half a movement early, because the next movement would be half a movement late
        if (!_isDue || since < Gap - Move / 2.0)
        {
            return;
        }

        (_isDue, _told, _toldAt) = (false, what, Stopwatch.GetTimestamp());

        while (_lately.Count > 0 && Stopwatch.GetElapsedTime(_lately.Peek(), _toldAt).TotalMilliseconds >= 1000)
        {
            _lately.Dequeue();
        }

        _lately.Enqueue(_toldAt);
        InterlockedMax(ref _mostInASecond, _lately.Count);
        await SendAsync(input);
    }

    private static void InterlockedMax(ref int most, int value)
    {
        int seen;

        while ((seen = Volatile.Read(ref most)) < value && Interlocked.CompareExchange(ref most, value, seen) != seen)
        {
        }
    }

    private async Task SendAsync(HerdInput input)
    {
        try
        {
            await _client.SendMessageAsync(input);
            Interlocked.Increment(ref _sent);
        }
        catch (InvalidOperationException)
        {
            // The connection is down for a moment, and the next message makes up for this one
        }
    }
}

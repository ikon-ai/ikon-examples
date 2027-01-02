// The numbers of the drawing, which the teacher and everyone at the board can move.
public partial class ChalkApp
{
    // Long enough to tell a hand that has stopped from one that passes by
    private static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(450);

    private readonly Dictionary<string, double> _numbers = [];
    private readonly Dictionary<string, long> _touched = [];
    private readonly Dictionary<string, int> _heldBy = [];
    private (Goal Goal, Scene Scene, TaskCompletionSource Reached)? _waiting;

    /// <summary>Puts a drawing on the board. The browsers follow the numbers from there by messages.</summary>
    private void Put(Scene scene, IEnumerable<string> shown)
    {
        lock (_gate)
        {
            _numbers.Clear();
            _touched.Clear();
            _heldBy.Clear();

            foreach (var (name, value) in scene.Start)
            {
                _numbers[name] = value;
            }

            _drawing.Value = new Drawing(_drawing.Value.Number + 1, scene, shown.ToHashSet());
        }
    }

    private void Show(IEnumerable<string> parts)
    {
        lock (_gate)
        {
            _drawing.Value = _drawing.Value with { Shown = _drawing.Value.Shown.Union(parts).ToHashSet() };
        }
    }

    private Dictionary<string, double> Numbers()
    {
        lock (_gate)
        {
            return new Dictionary<string, double>(_numbers);
        }
    }

    private async Task TurnAsync(ChalkKnob turned, int client)
    {
        var knob = _drawing.Value.Scene?.Free.FirstOrDefault(k => k.Name == turned.Name);

        if (knob == null || turned.Board != _drawing.Value.Number || !double.IsFinite(turned.Value))
        {
            return;
        }

        lock (_gate)
        {
            _numbers[knob.Name] = knob.Snap(turned.Value);
            _touched[knob.Name] = Environment.TickCount64;

            if (turned.IsDone)
            {
                _heldBy.Remove(knob.Name);
            }
            else
            {
                _heldBy[knob.Name] = client;
            }
        }

        CheckGoal(turned.IsDone);
        turned.Value = knob.Snap(turned.Value);
        turned.Hand = client;
        await app.SendMessageAsync(turned, Others(client));
    }

    private void LetGo(int client)
    {
        lock (_gate)
        {
            foreach (var held in _heldBy.Where(h => h.Value == client).Select(h => h.Key).ToList())
            {
                _heldBy.Remove(held);
            }
        }
    }

    private bool IsReached() => _waiting is { } waiting && waiting.Goal.IsReached(waiting.Scene, Numbers());

    private void CheckGoal(bool isSettled)
    {
        if (_waiting is not { } waiting || !IsReached())
        {
            return;
        }

        if (isSettled)
        {
            waiting.Reached.TrySetResult();
            return;
        }

        Task.Run(async () =>
        {
            await Task.Delay(Settled);

            if (_waiting?.Reached == waiting.Reached && IsReached())
            {
                waiting.Reached.TrySetResult();
            }
        }).ObserveInBackground();
    }

    /// <summary>After the teacher has talked, a number is where the teacher put it, unless somebody has moved it since.</summary>
    private void Finish(IEnumerable<Cue> cues, long began)
    {
        lock (_gate)
        {
            foreach (var cue in cues.Where(c => c.Act == Act.Turn))
            {
                if (!_heldBy.ContainsKey(cue.Target) && _touched.GetValueOrDefault(cue.Target) < began + cue.At)
                {
                    _numbers[cue.Target] = cue.Value;
                }
            }
        }
    }

    /// <summary>Tells a page, or every page, the numbers as they are now.</summary>
    private async Task TellNumbersAsync(List<int> clients)
    {
        var board = _drawing.Value.Number;

        foreach (var (name, value) in Numbers())
        {
            await app.SendMessageAsync(new ChalkKnob { Board = board, Name = name, Value = value, IsDone = true }, clients);
        }
    }

    /// <summary>Brings a page that has just opened to the same moment as the others.</summary>
    private async Task TellAsync(int client)
    {
        await TellNumbersAsync([client]);

        if (_playing is { } playing)
        {
            await app.SendMessageAsync(playing.Message(), client);
        }
    }
}

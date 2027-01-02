/// <summary>Plays made-up sets to the rules.</summary>
internal static class Sets
{
    internal sealed record Played(List<Rep> Reps, List<Happened> Events, Engine Engine, List<Live> Lives);

    internal static Played Play(Movement movement, List<Frame> frames, bool finish = true)
    {
        var engine = new Engine(movement);
        var (events, lives) = (new List<Happened>(), new List<Live>());

        foreach (var frame in frames)
        {
            var (live, happened) = engine.Step(frame);
            lives.Add(live);
            events.AddRange(happened);
        }

        if (finish)
        {
            events.AddRange(engine.Finish());
        }

        return new Played([.. events.OfType<RepDone>().Select(d => d.Rep)], events, engine, lives);
    }

    internal static Played Play(Movement movement, params RepPlan[] reps) => Play(movement, Figure.Set(movement, reps));

    internal static Played Play(Movement movement, FigureView view, params RepPlan[] reps) => Play(movement, Figure.Set(movement, reps, view));

    /// <summary>A rep with one fault plainly there.</summary>
    internal static RepPlan With(Fault fault, double much = 1) => fault switch
    {
        Fault.KneesIn => new RepPlan(KneesIn: much),
        Fault.ChestDown => new RepPlan(ChestDown: much),
        Fault.KneeForward => new RepPlan(KneeForward: much),
        Fault.HipsSag => new RepPlan(HipsSag: much),
        Fault.HipsHigh => new RepPlan(HipsHigh: much),
        Fault.ElbowsOut => new RepPlan(ElbowsOut: much),
        Fault.ElbowsBent => new RepPlan(ElbowsBent: much),
        Fault.BackArch => new RepPlan(BackArch: much),
        Fault.Uneven => new RepPlan(Uneven: much),
        _ => throw new ArgumentOutOfRangeException(nameof(fault)),
    };

    /// <summary>How deep a rep must go to count without being a full one.</summary>
    internal static double ShallowDepth(Movement movement) => movement switch { Movement.Squat => 0.62, Movement.Lunge => 0.5, Movement.PushUp => 0.62, _ => 0.83 };

    /// <summary>How deep a try goes that is plainly one and does not count.</summary>
    internal static double HalfDepth(Movement movement) => Samples.HalfWay(movement);

    /// <summary>What the pose model made of a film of somebody exercising, as the page sent it to the server.</summary>
    internal static List<Frame> Recorded(string name)
    {
        using var stream = typeof(Sets).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"No recording {name}");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return Track.Decode(memory.ToArray()) ?? throw new InvalidOperationException($"{name} is not whole frames");
    }

    internal static Rep Rep(int no, int score = 100, double peak = 95, double seconds = 2.5, params Fault[] faults) =>
        new(no, no * 4, no * 4 + seconds, peak, score, [.. faults.Select(f => new Found(f, 0.5))], []);
}

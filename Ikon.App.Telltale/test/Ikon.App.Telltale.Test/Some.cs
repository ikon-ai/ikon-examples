/// <summary>A simulated plant with its watch, for tests: run it to a second, press things, and look at what was found.</summary>
public sealed class Floor
{
    public const int Each = Plants.Lines * Plants.PerLine;

    private readonly float[] _readings = new float[Each];

    public Floor(ulong seed, params Fault[] faults)
    {
        Feed = new SimFeed(seed, faults);
        Watch = new Watch(Feed);
    }

    public SimFeed Feed { get; }

    public Watch Watch { get; }

    public List<Taken> Taken { get; } = [];

    public float Reading(int line, Gauge gauge) => _readings[Plants.Index(line, gauge)];

    public float[] Readings => [.. _readings];

    public Floor To(int second)
    {
        while (Watch.Second < second)
        {
            Watch.Step(_readings);
        }

        return this;
    }

    public bool Press(Act act, int line, string by = "sam", int finding = 0)
    {
        var taken = new Taken(Watch.Tick, act, line, finding, by);

        if (!Watch.Take(taken))
        {
            return false;
        }

        Taken.Add(taken);
        return true;
    }

    public Finding? On(int line, Part part) => Watch.Findings.FirstOrDefault(f => f.Line == line && f.Part == part);

    /// <summary>A fault that begins once the detectors know what is normal.</summary>
    public static Fault At(Trouble trouble, int line = 1, int second = Trials.OnsetSecond, Gauge dead = Gauge.CoolantTemp) => new(trouble, line, second * Plants.TicksPerSecond, dead);

    public static string Told(Watch watch) => string.Join('\n', watch.Log.Select(e => $"{e.Second} {e.Line} {e.What} {e.Finding} {e.Gauge} {e.By} {e.Deed} {e.Told} {e.Ending} {e.Now:R} {e.Change:R}"));
}

/// <summary>
/// Measures the detectors on the simulated plant: how long before the alarm limit each kind of fault is found, and how often something is found when nothing is wrong.
/// The tests hold the detectors to these, and the figures in the spec and on the page come from here.
/// </summary>
public static class Trials
{
    /// <param name="FoundAfter">Seconds from the fault's beginning to its finding, or -1 when it was not found before the limit.</param>
    /// <param name="LimitAfter">Seconds from the fault's beginning to the line tripping at an alarm limit, or -1 when it never does (a dead sensor).</param>
    /// <param name="Others">Findings on the plant that the fault does not explain.</param>
    public sealed record Lead(Trouble Trouble, int FoundAfter, int LimitAfter, Method Method, Gauge Gauge, int Others, string What = "")
    {
        public int Early => LimitAfter - FoundAfter;
    }

    public const int OnsetSecond = 240;

    /// <summary>One fault on an otherwise healthy plant that nobody touches.</summary>
    /// <param name="seconds">How long the plant is watched after the fault began, unless its line trips first. A dead sensor never trips its line, so a short watch is enough for one.</param>
    public static Lead Run(Trouble trouble, ulong seed, int line = 1, Gauge dead = Gauge.CoolantTemp, int seconds = 600)
    {
        var watch = new Watch(new SimFeed(seed, [new Fault(trouble, line, OnsetSecond * Plants.TicksPerSecond, dead)]));
        Span<float> readings = stackalloc float[Plants.Lines * Plants.PerLine];
        var limit = -1;

        for (var tick = 0; tick < (OnsetSecond + seconds) * Plants.TicksPerSecond && limit < 0; tick++)
        {
            watch.Step(readings);

            if (watch.LineOf(line).IsTripped)
            {
                limit = watch.Second - OnsetSecond;
            }
        }

        var found = watch.Findings.FirstOrDefault(f => f.Line == line && f.Method != Method.Limit && Explains(trouble, f, dead));
        var others = watch.Findings.Count(f => f.Line != line || !Explains(trouble, f, dead) && f.Method != Method.Limit);
        return new Lead(trouble, found == null ? -1 : found.At - OnsetSecond, limit, found?.Method ?? Method.Limit, found?.Gauge ?? Gauge.Speed, others, string.Join("; ", watch.Findings.Select(f => $"L{f.Line} {f.Gauge} {f.Method} at {f.At - OnsetSecond} {f.Stage} {f.End}")));
    }

    /// <summary>Whether a finding is on the part that a fault acts on.</summary>
    public static bool Explains(Trouble trouble, Finding finding, Gauge dead) => trouble switch
    {
        Trouble.BearingWear => finding.Part == Part.Spindle,
        Trouble.SensorDrift => finding.Part == Part.Dryer,
        Trouble.FilterClog => finding.Part == Part.Coolant,
        Trouble.SlowLeak => finding.Part is Part.Hydraulics or Part.Spindle,
        _ => finding.Method == Method.FlatLine && finding.Gauge == dead,
    };

    /// <summary>How many findings a plant with nothing wrong gives in a stretch of time. Every one of them is a false alarm.</summary>
    public static int FalseAlarms(ulong seed, int seconds)
    {
        var watch = new Watch(new SimFeed(seed, []));
        Span<float> readings = stackalloc float[Plants.Lines * Plants.PerLine];

        for (var tick = 0; tick < seconds * Plants.TicksPerSecond; tick++)
        {
            watch.Step(readings);
        }

        return watch.Findings.Count;
    }

    /// <summary>What somebody does to a line while a fault develops on it.</summary>
    public enum Doing
    {
        Slow,

        /// <summary>Slows the line, and puts it back to full speed two and a half minutes later.</summary>
        SlowThenFullSpeed,

        /// <summary>Stops the line, which is mended while it stands and starts again by itself.</summary>
        Stop,

        /// <summary>Sends someone to look, who mends what can be mended while the line runs.</summary>
        Look,

        /// <summary>Nothing: the line trips at its alarm limit, is mended and starts again.</summary>
        Nothing,
    }

    /// <param name="IsFound">The fault was found at all.</param>
    /// <param name="FalseFindings">Findings that the fault does not explain, and findings that began after the fault had been mended: a finding raised by the action itself.</param>
    /// <param name="FalseEndings">Findings that ended as "back to normal" while the fault was still developing.</param>
    /// <param name="NeverEnded">Findings that were still open five minutes after the fault had been mended.</param>
    public sealed record Outcome(bool IsFound, int FalseFindings, int FalseEndings, int NeverEnded, string What);

    /// <summary>One fault on an otherwise healthy plant, and one thing that somebody does about it, 35 to 160 seconds after it began. The plant is then watched for 15 minutes.</summary>
    public static Outcome Acted(Trouble trouble, Doing doing, ulong seed, Gauge dead = Gauge.CoolantTemp)
    {
        const int line = 1;
        const int end = OnsetSecond + 900;
        var feed = new SimFeed(seed, [new Fault(trouble, line, OnsetSecond * Plants.TicksPerSecond, dead)]);
        var watch = new Watch(feed);
        var at = OnsetSecond + 35 + (int)(seed % 6) * 25;
        var isDeveloping = new bool[end + 2];
        Span<float> readings = stackalloc float[Plants.Lines * Plants.PerLine];

        while (watch.Second < end)
        {
            if (watch.Tick % Plants.TicksPerSecond == 0)
            {
                var second = watch.Second;
                isDeveloping[second] = feed.IsDeveloping(line, trouble);

                if (second == at && doing != Doing.Nothing)
                {
                    watch.Take(new Taken(watch.Tick, doing switch { Doing.Stop => Act.Stop, Doing.Look => Act.SendToLook, _ => Act.Slow }, line, 0, "sam"));
                }

                if (second == at + 150 && doing == Doing.SlowThenFullSpeed)
                {
                    watch.Take(new Taken(watch.Tick, Act.FullSpeed, line, 0, "sam"));
                }
            }

            watch.Step(readings);
        }

        var mendedAt = Array.FindIndex(isDeveloping, OnsetSecond + 1, d => !d);
        int falseFindings = 0, falseEndings = 0, neverEnded = 0;

        foreach (var finding in watch.Findings)
        {
            var isExplained = finding.Line == line && (Explains(trouble, finding, dead) || finding.Part == Part.Quality && trouble != Trouble.DeadSensor);
            falseFindings += !isExplained || finding.At < OnsetSecond || mendedAt >= 0 && finding.At > mendedAt + 2 ? 1 : 0;
            falseEndings += finding.End is Ending.Cleared or Ending.Fixed && isDeveloping[Math.Min(finding.EndAt, end)] ? 1 : 0;
            neverEnded += finding.IsOpen && mendedAt >= 0 && end - mendedAt > 300 ? 1 : 0;
        }

        return new Outcome(watch.Findings.Any(f => f.Line == line && Explains(trouble, f, dead)), falseFindings, falseEndings, neverEnded,
            $"{trouble} {doing} seed {seed}, done {at - OnsetSecond} s in, mended at {mendedAt - OnsetSecond}: " + string.Join("; ", watch.Findings.Select(f => $"L{f.Line} {f.Gauge} {f.Method} at {f.At - OnsetSecond} {f.Stage} {f.End}@{f.EndAt - OnsetSecond}")));
    }
}

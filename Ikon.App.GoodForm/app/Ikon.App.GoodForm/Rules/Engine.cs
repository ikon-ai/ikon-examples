/// <summary>A fault found in a rep.</summary>
/// <param name="Severity">0 when the fault is only just there, 1 when it costs its full weight.</param>
public sealed record Found(Fault Fault, double Severity);

/// <summary>One counted rep, or one piece of a hold.</summary>
/// <param name="No">Counting from 1.</param>
/// <param name="Start">Seconds into the set.</param>
/// <param name="Peak">The farthest point it reached, in degrees of travel. 0 for a piece of a hold.</param>
/// <param name="Score">From 0 to 100.</param>
/// <param name="Faults">What was wrong, the one that matters most first.</param>
/// <param name="Unjudged">What could not be judged, because the person was turned the wrong way for it or a joint was hidden.</param>
public sealed record Rep(int No, double Start, double End, double Peak, int Score, IReadOnlyList<Found> Faults, IReadOnlyList<Fault> Unjudged)
{
    public double Seconds => End - Start;

    public bool Has(Fault fault) => Faults.Any(f => f.Fault == fault);
}

/// <summary>Something that happened in a set.</summary>
public abstract record Happened;

/// <summary>The joints that the movement is measured by are in sight and the body is at rest, so reps count from now.</summary>
public sealed record GotReady(bool IsFirst) : Happened;

/// <param name="Clip">The frames of the rep, with a moment before it.</param>
public sealed record RepDone(Rep Rep, IReadOnlyList<Frame> Clip) : Happened;

/// <summary>Somebody went part of the way and came back. It is not a rep.</summary>
public sealed record NotCounted(double Peak) : Happened;

/// <summary>The body went out of sight or the set ended in the middle of a rep, so nobody knows how it ended. It is not a rep.</summary>
public sealed record LostRep : Happened;

/// <summary>The body has been out of sight, or out of position, for a second.</summary>
public sealed record WentHidden : Happened;

public sealed record HoldBegan : Happened;

/// <summary>The position of a hold was left.</summary>
public sealed record HoldEnded(double Held) : Happened;

/// <summary>What the page shows while somebody moves.</summary>
/// <param name="Travel">How far into the rep, in degrees. Null while the body is not seen.</param>
/// <param name="Now">The faults that are happening in this frame.</param>
/// <param name="Angles">For each angle the movement shows, the left and the right one in degrees. Null where it is not seen.</param>
/// <param name="Held">Seconds a hold has lasted.</param>
public sealed record Live(double? Travel, bool IsMoving, bool IsReady, IReadOnlyList<Fault> Now, double?[] Angles, double Held);

/// <summary>Counts reps and finds what is wrong with each, one frame at a time. It reads no clock: time is what the frames say.</summary>
public sealed class Engine
{
    /// <summary>Jitter of the tracker is smoothed over about this long.</summary>
    private const double Smooth = 0.08;

    /// <summary>Which way is up is learned over about this long of standing tall.</summary>
    private const double UpOver = 0.3;

    /// <summary>The body must be in sight this long, and then at rest, before reps count.</summary>
    private const double SettleFor = 0.5;

    /// <summary>Out of sight this long, a rep that was going on is lost.</summary>
    private const double HiddenAfter = 1.0;

    /// <summary>Nobody finishes a rep faster than this. Anything shorter is the tracker jumping.</summary>
    private const double ShortestRep = 0.3;

    /// <summary>A hold begins after this long in position, and ends after this long out of it.</summary>
    private const double HoldAfter = 1.0;
    private const double HoldLeftAfter = 1.5;

    /// <summary>The frames kept from before a rep, so that its replay starts at rest.</summary>
    private const int LeadFrames = 6;

    private enum Doing
    {
        Waiting,
        Resting,
        Moving,
    }

    private sealed record Sample(Pose Pose, Frame Frame, double Travel);

    private readonly MoveSpec _spec;
    private readonly Vec3[] _joints = new Vec3[Frame.Count];
    private readonly double[] _seen = new double[Frame.Count];
    private readonly List<Sample> _samples = [];
    private readonly Queue<Frame> _lead = new();
    private Vec3 _up = Vec3.PictureUp;
    private Doing _doing = Doing.Waiting;
    private Pose? _rest;
    private bool _hasFrame;
    private bool _wasReady;
    private bool _toldHidden = true;
    private double _lastT = double.NegativeInfinity;
    private double _seenSince = double.NaN;
    private double _hiddenSince = double.NaN;
    private double _began;
    private double _peak;
    private double _pieceHeld;

    public Engine(Movement movement)
    {
        _spec = MoveRules.Of(movement);
    }

    public int Reps { get; private set; }

    /// <summary>Tries that did not go far enough to count.</summary>
    public int NotCounted { get; private set; }

    /// <summary>Reps that were lost because the body went out of sight or the set ended.</summary>
    public int Lost { get; private set; }

    /// <summary>Seconds a hold has lasted in all.</summary>
    public double Held { get; private set; }

    public bool IsMoving => _doing == Doing.Moving;

    /// <summary>The time of the frame at which the person last stopped moving or came into sight. NaN while they move or are not seen.</summary>
    public double RestingSince { get; private set; } = double.NaN;

    /// <summary>The time from which nobody has been seen, or in position for a hold. NaN while somebody is.</summary>
    public double HiddenSince => _hiddenSince;

    public double LastT => _hasFrame ? _lastT : 0;

    /// <summary>Takes the next frame. One that is not later than the last is ignored.</summary>
    public (Live Live, IReadOnlyList<Happened> Events) Step(Frame frame)
    {
        if (frame.T <= _lastT || frame.Joints.Length != Frame.Count || frame.Seen.Length != Frame.Count)
        {
            return (new Live(null, IsMoving, _doing != Doing.Waiting, [], new double?[_spec.Angles.Count * 2], Held), []);
        }

        var events = new List<Happened>();
        var dt = _hasFrame ? frame.T - _lastT : 0;
        SmoothJoints(frame, dt);

        // Copies, because a rep is judged from its frames when it is over
        var smooth = new Frame(frame.T, [.. _joints], [.. _seen]);
        _lastT = frame.T;
        _hasFrame = true;
        LearnUp(new Pose(frame.T, smooth.Joints, smooth.Seen, _up), dt);
        var pose = new Pose(frame.T, smooth.Joints, smooth.Seen, _up);

        var travel = _spec.Travel(pose);

        // A long silence between two frames is time in which nobody saw the body
        var isSeen = travel != null && dt <= HiddenAfter;

        if (isSeen)
        {
            _hiddenSince = double.NaN;
            _seenSince = double.IsNaN(_seenSince) ? frame.T : _seenSince;
        }
        else
        {
            _seenSince = double.NaN;
            _hiddenSince = double.IsNaN(_hiddenSince) ? frame.T - (travel != null ? dt : 0) : _hiddenSince;
        }

        if (_spec.IsHold)
        {
            StepHold(pose, smooth, isSeen, dt, events);
        }
        else
        {
            StepReps(pose, smooth, isSeen ? travel : null, events);
        }

        return (new Live(travel, IsMoving, _doing != Doing.Waiting, FaultsNow(pose, travel), AnglesOf(pose), Held), events);
    }

    /// <summary>Ends the set. A rep that was going on is not a rep, and a piece of a hold that is long enough is judged.</summary>
    public IReadOnlyList<Happened> Finish()
    {
        var events = new List<Happened>();

        if (_spec.IsHold && _doing == Doing.Moving)
        {
            EndHold(events);
        }
        else if (_doing == Doing.Moving)
        {
            // Nobody saw how it ended
            Lost++;
            events.Add(new LostRep());
        }

        _doing = Doing.Waiting;
        _samples.Clear();
        return events;
    }

    private void SmoothJoints(Frame frame, double dt)
    {
        var keep = _hasFrame ? Math.Exp(-dt / Smooth) : 0;

        for (var j = 0; j < Frame.Count; j++)
        {
            var isSeen = frame.Seen[j] >= Frame.SeenEnough;

            // A joint that comes back into sight starts where it is, not where it was last seen
            var k = isSeen && _seen[j] >= Frame.SeenEnough ? keep : 0;

            if (isSeen)
            {
                _joints[j] = _joints[j] * k + frame.Joints[j] * (1 - k);
            }

            _seen[j] = frame.Seen[j];
        }
    }

    /// <summary>Somebody who stands tall between reps shows which way is up, however the camera is tipped.</summary>
    private void LearnUp(Pose pose, double dt)
    {
        // Not during a rep: a trunk that leans in a rep must not become the new upright
        if (!_spec.Stands || _doing == Doing.Moving || !MoveRules.IsTall(pose) || pose.Shoulders is not { } shoulders || !pose.Sees(Joint.LAnkle, Joint.RAnkle))
        {
            return;
        }

        var tall = (shoulders - (pose[Joint.LAnkle] + pose[Joint.RAnkle]) / 2).Unit;

        // Farther off than a camera is ever tipped: that is somebody lying down, not standing
        if (Vec3.Between(tall, Vec3.PictureUp) < 35)
        {
            var keep = Math.Exp(-Math.Max(dt, 0.01) / UpOver);
            _up = (_up * keep + tall * (1 - keep)).Unit;
        }
    }

    private void StepReps(Pose pose, Frame frame, double? travel, List<Happened> events)
    {
        if (travel is not { } at)
        {
            if (!double.IsNaN(_hiddenSince) && pose.T - _hiddenSince >= HiddenAfter)
            {
                GoHidden(events);
            }

            return;
        }

        switch (_doing)
        {
            case Doing.Waiting:
                if (at < _spec.Back && pose.T - _seenSince >= SettleFor)
                {
                    _doing = Doing.Resting;
                    _rest = pose;
                    _toldHidden = false;
                    RestingSince = pose.T;
                    events.Add(new GotReady(!_wasReady));
                    _wasReady = true;
                }

                break;

            case Doing.Resting:
                if (at >= _spec.Begin)
                {
                    _doing = Doing.Moving;
                    _samples.Clear();
                    _samples.Add(new Sample(pose, frame, at));
                    _began = pose.T;
                    _peak = at;
                    RestingSince = double.NaN;
                }
                else
                {
                    if (at <= _spec.Back)
                    {
                        _rest = pose;
                    }

                    _lead.Enqueue(frame);

                    while (_lead.Count > LeadFrames)
                    {
                        _lead.Dequeue();
                    }
                }

                break;

            case Doing.Moving:
                _samples.Add(new Sample(pose, frame, at));
                _peak = Math.Max(_peak, at);

                if (at <= _spec.Back)
                {
                    EndRep(pose.T, events);
                }

                break;
        }
    }

    private void EndRep(double now, List<Happened> events)
    {
        _doing = Doing.Resting;
        RestingSince = now;

        if (now - _began >= ShortestRep)
        {
            if (_peak >= _spec.Counts)
            {
                var found = Judge(_samples.Where(s => s.Travel >= _peak * 0.85).ToList());

                if (_peak < _spec.Clean)
                {
                    found.Faults.Add(new Found(Fault.Shallow, Math.Clamp((_spec.Clean - _peak) / (_spec.Clean - _spec.Counts), 0, 1)));
                }

                Reps++;
                events.Add(new RepDone(Scoring.Rep(_spec, Reps, _began, now, _peak, found.Faults, found.Unjudged), [.. _lead, .. _samples.Select(s => s.Frame)]));
            }
            else
            {
                NotCounted++;
                events.Add(new NotCounted(_peak));
            }
        }

        _lead.Clear();
        _samples.Clear();
    }

    private void GoHidden(List<Happened> events)
    {
        if (_doing == Doing.Moving)
        {
            Lost++;
            events.Add(new LostRep());
        }

        _doing = Doing.Waiting;
        _samples.Clear();
        _lead.Clear();
        RestingSince = double.NaN;

        if (!_toldHidden)
        {
            _toldHidden = true;
            events.Add(new WentHidden());
        }
    }

    private void StepHold(Pose pose, Frame frame, bool isIn, double dt, List<Happened> events)
    {
        if (_doing != Doing.Moving)
        {
            if (isIn && pose.T - _seenSince >= HoldAfter)
            {
                _doing = Doing.Moving;
                _rest = pose;
                _samples.Clear();
                _pieceHeld = 0;
                _began = pose.T;
                RestingSince = double.NaN;
                events.Add(new HoldBegan());
            }

            return;
        }

        if (!isIn)
        {
            if (pose.T - _hiddenSince >= HoldLeftAfter)
            {
                EndHold(events);
            }

            return;
        }

        Held += dt;
        _pieceHeld += dt;
        _samples.Add(new Sample(pose, frame, 0));

        if (_pieceHeld >= MoveRules.HoldPiece)
        {
            EndPiece(pose.T, events);
        }
    }

    private void EndHold(List<Happened> events)
    {
        // A last piece of less than half the usual length says too little to be judged. Its seconds are in Held all the same
        if (_pieceHeld >= MoveRules.HoldPiece / 2)
        {
            EndPiece(_lastT, events);
        }

        _doing = Doing.Waiting;
        _samples.Clear();
        RestingSince = _lastT;
        events.Add(new HoldEnded(Held));
    }

    private void EndPiece(double now, List<Happened> events)
    {
        var found = Judge(_samples);
        Reps++;

        // A piece lasts as long as the position was held in it. The last one may be short, and the time after getting up is not part of it
        events.Add(new RepDone(Scoring.Rep(_spec, Reps, _began, _began + _pieceHeld, 0, found.Faults, found.Unjudged), [.. _samples.Select(s => s.Frame)]));
        _samples.Clear();
        _pieceHeld = 0;
        _began = now;
    }

    /// <param name="deep">The frames of the deepest part of a rep, or all the frames of a piece of a hold.</param>
    private (List<Found> Faults, List<Fault> Unjudged) Judge(List<Sample> deep)
    {
        var (faults, unjudged) = (new List<Found>(), new List<Fault>());

        foreach (var check in _spec.Checks)
        {
            var frames = check.Zone == Zone.Deep ? deep : _samples;
            var measures = frames.Where(s => check.CanJudge(s.Pose.Facing)).Select(s => check.Measure(s.Pose, _rest!)).OfType<double>().ToList();

            // Seen in too few frames to say anything
            if (measures.Count < Math.Max(2, frames.Count / 3))
            {
                unjudged.Add(check.Fault);
                continue;
            }

            var measure = check.Zone == Zone.Deep
                ? measures.Average()
                : measures.OrderByDescending(m => m).Take(Math.Max(2, measures.Count / 5)).Average();

            if (measure >= check.Limit)
            {
                faults.Add(new Found(check.Fault, check.Severity(measure)));
            }
        }

        return (faults, unjudged);
    }

    private IReadOnlyList<Fault> FaultsNow(Pose pose, double? travel)
    {
        if (_doing != Doing.Moving || _rest == null || travel is not { } at)
        {
            return [];
        }

        return [.. _spec.Checks
            .Where(c => (c.Zone == Zone.Whole || at >= _spec.Counts * 0.7) && c.CanJudge(pose.Facing) && c.Measure(pose, _rest) >= c.Limit)
            .Select(c => c.Fault)];
    }

    private double?[] AnglesOf(Pose pose)
    {
        var angles = new double?[_spec.Angles.Count * 2];

        for (var i = 0; i < _spec.Angles.Count; i++)
        {
            var angle = _spec.Angles[i];
            angles[i * 2] = pose.Angle(angle.A, angle.At, angle.C);
            angles[i * 2 + 1] = pose.Angle(Mirror(angle.A), Mirror(angle.At), Mirror(angle.C));
        }

        return angles;
    }

    /// <summary>The same joint on the other side. Left joints have odd numbers, and the right one follows each.</summary>
    public static Joint Mirror(Joint joint) => joint == Joint.Nose ? joint : (int)joint % 2 == 1 ? joint + 1 : joint - 1;
}

/// <summary>How a rep is scored, and which of its faults matters most.</summary>
public static class Scoring
{
    /// <summary>The points a fault costs: half its weight for being there, and the rest by how bad it is.</summary>
    public static double Cost(MoveSpec spec, Found found) =>
        (found.Fault == Fault.Shallow ? MoveSpec.ShallowWeight : spec.CheckOf(found.Fault)?.Weight ?? 0) * (0.5 + 0.5 * found.Severity);

    public static Rep Rep(MoveSpec spec, int no, double start, double end, double peak, IReadOnlyList<Found> faults, IReadOnlyList<Fault> unjudged)
    {
        var order = spec.Faults.ToList();

        // The costliest first, and among equals the one the movement lists first
        var sorted = faults.OrderByDescending(f => Cost(spec, f)).ThenBy(f => order.IndexOf(f.Fault)).ToList();
        var score = (int)Math.Round(Math.Max(0, 100 - sorted.Sum(f => Cost(spec, f))));
        return new Rep(no, start, end, peak, score, sorted, unjudged);
    }
}

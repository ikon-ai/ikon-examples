/// <summary>A line that waits to be said, in the words of its listener.</summary>
/// <param name="Speaker">The name of a computer pilot, or null for the controller.</param>
public sealed record Queued(Said Said, Urgency Urgency, double At, double GoodFor, string? Speaker);

/// <summary>What the radio of one aeroplane says next: one line at a time, what matters most first, and never while the pilot talks.</summary>
public sealed class RadioQueue
{
    // What is said between others is heard only after a silence, and not all of it
    private const double QuietBefore = 5;
    private const double BetweenOverheard = 28;

    // Seconds from the release of the button until its words are there. Without a limit a lost message would silence the radio for good
    private const double LongestHearing = 8;

    private readonly Lock _gate = new();
    private readonly List<Queued> _waiting = [];
    private double _quietSince;
    private double _overheardAt;
    private bool _isHolding;
    private double _hearsUntil;
    private int _answering;
    private Queued? _playing;
    private TaskCompletionSource _cut = Cuttable();

    public RadioQueue(double now) => (_quietSince, _overheardAt) = (now, now);

    public void Add(Queued line, double now)
    {
        lock (_gate)
        {
            if (line.Urgency == Urgency.Overheard && (now - _overheardAt < BetweenOverheard || now - _quietSince < QuietBefore))
            {
                return;
            }

            _waiting.Add(line);

            if (line.Urgency == Urgency.Now && _playing is { Urgency: < Urgency.Now })
            {
                _cut.TrySetResult();
            }
        }
    }

    /// <summary>Takes the next line to say, or null when there is none or somebody is talking.</summary>
    /// <returns>The line, and a task that finishes when the line has to stop, for the pilot or for something urgent.</returns>
    public (Queued Line, Task Cut)? Next(double now)
    {
        lock (_gate)
        {
            _waiting.RemoveAll(q => now - q.At > q.GoodFor);

            if (_playing != null || IsPilotBusy(now) || _waiting.OrderByDescending(q => q.Urgency).ThenByDescending(q => q.At).FirstOrDefault() is not { } next)
            {
                return null;
            }

            // Of two pieces of advice only the newer one counts
            _waiting.RemoveAll(q => q == next || (q.Urgency == next.Urgency && q.GoodFor < 4));
            _playing = next;
            _cut = Cuttable();

            if (next.Urgency == Urgency.Overheard)
            {
                _overheardAt = now;
            }

            return (next, _cut.Task);
        }
    }

    public void Finish(double now)
    {
        lock (_gate)
        {
            (_playing, _quietSince) = (null, now);
        }
    }

    // ---------- the pilot ----------

    /// <summary>The pilot presses or releases the talk button.</summary>
    public void Hold(bool isHolding, double now)
    {
        lock (_gate)
        {
            _isHolding = isHolding;
            _hearsUntil = isHolding ? 0 : now + LongestHearing;
            _cut.TrySetResult();
        }
    }

    /// <summary>The words of the last release are there, or there were none.</summary>
    public void Heard()
    {
        lock (_gate)
        {
            _hearsUntil = 0;
        }
    }

    /// <summary>An answer to the pilot is being made. Every call needs its own <see cref="Answered"/>, so an early answer doesn't end the wait for a later one.</summary>
    public void Answering()
    {
        lock (_gate)
        {
            _answering++;
            _cut.TrySetResult();
        }
    }

    public void Answered()
    {
        lock (_gate)
        {
            _answering--;
        }
    }

    /// <summary>Drops what waited while the pilot and the controller talked, because it is old now.</summary>
    public void DropOld()
    {
        lock (_gate)
        {
            _waiting.RemoveAll(q => q.Urgency < Urgency.ToYou || q.GoodFor < 4);
        }
    }

    public bool IsBusy(double now)
    {
        lock (_gate)
        {
            return IsPilotBusy(now);
        }
    }

    private bool IsPilotBusy(double now) => _isHolding || now < _hearsUntil || _answering > 0;

    private static TaskCompletionSource Cuttable() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>The outing the rider asked to start, kept while they decide about the one before it.</summary>
public sealed record PlannedStart(ActivityKind Kind, bool Simulated, string RouteId, string Preset);

/// <summary>
/// Holds the finished outing that waits for the rider to publish or discard it, and a new outing the
/// rider asks to start meanwhile. The waiting outing's row is already in the database, so if it were
/// dropped from memory, it would come back at the publish gate on the rider's next join. It is released
/// only when the rider publishes or discards it, and the caller deletes a discarded outing's row before
/// it lets the outing go, so a join meanwhile cannot restore it from the row. A new start is held until
/// the rider has done one of the two.
/// </summary>
/// <remarks>Not thread-safe: the app calls it under its session lock.</remarks>
public sealed class PublishGate
{
    public PendingPublication? Pending { get; private set; }

    /// <summary>A start is waiting for the rider to publish or discard <see cref="Pending"/>.</summary>
    public bool Asking => Pending != null && _heldStart != null;

    private PlannedStart? _heldStart;

    public void Hold(PendingPublication pending) => Pending = pending;

    /// <summary>Replaces the pending outing with a revised copy, such as one with the AI's write-up.</summary>
    public bool Revise(PendingPublication revised)
    {
        if (Pending?.Activity.Id != revised.Activity.Id)
        {
            return false;
        }

        Pending = revised;
        return true;
    }

    /// <summary>True when the start can go ahead now; otherwise it is held until the rider decides.</summary>
    public bool RequestStart(PlannedStart start)
    {
        if (Pending == null)
        {
            return true;
        }

        _heldStart = start;
        return false;
    }

    /// <summary>
    /// The rider closed the dialog without choosing: the outing stays at the publish gate and nothing
    /// starts.
    /// </summary>
    public void CancelStart() => _heldStart = null;

    /// <summary>The outing whose row the caller has deleted, and the start held for it.</summary>
    public (PendingPublication? Discarded, PlannedStart? Then) Discard()
    {
        var discarded = Pending;
        var then = _heldStart;
        Pending = null;
        _heldStart = null;
        return (discarded, then);
    }

    /// <summary>The start held for the outing just published, or null when none was.</summary>
    public PlannedStart? Published(string activityId)
    {
        if (Pending?.Activity.Id != activityId)
        {
            return null;
        }

        var then = _heldStart;
        Pending = null;
        _heldStart = null;
        return then;
    }
}

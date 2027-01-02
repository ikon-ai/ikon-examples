/// <summary>Lets one errand at a time into a room. Two people who send at the same moment both find the room free, and only one of them may have it.</summary>
public sealed class Seat
{
    private readonly Lock _gate = new();
    private bool _isTaken;

    /// <summary>Takes the seat when nobody has it and the room is free. Whoever gets it gives it back after putting their errand into the room, and from then on the room isn't free.</summary>
    public bool TryTake(Func<bool> isFree)
    {
        lock (_gate)
        {
            if (_isTaken || !isFree())
            {
                return false;
            }

            _isTaken = true;
            return true;
        }
    }

    public void GiveBack()
    {
        lock (_gate)
        {
            _isTaken = false;
        }
    }
}

/// <summary>What each person has used today. It is counted for the person, not the room, and it is the same in all their rooms.</summary>
public partial class PointerApp
{
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Looks, int Letters, int Seconds, int Checks);

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    // Whose saved count has been read, and what those have used whose count hasn't. Writing before reading would begin their day again
    private readonly HashSet<string> _counted = [];
    private readonly Dictionary<string, Allowance> _uncounted = [];
    private readonly Lock _counting = new();

    // Nobody waits longer than this for a count
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(3);

    private static int Today => DateOnly.FromDateTime(DateTime.UtcNow).DayNumber;

    private static Allowance Saved(Used? used) => (used is { } u ? new Allowance(u.Day, u.Looks, u.Letters, u.Seconds, u.Checks) : new Allowance(Today)).On(Today);

    /// <summary>Reads what a person has used, once. When that fails the help goes on, and the next look tries to read it again.</summary>
    private async Task ReadUseAsync(string userId)
    {
        lock (_counting)
        {
            if (_counted.Contains(userId))
            {
                return;
            }
        }

        try
        {
            await _used.LoadForAsync(userId).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"What {FolderOf(userId)} has used today could not be read, it is tried again later: {e.Message}");
            return;
        }

        lock (_counting)
        {
            _counted.Add(userId);

            if (_uncounted.Remove(userId, out var waiting))
            {
                Add(userId, waiting.On(Today));
            }
        }
    }

    private bool Has(string userId, Costly what)
    {
        lock (_counting)
        {
            var saved = Saved(_counted.Contains(userId) ? _used.ValueFor(userId) : null);
            return saved.And(_uncounted.GetValueOrDefault(userId).On(Today)).Has(what);
        }
    }

    private void Use(string userId, Costly what, int amount = 1)
    {
        lock (_counting)
        {
            if (_counted.Contains(userId))
            {
                Add(userId, new Allowance(Today).Use(what, amount));
            }
            else
            {
                _uncounted[userId] = _uncounted.GetValueOrDefault(userId).On(Today).Use(what, amount);
            }
        }
    }

    // Added to the newest value, because another room of the same person may have counted meanwhile
    private void Add(string userId, Allowance more) =>
        _used.UpdateFor(userId, old =>
        {
            var sum = Saved(old).And(more);
            return new Used(sum.Day, sum.Looks, sum.Letters, sum.Seconds, sum.Checks);
        });

    private void ForgetUse(string userId)
    {
        lock (_counting)
        {
            _counted.Remove(userId);
            _uncounted.Remove(userId);
        }

        _used.ClearFor(userId);
    }

    /// <summary>The safety check, counted for the person who made the text or the pictures.</summary>
    private async Task<bool> IsFitAsync(string userId, string words, IReadOnlyCollection<byte[]> pictures)
    {
        if (!Has(userId, Costly.Check))
        {
            throw new UserException("The safety check has reached today's limit. Try again tomorrow.");
        }

        Use(userId, Costly.Check, 1 + pictures.Count);
        return await Guard.IsFitAsync(words, pictures);
    }
}

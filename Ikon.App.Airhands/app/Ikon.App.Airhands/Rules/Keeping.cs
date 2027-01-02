/// <summary>Saves what belongs to a person. After they delete their data, a save that began before the deletion is refused.</summary>
public sealed class Keeping
{
    private sealed class Line
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public DateTimeOffset ForgottenAt { get; set; } = DateTimeOffset.MinValue;
    }

    private readonly ConcurrentDictionary<string, Line> _people = new();

    /// <param name="begunAt">When the thing began, such as a piece that is being kept.</param>
    public bool IsForgotten(string userId, DateTimeOffset begunAt) => _people.TryGetValue(userId, out var line) && begunAt <= line.ForgottenAt;

    /// <returns>Whether it was written. It isn't when the person was forgotten after it began.</returns>
    public async Task<bool> SaveAsync(string userId, DateTimeOffset begunAt, Func<Task> save)
    {
        var line = LineOf(userId);
        await line.Gate.WaitAsync();

        try
        {
            if (IsForgotten(userId, begunAt))
            {
                return false;
            }

            await save();
            return true;
        }
        finally
        {
            line.Gate.Release();
        }
    }

    /// <summary>Waits for the save that is going on, and deletes its result with the rest. Any other save that began before the deletion is refused.</summary>
    public async Task ForgetAsync(string userId, DateTimeOffset now, Func<Task> delete)
    {
        var line = LineOf(userId);
        line.ForgottenAt = now > line.ForgottenAt ? now : line.ForgottenAt;
        await line.Gate.WaitAsync();

        try
        {
            await delete();
        }
        finally
        {
            line.Gate.Release();
        }
    }

    private Line LineOf(string userId) => _people.GetOrAdd(userId, _ => new Line());
}

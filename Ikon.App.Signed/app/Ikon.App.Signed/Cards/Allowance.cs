/// <summary>
/// What each person may still use today. It takes from the count in the database in blocks, so that not every use waits for the database. What is left of
/// a block when the app stops is lost.
/// </summary>
/// <param name="block">How much is taken at once.</param>
public sealed class Allowance(int block)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, int> _left = [];

    /// <param name="reserve">Adds a block to the person's count of the day, and throws when that is too much.</param>
    public async Task UseAsync(string userId, Func<string, Task> reserve)
    {
        await _gate.WaitAsync();

        try
        {
            if (_left.GetValueOrDefault(userId) == 0)
            {
                await reserve(userId);
                _left[userId] = block;
            }

            _left[userId]--;
        }
        finally
        {
            _gate.Release();
        }
    }
}

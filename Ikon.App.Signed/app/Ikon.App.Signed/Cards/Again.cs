/// <summary>Tries something again after it failed.</summary>
public static class Again
{
    /// <param name="waits">How long to wait before each try.</param>
    /// <returns>Null when it worked, or why the last try failed.</returns>
    public static async Task<Exception?> TryAsync(Func<Task> work, IReadOnlyList<TimeSpan> waits)
    {
        Exception? failure = null;

        foreach (var wait in waits)
        {
            await Task.Delay(wait);

            try
            {
                await work();
                return null;
            }
            catch (Exception e)
            {
                failure = e;
            }
        }

        return failure;
    }
}

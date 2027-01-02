/// <summary>The comics that are being made. A comic that is removed stops being made there and then, so that no more pictures of it are paid for.</summary>
public sealed class Workshop
{
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _making = new();

    /// <summary>One comic that is being made.</summary>
    public sealed class Job(Workshop workshop, string storyId, CancellationTokenSource source) : IDisposable
    {
        /// <summary>Ends with the game, and when the comic is removed.</summary>
        public CancellationToken Stop { get; } = source.Token;

        public void Dispose()
        {
            workshop._making.TryRemove(new(storyId, source));
            source.Dispose();
        }
    }

    /// <param name="game">Ends with the game the comic is for.</param>
    public Job Begin(string storyId, CancellationToken game)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(game);
        _making[storyId] = source;
        return new Job(this, storyId, source);
    }

    /// <summary>Stops the making of a comic that has been removed. A comic that is finished is not there any more.</summary>
    public void Stop(string storyId)
    {
        if (_making.TryGetValue(storyId, out var source))
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // It was finished at the same moment
            }
        }
    }
}

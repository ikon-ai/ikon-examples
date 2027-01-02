/// <summary>The last things that were made, by name, so that nobody pays twice for the same. What failed or was cancelled is made again.</summary>
public sealed class Clips<T>(int most)
{
    private readonly Lock _gate = new();
    private readonly LinkedList<(string Key, Task<T> Clip)> _all = [];

    public Task<T> Get(string key, Func<Task<T>> make)
    {
        lock (_gate)
        {
            for (var node = _all.First; node != null; node = node.Next)
            {
                if (node.Value.Key != key)
                {
                    continue;
                }

                _all.Remove(node);

                if (!node.Value.Clip.IsCompleted || node.Value.Clip.IsCompletedSuccessfully)
                {
                    _all.AddFirst(node);
                    return node.Value.Clip;
                }

                break;
            }

            var clip = make();
            _all.AddFirst((key, clip));

            if (_all.Count > most)
            {
                _all.RemoveLast();
            }

            return clip;
        }
    }
}

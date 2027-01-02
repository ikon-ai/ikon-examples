using System.Collections.Concurrent;

/// <summary>The words that friends may see. A word goes to them only after a check has passed it: what the check refuses, or can't check, is held back.</summary>
/// <param name="isFit">The check. It throws when it doesn't work.</param>
public sealed class Screened(Func<string, Task<bool>> isFit)
{
    private const int MostKnown = 200;

    private readonly ConcurrentDictionary<string, bool> _known = new(StringComparer.Ordinal);

    /// <returns>The same words, or null when they are held back.</returns>
    public async Task<string?> PassAsync(string words)
    {
        if (words.Length == 0)
        {
            return words;
        }

        if (!_known.TryGetValue(words, out var isPassed))
        {
            try
            {
                isPassed = await isFit(words);
            }
            catch (Exception)
            {
                // The check has logged why. The answer isn't remembered, so the next time asks again
                return null;
            }

            if (_known.Count >= MostKnown)
            {
                _known.Clear();
            }

            _known[words] = isPassed;
        }

        return isPassed ? words : null;
    }
}

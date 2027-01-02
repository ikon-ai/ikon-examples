/// <summary>
/// What the checks said of a walk's texts. A result is kept under a hash of its text, so that the store has it beside the walk without a second
/// copy of anybody's words, and a walk that starts again checks nothing that was checked before.
/// </summary>
public sealed class Checked
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _fit = new();

    public Checked()
    {
    }

    /// <param name="stored">The results as the store has them.</param>
    public Checked(IEnumerable<(string Key, bool IsFit)> stored)
    {
        foreach (var (key, isFit) in stored)
        {
            _fit[key] = isFit;
        }
    }

    /// <summary>What a result is stored under. Another text, or the same with one letter changed, has another key and is checked again.</summary>
    public static string Key(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    public void Set(string text, bool isFit) => _fit[Key(text)] = isFit;

    public bool Passed(string text) => _fit.GetValueOrDefault(Key(text));

    public bool Refused(string text) => _fit.TryGetValue(Key(text), out var isFit) && !isFit;

    /// <summary>True while no check has said anything of the text.</summary>
    public bool IsOpen(string text) => !_fit.ContainsKey(Key(text));

    public void Clear() => _fit.Clear();
}

/// <summary>Why texts of a shared walk are still unchecked, which their owner is told.</summary>
public enum Unchecked
{
    Nothing,

    /// <summary>The check did not run. It is tried again.</summary>
    Failed,

    /// <summary>The owner's checks of the day are used up.</summary>
    DayUsedUp,
}

public static class Checks
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    /// <summary>What a moderation model said. An answer without a score for any kind says nothing, so it is no pass.</summary>
    /// <returns>Null when the answer is no check.</returns>
    public static bool? IsFit(bool isFlagged, int kinds) => kinds <= 0 ? null : !isFlagged;

    /// <summary>How long to wait before a check that did not run is tried again: longer each time, so a service that is down is left alone.</summary>
    public static TimeSpan RetryAfter(int failures) =>
        failures >= 6 ? LongestWait : TimeSpan.FromSeconds(15 * Math.Pow(2, Math.Max(0, failures - 1)));

    /// <summary>Whether a whole picture that was stored before only close-ups were can be cut to one. Without a mark the page showed all of it.</summary>
    public static bool CutsOld(Snag snag) => snag is { Mark: not null, KeepsPicture: true };

    /// <summary>A close-up cut from such a picture is kept only when the check for people and papers passed it. Not looked at is not passed.</summary>
    public static bool KeepsOld(Snag snag, bool isCut, bool? isPlain) => CutsOld(snag) && isCut && isPlain == true;

    /// <summary>What the owner of a shared walk is told about the texts that others don't get yet. Null when there is nothing to tell.</summary>
    public static string? Telling(Unchecked why, int texts) => (why, texts) switch
    {
        (_, <= 0) or (Unchecked.Nothing, _) => null,
        (Unchecked.DayUsedUp, 1) => "Today's checks are used up. 1 text is checked tomorrow, and until then only you see it.",
        (Unchecked.DayUsedUp, _) => $"Today's checks are used up. {texts} texts are checked tomorrow, and until then only you see them.",
        (_, 1) => "1 text could not be checked yet, so only you see it. Snag tries again by itself.",
        _ => $"{texts} texts could not be checked yet, so only you see them. Snag tries again by itself.",
    };
}

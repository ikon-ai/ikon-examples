public enum Heard
{
    /// <summary>No words: silence, a cough, a noise.</summary>
    Nothing,

    /// <summary>Words, but the recognizer doubts some of them. The speaker is asked before anything is passed on.</summary>
    Unsure,

    Sure,
}

/// <summary>Whether what the recognizer wrote down can be passed on as what the person said.</summary>
public static class Hearing
{
    // The recognizer gives each word a number from 0 to 1. Clear speech scores above 0.9 on nearly every word; a misheard or
    // half-swallowed word scores far lower. One doubtful word can turn a sentence round ("can" and "can't"), so one is enough to ask
    public const double DoubtfulWord = 0.6;
    public const double DoubtfulOnAverage = 0.85;

    /// <summary>The words without what the recognizer writes for noise, such as "(coughs)" or "[music]".</summary>
    public static string Words(string? text) =>
        string.Join(' ', Regex.Replace(text ?? "", @"\([^)]*\)|\[[^\]]*\]", " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// What two hearings must share to be the same words: every letter, digit and mark, with only capitals and spaces evened out.
    /// "2.5 mg" and "25 mg" are different words, and so are "we'll" and "well".
    /// </summary>
    public static string Exactly(string? text) => Words(text).ToLowerInvariant();

    /// <param name="confidences">The recognizer's number for each word. Empty when it gave none, which is not a reason to be sure.</param>
    public static Heard Judge(string? text, IReadOnlyCollection<double> confidences)
    {
        if (!Words(text).Any(char.IsLetterOrDigit))
        {
            return Heard.Nothing;
        }

        if (confidences.Count == 0 || confidences.Any(c => !double.IsFinite(c)))
        {
            return Heard.Unsure;
        }

        return confidences.Min() < DoubtfulWord || confidences.Average() < DoubtfulOnAverage ? Heard.Unsure : Heard.Sure;
    }
}

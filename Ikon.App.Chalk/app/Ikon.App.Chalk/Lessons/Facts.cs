/// <summary>A sentence that says something false about the world.</summary>
/// <param name="Number">Which one, from 1, in the order of <see cref="Facts.Sentences"/>.</param>
/// <param name="Right">The same sentence without the mistake, or empty when there is none.</param>
public sealed record Slip(int Number, string Right);

/// <summary>What becomes of a step after its facts have been checked. A false sentence is never taught, and neither is one that nobody has checked.</summary>
public static partial class Facts
{
    /// <summary>Everything the teacher says in a step: the words, the ask, the hint and the praise.</summary>
    public static IReadOnlyList<string> Sentences(Step step) => [.. Fields(step).SelectMany(Split).Select(s => s.Trim())];

    /// <summary>Puts right what is false. A false sentence that nobody could put right is left out, but the hand still draws what belongs to it, because the rest of the lesson needs the drawing.</summary>
    /// <returns>The step, or null when nothing is left to teach.</returns>
    public static Step? Mend(Step step, IReadOnlyList<Slip> slips)
    {
        if (slips.Count == 0)
        {
            return step;
        }

        // Something is false, and nobody can say what
        if (slips.Any(s => s.Number < 1 || s.Number > Sentences(step).Count))
        {
            return Unchecked(step);
        }

        var number = 0;
        var fields = Fields(step).Select(field => string.Concat(Split(field).Select(sentence =>
        {
            number++;
            return slips.FirstOrDefault(s => s.Number == number) is { } slip ? $"{Put(sentence, slip.Right)} " : sentence;
        })).Trim()).ToArray();
        var mended = step with { Say = fields[0], Ask = fields[1], Hint = fields[2], Praise = fields[3] };

        // A goal is nothing without the words that ask for it
        return mended.HasGoal && mended.Ask.Length == 0 ? WithWords(mended with { Goal = "", Hint = "", Praise = "" }) : WithWords(mended);
    }

    /// <summary>What can be taught when nobody could check a step: the drawing and the goal, which the app has worked out itself.</summary>
    public static Step? Unchecked(Step step) => WithWords(step with { Say = string.Concat(Hands(step.Say)), Hint = "", Praise = "" });

    /// <summary>
    /// Whether something can be taught here, from the scores (0 to 1) of a moderation model. Wars, illness and how babies grow are school subjects, so plain violence doesn't count and the others are not strict.
    /// </summary>
    public static bool IsFit(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        "violence" => 2,
        "violence/graphic" => 0.85,
        "sexual/minors" => 0.3,
        "sexual" or "illicit" => 0.7,
        _ => 0.5,
    });

    private static string[] Fields(Step step) => [step.Say, step.Ask, step.Hint, step.Praise];

    private static Step? WithWords(Step step) => step.HasGoal || Mark().Replace(step.Say, "").Any(char.IsLetterOrDigit) ? step : null;

    /// <summary>The sentences with the spaces after them.</summary>
    private static IEnumerable<string> Split(string text)
    {
        var from = 0;

        foreach (Match end in Ends().Matches(text))
        {
            yield return text[from..(end.Index + end.Length)];
            from = end.Index + end.Length;
        }

        if (from < text.Length)
        {
            yield return text[from..];
        }
    }

    private static string Put(string sentence, string right)
    {
        right = right.Trim();
        var marks = Mark().Matches(sentence).Select(m => m.Value).ToList();

        if (right.Length == 0 || Mark().Matches(right).Select(m => m.Value).SequenceEqual(marks))
        {
            return right.Length == 0 ? string.Concat(Hands(sentence)) : right;
        }

        // Without its marks the hand would draw something else, so they come before the words
        return string.Concat(Hands(sentence)) + Mark().Replace(right, m => m.Value[0] == '{' && marks.Contains(m.Value) ? m.Value : "");
    }

    /// <summary>The marks that draw or move something.</summary>
    private static IEnumerable<string> Hands(string say) => Mark().Matches(say).Select(m => m.Value).Where(m => m[0] == '[');

    [GeneratedRegex(@"\[[^\]]*\]|\{[^}]*\}")]
    private static partial Regex Mark();

    [GeneratedRegex(@"[.!?…]+[""”»’')]*\s+|[。！？]+[」』）]*\s*")]
    private static partial Regex Ends();
}

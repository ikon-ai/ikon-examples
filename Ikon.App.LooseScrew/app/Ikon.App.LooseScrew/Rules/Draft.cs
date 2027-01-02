/// <summary>A job card as a model proposes it, before any rule has read it.</summary>
public sealed record Draft(string? Fault, IReadOnlyList<string>? Tools, IReadOnlyList<string>? Parts, IReadOnlyList<DraftStep>? Steps);

public sealed record DraftStep(string? Do, string? Result, int Minutes, string? Act, string? Part, string? Way, int Count, string? Tool, string? Caution);

/// <summary>The shape a job card must have. That a step is one action cannot be proved: a step is held to one sentence, and to no "then", which joins two. A draft that does not fit is refused whole: nothing is cut off a card to make it fit, because the cut part could be the step that matters.</summary>
public static class Cards
{
    public const int FewestSteps = 2;
    public const int MostSteps = 9;
    public const int MostTools = 8;
    public const int MostParts = 6;
    public const int LongestLine = 140;
    public const int LongestName = 40;
    public const int LongestStep = 60;

    /// <returns>The card, or why the draft is not one. The reason goes back to the model for one more try, and is never shown.</returns>
    public static (Card? Card, string? Fault) From(Draft draft)
    {
        var tools = Names(draft.Tools);
        var parts = Names(draft.Parts);
        var steps = draft.Steps ?? [];

        var fault = Line(draft.Fault) is not { Length: > 0 } ? "fault: one line of at most 140 characters is needed"
            : tools.Count > MostTools ? $"tools: at most {MostTools}"
            : parts.Count > MostParts ? $"parts: at most {MostParts}"
            : tools.Concat(parts).Any(n => n.Length > LongestName) ? $"tools and parts: each name at most {LongestName} characters"
            : steps.Count < FewestSteps || steps.Count > MostSteps ? $"steps: between {FewestSteps} and {MostSteps}"
            : steps.Select((s, i) => WhyNot(s) is { } why ? $"step {i + 1}: {why}" : null).FirstOrDefault(w => w != null);

        if (fault != null)
        {
            return (null, fault);
        }

        var items = tools.Select(t => new Item(t, false)).Concat(parts.Select(p => new Item(p, true)));
        return (new Card(Line(draft.Fault)!, [.. items], [.. steps.Select(s => new Step(Line(s.Do)!, Line(s.Result)!, s.Minutes, Diagram.From(s.Act, s.Part, s.Way, s.Count, s.Tool), Line(s.Caution ?? "") ?? ""))]), null);
    }

    private static string? WhyNot(DraftStep step) => Line(step.Do) is not { Length: > 0 } action ? "what to do: one line of at most 140 characters is needed"
        : Sentences(action) > 1 || Regex.IsMatch(action, @"\bthen\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? "what to do: one sentence with one action and without 'then'; split it into two steps"
        : Line(step.Result) is not { Length: > 0 } ? "result: one line of at most 140 characters is needed"
        : step.Minutes < 1 || step.Minutes > LongestStep ? $"minutes: from 1 to {LongestStep}"
        : (step.Caution ?? "").Trim().Length > LongestLine ? "caution: at most 140 characters"
        : null;

    /// <summary>The text as one line, which is empty when there is none. Null when it is too long or more than one line.</summary>
    private static string? Line(string? text, int longest = LongestLine)
    {
        var line = (text ?? "").Trim();
        return line.Length <= longest && !line.Contains('\n', StringComparison.Ordinal) ? line : null;
    }

    /// <summary>A full stop inside a number, as in "1.5 mm", ends no sentence.</summary>
    private static int Sentences(string line) => 1 + Regex.Matches(line, @"[.;!?]\s+\S").Count;

    private static List<string> Names(IReadOnlyList<string>? names) => [.. (names ?? []).Select(n => (n ?? "").Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    public const int MostOptions = 3;
    public const int LongestOption = 36;
    public const int LongestAnswer = 120;
    public const int LongestThing = 80;
    public const int LongestSaying = 280;

    /// <summary>
    /// What a model saw, in the shape the app shows. Questions past the second are not asked, and a question without words is left out.
    /// A question with an answer too long for a button, or with more than three, is asked without any to pick from, so that no answer is offered while another is missing.
    /// </summary>
    /// <returns>Null when the model's own words about the thing are missing or too long, which counts as not being sure.</returns>
    public static Seen? Seen(string? thing, string? says, IEnumerable<(string? Text, IReadOnlyList<string>? Options)>? questions)
    {
        if (Line(thing) is not { Length: > 0 and <= LongestThing } what || Line(says, LongestSaying) is not { Length: > 0 } sentence)
        {
            return null;
        }

        var asked = (questions ?? []).Where(q => Line(q.Text) is { Length: > 0 }).Take(Job.MostQuestions)
            .Select(q => new Question(Line(q.Text)!, Names(q.Options) is { Count: <= MostOptions } options && options.All(o => o.Length <= LongestOption) ? options : []));
        return new Seen(what, sentence, [.. asked]);
    }
}

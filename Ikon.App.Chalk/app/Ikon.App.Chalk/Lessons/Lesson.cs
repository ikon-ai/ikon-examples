/// <summary>One step as the AI writes it.</summary>
public sealed record StepDraft
{
    [Description("The drawing, or empty to keep the one that is on the board")]
    public string Board { get; set; } = "";

    [Description("What the teacher says, with marks in it")]
    public string Say { get; set; } = "";

    [Description("What the learner is asked to do with the drawing, at most 12 words, such as \"Make the plank balance.\" Empty when there is no goal")]
    public string Ask { get; set; } = "";

    [Description("The comparison that is true when it is done, such as tilt == 0. Empty when there is no goal")]
    public string Goal { get; set; } = "";

    [Description("One short sentence for a learner who is stuck. Empty when there is no goal")]
    public string Hint { get; set; } = "";

    [Description("One or two sentences for when it is done: why it worked. Empty when there is no goal")]
    public string Praise { get; set; } = "";
}

/// <summary>A step that has been checked and can be taught. The drawing is kept as it was written and read again when it is needed.</summary>
/// <param name="Board">Empty when the drawing before it stays.</param>
public sealed record Step(string Board, string Say, string Ask = "", string Goal = "", string Hint = "", string Praise = "")
{
    [JsonIgnore]
    public bool HasGoal => Goal.Length > 0;
}

/// <summary>A lesson as it is kept. Its voice is in files beside it, so that it can be opened again without any AI.</summary>
/// <param name="Folder">Where its voice is kept.</param>
/// <param name="Language">Of the voice, such as "en".</param>
/// <param name="Simplified">What the lesson leaves out, in one sentence, or empty.</param>
/// <param name="Later">What the teacher says some days later, before the learner does the last goal again.</param>
public sealed record Lesson(string Id, string Folder, string Title, string Language, string Level, string Simplified, string Later, IReadOnlyList<Step> Steps)
{
    /// <summary>The step that is asked again some days later: the last one with a goal.</summary>
    [JsonIgnore]
    public int? ToRemember => Enumerable.Range(0, Steps.Count).Cast<int?>().LastOrDefault(i => Steps[i!.Value].HasGoal);
}

/// <summary>The rules that make a step out of what the AI wrote.</summary>
public static class Steps
{
    public const int Most = 6;
    public const int LongestQuestion = 400;
    private const int LongestSay = 900;

    public static readonly string[] Levels = ["6 to 8", "9 to 12", "13 to 17", "Adult"];

    /// <summary>A person's words on one line and not too long.</summary>
    public static string Clean(string text, int longest = LongestQuestion) => Regex.Replace(text, @"[\s\p{Cc}]+", " ").Trim() is var t && t.Length > longest ? t[..longest] : t;

    /// <summary>The drawing as a step leaves it. After a goal it is where the learner's answer left it. Any answer will do for the next words, so this is the one that is known.</summary>
    public static Scene After(Step step, Scene scene, Script script)
    {
        var end = scene.From(script.End);
        return step.HasGoal ? scene.From(Goal.Of(step.Goal, end).Solution) : end;
    }

    /// <summary>Checks a step. A goal that can't be used is left out, but a drawing that can't be made spoils the step.</summary>
    /// <param name="before">The drawing that the step finds on the board.</param>
    /// <param name="problem">Why a goal was left out, or null.</param>
    /// <exception cref="FormatException">The step can't be used. The message says why.</exception>
    public static Step Accept(StepDraft draft, Scene? before, out string? problem)
    {
        problem = null;
        var say = draft.Say.Trim();

        if (say.Length is 0 or > LongestSay)
        {
            throw new FormatException("The step says nothing, or far too much");
        }

        var scene = draft.Board.Trim().Length > 0 ? Scene.Read(draft.Board) : before ?? throw new FormatException("The first step needs a drawing");
        var step = new Step(draft.Board.Trim(), say);

        if (draft.Goal.Trim().Length == 0)
        {
            return step;
        }

        try
        {
            // The learner starts from where the teacher's words left the drawing
            var script = Script.Read(say, scene, scene.Start, []);
            Goal.Of(draft.Goal.Trim(), scene.From(script.End));
            return step with { Ask = Clean(draft.Ask, 120), Goal = draft.Goal.Trim(), Hint = Clean(draft.Hint, 240), Praise = Clean(draft.Praise, 400) };
        }
        catch (FormatException e)
        {
            problem = e.Message;
            return step;
        }
    }
}

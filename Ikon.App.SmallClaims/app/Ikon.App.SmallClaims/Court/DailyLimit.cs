/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A quarrel that a model reads to see whether the court hears it.</summary>
    Case,

    /// <summary>A trial in which the lawyers and the judge think and speak for themselves. Whoever starts it pays for it.</summary>
    Trial,

    /// <summary>Something said in a trial, which a model checks before the others see it.</summary>
    Statement,

    /// <summary>A photo that a model looks at.</summary>
    Photo,

    /// <summary>A name, which is checked before the others see it.</summary>
    Name,

    /// <summary>A press of the microphone, which a model writes down. It is counted when the press begins, whether or not words come of it.</summary>
    Talk,

    /// <summary>The court's own lines translated into the language of a case, when no room has them yet. Whoever brings the case pays for it.</summary>
    Lines,
}

/// <summary>Whether a person gets one more of something that costs money.</summary>
/// <param name="WhyNot">What their page says when they don't, or null when they do.</param>
/// <param name="IsUsedUp">The day's limit is used up, so asking again today is no use. False when only the count could not be saved.</param>
public readonly record struct Allowance(string? WhyNot, bool IsUsedUp);

/// <summary>How much of it one person gets in a day. A long evening of quarrels stays below, and the court's own cases and lines have no limit.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Case => 20,
        Costly.Trial => 12,
        Costly.Statement => 150,
        Costly.Photo => 20,
        Costly.Name => 12,
        Costly.Lines => 10,
        _ => 200,
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Case => "The clerk has filed enough of your quarrels for today. The ready cases are still open.",
        Costly.Trial => "The lawyers have no new lines left for today, so they use their old ones.",
        Costly.Photo => "The court has seen enough of your photos for today. Say it in words.",
        Costly.Name => "That's enough new names for today.",
        Costly.Talk => "The microphone has heard enough for today. You can still type.",
        Costly.Lines => "The judge has learned enough languages for today, so the court's own lines are in English.",
        _ => "You have said enough for today. Come back tomorrow.",
    };

    /// <param name="used">How many they have used today.</param>
    /// <returns>Whether the next one would be refused, so that a page that opens later in the day offers no microphone.</returns>
    public static bool IsUsedUp(Costly what, int used) => used >= Most(what);

    /// <param name="used">How many they have used today, this one included, or null when the count could not be saved.</param>
    /// <returns>Whether they get this one. Without a count they don't, and may try again: nothing is used up.</returns>
    public static Allowance Of(Costly what, int? used) => used is not { } counted
        ? new Allowance(what == Costly.Trial ? "The lawyers can't be reached right now, so they only have their old lines." : "That doesn't work right now. Try again in a moment.", false)
        : new Allowance(WhyNot(what, counted), counted > Most(what));
}

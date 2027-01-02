/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A model looks at the photo of something broken.</summary>
    Look,

    /// <summary>A model writes a job card.</summary>
    Card,

    /// <summary>A model compares a photo with what a step should have achieved.</summary>
    Check,

    /// <summary>One piece of sound heard hands-free, which a recognizer turns into words.</summary>
    Talk,

    /// <summary>A line with a model's words spoken aloud for one job: a question, a card's fault, a step or a verdict.</summary>
    Line,

    /// <summary>A safety model reads a job card before it gets a link.</summary>
    Share,
}

/// <summary>How much of it one person gets in a day. The sample jobs' cards cost nothing and have no limit.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Look => 30,
        Costly.Card => 30,
        Costly.Check => 60,
        Costly.Talk => 400,
        Costly.Line => 300,
        _ => 10,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. The text does not say that the day's limit is used up, because it may not be.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Look or Costly.Check => "Photos can't be looked at right now. Try again in a moment.",
        Costly.Card => "A job card can't be written right now. Try again in a moment.",
        Costly.Talk => "Listening isn't working right now. Use the buttons.",
        Costly.Line => "The voice isn't working right now. The steps are on the screen.",
        _ => "A link can't be made right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Look => "That's all the photos of broken things for today. The sample jobs still work.",
        Costly.Card => "That's all the job cards for today. The sample jobs still work.",
        Costly.Check => "That's all the photo checks for today. The steps go on without them.",
        Costly.Talk => "Listening is used up for today. The buttons still work.",
        Costly.Line => "The voice has read enough for today. The steps are on the screen.",
        _ => "That's all the links for today.",
    };
}

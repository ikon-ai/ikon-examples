/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A model reads one receipt.</summary>
    Read,

    /// <summary>A safety model reads a report before it gets a link.</summary>
    Share,

    /// <summary>A safety model reads the line an approver wrote.</summary>
    Decide,
}

/// <summary>How much of it one person gets in a day. The sample trip costs nothing and has no limit.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Read => 40,
        Costly.Share => 10,
        _ => 20,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Read => "Receipts can't be read right now. Try again in a moment.",
        Costly.Share => "A link can't be made right now. Try again in a moment.",
        _ => "Your decision can't be sent right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Read => string.Create(CultureInfo.InvariantCulture, $"That's all {Most(what)} receipts for today. The ones you have stay."),
        Costly.Share => "That's all the links for today.",
        _ => "That's all the decisions for today.",
    };
}

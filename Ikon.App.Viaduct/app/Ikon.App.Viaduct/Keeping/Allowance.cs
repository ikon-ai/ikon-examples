/// <summary>How much one person may have the engineer do in a day. A day is a UTC day.</summary>
public static class Allowance
{
    /// <summary>Requests to the engineer. Each runs a language model for up to 20 steps and tries up to ten lines, which is the only thing in the app that costs money.</summary>
    public const int RequestsPerDay = 6;

    /// <summary>The most characters of one request that reach the engineer. The page's field has the same limit, but a page can be made to send more.</summary>
    public const int LongestRequest = 300;

    /// <summary>What a person typed, as the engineer gets it: without the space around it and no longer than <see cref="LongestRequest"/>.</summary>
    public static string Cut(string words)
    {
        words = words.Trim();
        return words.Length > LongestRequest ? words[..LongestRequest] : words;
    }

    public const string Enough = "The engineer has gone home for today. You can still bend the line yourself, and the engineer is back tomorrow.";
}

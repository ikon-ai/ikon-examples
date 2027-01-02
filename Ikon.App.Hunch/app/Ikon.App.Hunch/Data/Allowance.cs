/// <summary>What one person has used of the AI on one day.</summary>
/// <param name="Day">The day in UTC, as <see cref="DateOnly.DayNumber"/>.</param>
/// <param name="Asked">Typed questions, first boards and presses of the microphone. A spoken question is counted once, at the press.</param>
/// <param name="Files">Files added.</param>
/// <param name="Spent">What the answers cost, in credits, estimated from the tokens that the model reported.</param>
public sealed record Used(int Day, int Asked, int Files, double Spent);

/// <summary>How much of the AI one person may use in a day, so that nobody runs up a bill for the app's owner.</summary>
public static class Allowance
{
    public const int AsksPerDay = 100;
    public const int FilesPerDay = 10;

    /// <summary>A question is not started after this, and a running one gets no further step.</summary>
    public const double CreditsPerDay = 3;

    public const string UsedUp = "That's all of Hunch's answers for today. It answers again tomorrow, and your charts work as before.";

    public static Used On(Used? used, int today) => used?.Day == today ? used : new Used(today, 0, 0, 0);

    public static string? WhyNotAsk(Used used) => used.Asked >= AsksPerDay || used.Spent >= CreditsPerDay ? UsedUp : null;

    /// <summary>Whether the answers of the day have cost all that a day may. A question that was counted and started is stopped between its steps only by this, never by the count of questions.</summary>
    public static bool IsSpent(Used used) => used.Spent >= CreditsPerDay;

    public static string? WhyNotAdd(Used used) => used.Files >= FilesPerDay ? $"You have added {FilesPerDay} files today. Add the next one tomorrow." : WhyNotAsk(used);

    /// <summary>Counts a question, or a new file with its first board, unless the day is used up. The reason is null when it was counted.</summary>
    public static (Used Now, string? WhyNot) Ask(Used? used, int today, bool isFile)
    {
        var now = On(used, today);
        var whyNot = isFile ? WhyNotAdd(now) : WhyNotAsk(now);
        return (whyNot != null ? now : now with { Asked = now.Asked + 1, Files = now.Files + (isFile ? 1 : 0) }, whyNot);
    }

    public static Used Spend(Used? used, int today, double credits)
    {
        var now = On(used, today);
        return now with { Spent = now.Spent + Math.Max(0, credits) };
    }

    /// <summary>
    /// What tokens of GPT-6.3 Astra cost, at 8 credits for a million read, 0.4 for a million read again from the cache and 40 for a
    /// million written. Change it together with the analyst's model.
    /// </summary>
    public static double Cost(long input, long cached, long written, long output) => (input * 8 + cached * 0.4 + written * 8 + output * 40) / 1_000_000;
}

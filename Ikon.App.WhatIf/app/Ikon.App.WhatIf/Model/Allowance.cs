/// <summary>What is counted, because it costs money.</summary>
public enum Costly
{
    Question,
    Business,
}

/// <summary>What one person has asked the AI today. That costs money, so a day has an end. Sliders and buttons are free.</summary>
public sealed record Allowance(DateOnly Day, int Businesses = 0, int Questions = 0)
{
    public const int MostBusinesses = 10;
    public const int MostQuestions = 80;

    public Allowance On(DateOnly today) => Day == today ? this : new Allowance(today);

    /// <summary>Counts one use, or says why there is none left. Then nothing is counted.</summary>
    public (Allowance After, string? Refused) Use(Costly what) => what switch
    {
        Costly.Business when Businesses >= MostBusinesses => (this, $"That was business number {MostBusinesses} today. Come back tomorrow for more. The sliders still work."),
        Costly.Business => (this with { Businesses = Businesses + 1 }, null),
        _ when Questions >= MostQuestions => (this, "That was the last question for today. The sliders and the buttons still work."),
        _ => (this with { Questions = Questions + 1 }, null),
    };
}

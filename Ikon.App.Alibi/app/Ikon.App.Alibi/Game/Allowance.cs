/// <summary>What one person has used today. Answers, voices and new cases cost money, so a day has an end. An evening with friends doesn't come near it.</summary>
public sealed record Allowance(DateOnly Day, int Questions = 0, int Cases = 0)
{
    public const int MostQuestions = 300;
    public const int MostCases = 12;

    /// <summary>Whoever begins a case has its confessions and its ending spoken, which costs about as much as ten answers.</summary>
    public const int PriceOfOpening = 10;

    public Allowance On(DateOnly today) => Day == today ? this : new Allowance(today);

    public string? WhyNotAsk() => Questions >= MostQuestions ? "You have asked enough for today. Come back tomorrow for more." : null;

    /// <param name="opens">Nobody has asked or given up in this case yet.</param>
    public Allowance Ask(bool opens) => this with { Questions = Questions + (opens ? PriceOfOpening : 1) };

    public string? WhyNotWrite() => Cases >= MostCases ? "That was the last new case for today." : null;

    public Allowance Write() => this with { Cases = Cases + 1 };
}

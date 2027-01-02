/// <summary>What somebody has used today, so that one person can't use up everybody's runners.</summary>
/// <param name="Says">Everything said or typed, also what was refused or not understood: each is checked, and a spoken one is written down first.</param>
public sealed record Allowance(DateOnly Day, int Errands, int Changes, int Says = 0)
{
    public Allowance On(DateOnly today) => today == Day ? this : new Allowance(today, 0, 0);

    public string? WhyNotSay => Says >= Limits.SaysPerDay ? "The hares have heard enough for today. They are back tomorrow." : null;

    public string? WhyNotSend => Errands >= Limits.ErrandsPerDay ? $"The hares have run {Limits.ErrandsPerDay} errands for you today. They are back tomorrow." : null;

    public string? WhyNotChange => Changes >= Limits.ChangesPerDay ? "That's enough changes for today. The hares are back tomorrow." : null;
}

/// <summary>What is fit for a page that anybody can open.</summary>
public static class Fitness
{
    public static bool IsFit(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        // Locksmiths, doctors and history score high here
        "violence" or "self-harm" => 0.85,
        "violence/graphic" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.7,
        _ => 0.4,
    });
}

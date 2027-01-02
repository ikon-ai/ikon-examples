/// <summary>What one person has started today. Every game costs money, so a day has an end. An evening with friends doesn't come near it.</summary>
public sealed record Allowance(DateOnly Day, int Games = 0)
{
    public const int MostGames = 20;

    public Allowance On(DateOnly today) => Day == today ? this : new Allowance(today);

    public string? WhyNotGame() => Games >= MostGames ? $"You have started {MostGames} games today. Let somebody else be the host, or come back tomorrow." : null;
}

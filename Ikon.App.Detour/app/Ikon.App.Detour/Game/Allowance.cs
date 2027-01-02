/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A hunt written from a wish, and its clues read aloud.</summary>
    Hunt,

    /// <summary>Something said to the guide, which answers aloud.</summary>
    Question,

    /// <summary>A new name, which has to be checked.</summary>
    Name,
}

/// <summary>What one person has used on one day. An evening of riding with friends stays well below the limits.</summary>
/// <param name="Day">As <see cref="DateOnly.DayNumber"/>, in UTC.</param>
public sealed record Allowance(int Day, int Hunts = 0, int Questions = 0, int Names = 0)
{
    public static int Most(Costly what) => what switch { Costly.Hunt => 15, Costly.Question => 120, _ => 20 };

    public Allowance On(int today) => Day == today ? this : new Allowance(today);

    /// <returns>Why the person doesn't get one more today, or null.</returns>
    public string? WhyNot(Costly what) => Used(what) < Most(what) ? null : what switch
    {
        Costly.Hunt => "That was the last new hunt for today. You can ride the ones you have again.",
        Costly.Question => "The guide has answered a lot today. Ask again tomorrow.",
        _ => "That is enough new names for today.",
    };

    public Allowance Use(Costly what) => what switch
    {
        Costly.Hunt => this with { Hunts = Hunts + 1 },
        Costly.Question => this with { Questions = Questions + 1 },
        _ => this with { Names = Names + 1 },
    };

    private int Used(Costly what) => what switch { Costly.Hunt => Hunts, Costly.Question => Questions, _ => Names };
}

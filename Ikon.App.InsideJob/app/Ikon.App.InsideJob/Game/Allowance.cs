/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>An answer to a guard or a phone call, which an AI judges and a voice reads out.</summary>
    Talk,

    /// <summary>A building made from a wish.</summary>
    Building,

    /// <summary>A new name, which has to be checked.</summary>
    Name,
}

/// <summary>What one person has used on one day. An evening with friends stays well below the limits.</summary>
/// <param name="Day">As <see cref="DateOnly.DayNumber"/>, in UTC.</param>
public sealed record Allowance(int Day, int Talks = 0, int Buildings = 0, int Names = 0)
{
    public static int Most(Costly what) => what switch { Costly.Talk => 200, Costly.Building => 12, _ => 20 };

    public Allowance On(int today) => Day == today ? this : new Allowance(today);

    public bool Has(Costly what) => Used(what) < Most(what);

    public Allowance Use(Costly what) => what switch
    {
        Costly.Talk => this with { Talks = Talks + 1 },
        Costly.Building => this with { Buildings = Buildings + 1 },
        _ => this with { Names = Names + 1 },
    };

    /// <summary>What the person reads when there is none left.</summary>
    public static string Sentence(Costly what) => what switch
    {
        Costly.Talk => "The guards have talked a lot today. Until tomorrow they answer plainly.",
        Costly.Building => $"The architect has drawn {Most(Costly.Building)} buildings for you today. Come back tomorrow for more.",
        _ => "That is enough new names for today.",
    };

    private int Used(Costly what) => what switch { Costly.Talk => Talks, Costly.Building => Buildings, _ => Names };
}

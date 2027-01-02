/// <summary>What costs something each time.</summary>
public enum Costly
{
    /// <summary>A picture that is looked at.</summary>
    Look,

    /// <summary>A letter that the voice says.</summary>
    Letter,

    /// <summary>A second of somebody talking into the microphone.</summary>
    Second,

    /// <summary>A text or a picture that is checked before others see it.</summary>
    Check,
}

/// <summary>How much one person may use in a day, so that nobody can run up a bill by opening room after room.</summary>
/// <param name="Day">The day in UTC, as a day number.</param>
public readonly record struct Allowance(int Day, int Looks = 0, int Letters = 0, int Seconds = 0, int Checks = 0)
{
    /// <summary>About 25 helps of ten steps.</summary>
    public const int LooksInADay = 300;

    public const int LettersInADay = 30_000;
    public const int SecondsInADay = 1800;
    public const int ChecksInADay = 1000;

    public bool Has(Costly what) => what switch
    {
        Costly.Look => Looks < LooksInADay,
        Costly.Letter => Letters < LettersInADay,
        Costly.Second => Seconds < SecondsInADay,
        _ => Checks < ChecksInADay,
    };

    /// <summary>The same allowance as it is on a day. A new day begins from nothing.</summary>
    public Allowance On(int day) => day == Day ? this : new Allowance(day);

    public Allowance Use(Costly what, int amount = 1) => what switch
    {
        Costly.Look => this with { Looks = Looks + amount },
        Costly.Letter => this with { Letters = Letters + amount },
        Costly.Second => this with { Seconds = Seconds + amount },
        _ => this with { Checks = Checks + amount },
    };

    /// <summary>What was used on the same day in two places, together.</summary>
    public Allowance And(Allowance other) => new(Day, Looks + other.Looks, Letters + other.Letters, Seconds + other.Seconds, Checks + other.Checks);
}

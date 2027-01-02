/// <summary>What one person has used on one day, in all their calls. A long day of meetings stays below the limit.</summary>
/// <param name="Day">As <see cref="DateOnly.DayNumber"/>, in UTC.</param>
/// <param name="Names">New names, which an AI checks.</param>
/// <param name="Seconds">The sound that was sent to the recognizer. Silence isn't.</param>
public sealed record Allowance(int Day, int Seconds = 0, int Names = 0)
{
    public const int MostSeconds = 4 * 60 * 60;

    public const int MostNames = 20;

    public bool IsUsedUp => Seconds >= MostSeconds;

    public Allowance On(int today) => Day == today ? this : new Allowance(today);

    public Allowance Use(int seconds) => this with { Seconds = Seconds + seconds };

    public Allowance UseName() => this with { Names = Names + 1 };
}

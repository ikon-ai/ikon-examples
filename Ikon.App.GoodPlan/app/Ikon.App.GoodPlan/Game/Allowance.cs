/// <summary>What one person has made today. Pictures and voices cost money, so a day has an end. An evening with friends doesn't come near it.</summary>
public sealed record Allowance(DateOnly Day, int Comics = 0, int Troubles = 0, int Heroes = 0)
{
    /// <summary>Ten games.</summary>
    public const int MostComics = 30;
    public const int MostTroubles = 10;
    public const int MostHeroes = 6;

    public Allowance On(DateOnly today) => Day == today ? this : new Allowance(today);

    public string? WhyNotComic() => Comics >= MostComics ? $"You have had {MostComics} comics today. Come back tomorrow for more." : null;

    public string? WhyNotTrouble() => Troubles >= MostTroubles ? "You have caused enough trouble for today. Let somebody else write it." : null;

    public string? WhyNotHero() => Heroes >= MostHeroes ? "You have drawn enough characters for today. Choose one of them or another one here." : null;
}

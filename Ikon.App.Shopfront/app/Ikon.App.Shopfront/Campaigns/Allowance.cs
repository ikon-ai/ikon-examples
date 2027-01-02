/// <summary>What one person has used today. AI pictures and texts cost money, so there is a limit for each day.</summary>
public sealed record Allowance(DateOnly Day, int Campaigns = 0, int Changes = 0)
{
    public const int MostCampaigns = 6;
    public const int MostChanges = 60;

    public Allowance On(DateOnly today) => Day == today ? this : new Allowance(today);

    public string? WhyNotStart() => Campaigns >= MostCampaigns ? $"You have made {MostCampaigns} campaigns today. Come back tomorrow for more." : null;

    public string? WhyNotChange() => Changes >= MostChanges ? $"You have made {MostChanges} changes today. Come back tomorrow for more, or edit the words yourself." : null;
}

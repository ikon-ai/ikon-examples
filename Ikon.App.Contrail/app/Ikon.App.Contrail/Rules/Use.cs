/// <summary>Under which name the app counts what somebody has used today of what costs money.</summary>
public static class Use
{
    /// <summary>A name that is the same for one person all day and that doesn't tell who they are. The counts are kept under it, so "Delete my data" has nothing of them to delete and doesn't give anybody a new day.</summary>
    public static string KeyOf(string userId, DateOnly day) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"contrail use {day:yyyy-MM-dd} {userId}")));
}

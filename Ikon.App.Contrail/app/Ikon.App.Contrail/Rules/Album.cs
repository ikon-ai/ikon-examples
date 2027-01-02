/// <summary>What happens to kept drawings: when they may hang for strangers, and what is left when somebody is deleted.</summary>
public static class Album
{
    /// <summary>What nobody has used for so long is deleted.</summary>
    public static readonly TimeSpan KeepsUnused = TimeSpan.FromDays(90);

    /// <param name="DrawnBy">The user id behind each stroke.</param>
    public sealed record Page(string Id, string UserId, byte[] Strokes, string[] DrawnBy);

    /// <returns>Why a drawing can't hang in the sky that everybody shares, or null.</returns>
    public static string? WhyNotHang(bool isFriendsSky) => isFriendsSky ? "What friends draw in their own sky stays there." : null;

    /// <summary>What is left of a drawing without one person, or null when it was theirs.</summary>
    public static Page? Without(Page page, string userId)
    {
        if (page.UserId == userId)
        {
            return null;
        }

        var left = Drawing.FromBytes(page.Strokes).Zip(page.DrawnBy, (dots, by) => new Stroke(by, dots)).Where(s => s.By != userId).ToList();
        return left.Count == 0 ? null : page with { Strokes = Drawing.ToBytes([.. left.Select(s => s.Dots)]), DrawnBy = [.. left.Select(s => s.By)] };
    }
}

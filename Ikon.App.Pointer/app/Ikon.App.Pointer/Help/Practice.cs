/// <summary>How the practice program looks. The browser tells it after every press.</summary>
/// <param name="Tilt">Degrees that the sea is from level.</param>
/// <param name="IsKept">True while the crop tool is closed, so that a turn which is still being tried out doesn't count.</param>
public sealed record PracticeLook(string Tool, double Tilt, bool IsKept, bool IsAsking, bool IsGone);

/// <param name="Target">The control's name in frontend-node/src/lib/pointer/practice.ts, or empty at the end.</param>
/// <param name="Rank">How far along the way it is. Praise is only for getting further.</param>
public sealed record PracticeStep(int Rank, string Target, string Say);

/// <summary>The first page's question. Its way is known, so it needs no AI and no picture. The next step follows from how the program looks, so every detour leads back.</summary>
public static class Practice
{
    public const string Question = "How do I straighten this photo?";
    public const string Praise = "That's it.";

    private const double Level = 0.5;

    public static PracticeStep Next(PracticeLook look)
    {
        var isLevel = Math.Abs(look.Tilt) <= Level;

        return look switch
        {
            { IsGone: true } => new(0, "back", "Nothing is lost here. Press Bring it back."),
            { IsAsking: true } => new(0, "keep", "That one deletes the photo. Press Keep."),
            { Tool: "crop" } when isLevel => new(2, "yes", "The sea is level. Press the tick to keep it."),
            { Tool: "crop" } => new(1, "dial", "Drag this until the sea is level."),
            _ when isLevel && look.IsKept => new(3, "", "You straightened it yourself."),
            { Tool: "warm" } => new(0, "crop", "That makes it warmer or colder. Turning is here, behind the two corners."),
            _ => new(0, "crop", "Press the two crossed corners."),
        };
    }
}

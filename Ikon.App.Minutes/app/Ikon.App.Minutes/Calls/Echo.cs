/// <summary>
/// Tells an echo from something said. Two people in one room are heard by each other's microphones, and a loudspeaker
/// brings the voice of the AI back.
/// </summary>
public static class Echo
{
    private const double Same = 0.75;
    private const double Slack = 1.5;

    // The line of the AI is written down when its voice begins, and the voice goes on for a while
    private const double LongestVoice = 25;

    /// <summary>Whether somebody else was saying the same words at the same time.</summary>
    public static bool IsOf(IEnumerable<Line> lines, string personId, string text, double from, double to) =>
        lines.Any(l => l.PersonId != personId && l.From <= to + Slack && l.To + (l.PersonId.Length == 0 ? LongestVoice : 0) >= from - Slack && IsSame(text, l.Text));

    /// <summary>Short answers such as "yes" are said by several people at once, so they never count as an echo.</summary>
    public static bool IsSame(string text, string other) =>
        Grounding.Plain(text).Split(' ').Length >= 4 && new Grounding.Ground([other]).Share(text) >= Same;
}

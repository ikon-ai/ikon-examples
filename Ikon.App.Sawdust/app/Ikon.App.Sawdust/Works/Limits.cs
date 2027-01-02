/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>One thing said or typed to the desk: listening, the model that answers, the name checks and the voice. A press of the microphone is counted when it begins, whether or not words come of it.</summary>
    Desk,

    /// <summary>One run of the planner, which a person's change or question started.</summary>
    Plan,
}

/// <summary>How much one person gets in a day (UTC), and how long a workshop is kept.</summary>
public static class Limits
{
    /// <summary>A workshop nobody has opened for this many days is deleted.</summary>
    public const int DaysKept = 90;

    public static int Most(Costly what) => what == Costly.Desk ? 120 : 30;

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what == Costly.Desk
        ? "The desk has heard a lot from you today. It listens again tomorrow. The workshop runs on, and the buttons work."
        : "The planner has planned enough for you today. Tell the desk the running order yourself, or ask again tomorrow.";

    /// <summary>Whether this was the last one of the day, after which the person is not offered another.</summary>
    /// <param name="used">How many they have used today, this one included.</param>
    public static bool IsLast(Costly what, int used) => used >= Most(what);

    /// <summary>Workshops last saved before this moment have been left.</summary>
    public static DateTime LeftBefore(DateTime now) => now.AddDays(-DaysKept);

    /// <summary>A name for a workshop in the log. The room itself is the key to the workshop, so it is never written there.</summary>
    public static string Tag(string room) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(room)))[..8];
}

/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A model looks at somebody's photos of a room and says which things are in it.</summary>
    Room,

    /// <summary>A model looks at one camera picture and says which thing it shows.</summary>
    Look,

    /// <summary>One press of the button to talk, which a recognizer turns into words.</summary>
    Talk,

    /// <summary>An answer that the voice's model writes, with the check of it.</summary>
    Thought,

    /// <summary>A line that is spoken for this game only and not kept.</summary>
    Line,
}

/// <summary>How much of it one person gets in a day. A long evening stays below, and the sample room and the ready lines have no limit.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Room => 10,
        Costly.Look => 300,
        Costly.Talk => 100,
        Costly.Thought => 200,
        _ => 300,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Room => "Rooms can't be looked at right now. Try again in a moment, or play the sample room.",
        Costly.Look => "The camera's eye blinked. Scan again in a moment.",
        Costly.Talk => "The microphone isn't ready. Try again in a moment.",
        Costly.Thought => "The voice can't answer right now. Its standing lines go on.",
        _ => "The voice can't speak that line right now. You can still read it.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Room => "That's enough new rooms for today. The sample room is still here.",
        Costly.Look => "The camera has looked enough for today. Tap the thing in the list instead.",
        Costly.Talk => "The voice has listened enough for today. You can still type.",
        Costly.Thought => "The voice has answered enough for today. Its standing lines and the hints go on.",
        _ => "The voice has spoken enough new lines for today. You can still read them.",
    };
}

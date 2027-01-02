namespace Planet.Rooms;

// What costs money and is counted for each person and day.
public enum Costly
{
    // A sentence a model reads to find the instruction in it.
    Ask,

    // A question answered from a web search.
    Look,

    // A line read aloud.
    Say,

    // A spoken turn written down.
    Hear,
}

// How much one person can use in a day (UTC). A long evening of talking to the globe stays well below
// these limits. Somebody who uses all of them costs about three credits.
public static class Allowance
{
    public static int Most(Costly what)
    {
        return what switch
        {
            Costly.Ask => 300,
            Costly.Look => 30,
            Costly.Say => 250,
            _ => 600,
        };
    }

    // `used` includes this one. Returns null while the person is within the limit.
    public static string? WhyNot(Costly what, int used)
    {
        return used <= Most(what) ? null : UsedUpLine(what);
    }

    // True when the next one would be refused. A microphone is closed on this, before it hears a turn
    // that would be written down and then refused.
    public static bool IsUsedUp(Costly what, int used)
    {
        return used >= Most(what);
    }

    public static string UsedUpLine(Costly what)
    {
        return what switch
        {
            Costly.Ask => "That is all I can read for you today. The globe, the stories and short commands like “closer” still work",
            Costly.Look => "I have looked up enough for today. Ask again tomorrow",
            Costly.Say => "My voice rests until tomorrow. Everything stays on screen",
            _ => "I have listened enough for today. Typing still works",
        };
    }
}

// The person has used up the day, or the count could not be kept. The message is for them to read.
public sealed class UsedUpException(string message) : Exception(message);

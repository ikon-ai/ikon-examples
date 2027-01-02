namespace Planet.Voice;

// A microphone stays open so that people can interrupt the app, but it also hears other talk in the room.
// A microphone that has heard no instruction for a while was probably forgotten, so the app closes it.
public static class MicRules
{
    public static readonly TimeSpan QuietFor = TimeSpan.FromMinutes(3);

    public const string ClosedLine = "I closed the microphone after three minutes without an instruction";

    // `usefulUtc` is when it was opened or last heard an instruction.
    public static bool IsForgotten(DateTimeOffset usefulUtc, DateTimeOffset utcNow)
    {
        return utcNow - usefulUtc >= QuietFor;
    }
}

/// <summary>What happens when somebody presses Call or types to the reception.</summary>
public enum Ring
{
    /// <summary>A new call begins.</summary>
    Start,

    /// <summary>They are on the call already, on this screen.</summary>
    Same,

    /// <summary>They are on a call on another screen.</summary>
    Elsewhere,

    /// <summary>They closed the page before the call could begin.</summary>
    Gone,
}

/// <summary>The rules of a call that need no phone line: who gets one, and when the caller has finished speaking.</summary>
public static class CallRules
{
    /// <summary>How long the line is quiet before the caller is taken to have finished.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// A person has one call, on one screen. Counting the first minute takes a moment, and somebody who closed the page meanwhile
    /// gets no call: nobody would hear it, and it would use their day.
    /// </summary>
    public static Ring For(int screen, int? onCall, bool hasLeft) =>
        onCall == screen ? Ring.Same : onCall != null ? Ring.Elsewhere : hasLeft ? Ring.Gone : Ring.Start;

    /// <summary>
    /// Whether the caller has finished and waits for an answer. Typed words are finished when they are sent, which the line says itself.
    /// Spoken words are finished when no voice has been on the line for a pause.
    /// </summary>
    public static bool IsTurnOver(bool hasWords, bool isVoiceOnLine, TimeSpan quiet, bool isSaidToBeOver) =>
        hasWords && (isSaidToBeOver || (!isVoiceOnLine && quiet >= Pause));
}

using System.Text;

namespace Planet.Voice;

// The microphone stays open while the app talks, so that it can be interrupted, and echo cancellation
// does not always remove its own voice. A turn that repeats a long passage of the sentence still
// playing is dropped. Long passages only: "stop" and "closer" must always get through.
public static class SelfHearing
{
    // Below this many letters a match is coincidence, not an echo. Four or five words of narration
    // coming back verbatim is not something a person in a room says by accident.
    private const int MinimumLetters = 20;

    public static bool IsEcho(string heard, string spoken)
    {
        var candidate = Letters(heard);

        if (candidate.Length < MinimumLetters || string.IsNullOrEmpty(spoken))
        {
            return false;
        }

        return Letters(spoken).Contains(candidate, StringComparison.Ordinal);
    }

    // Letters and digits only. A recogniser and a speech generator disagree about punctuation,
    // casing and where the word breaks fall in a place name, and none of that difference means the
    // audio was not ours.
    private static string Letters(string text)
    {
        var builder = new StringBuilder(text.Length);

        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }
}

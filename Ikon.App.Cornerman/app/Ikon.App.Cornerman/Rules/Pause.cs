/// <summary>Tells the recognizer sooner that a word is over. The recognizer decides on a word after it has received some silence, so silence is sent ahead of time, and the real silence that follows is left out.</summary>
public sealed class Pause
{
    /// <summary>Seconds of quiet that are the end of a word. "Duck" is silent for up to 0.1 s before its k, and half a word is not recognized.</summary>
    public const double EndOfWord = 0.095;

    /// <summary>Seconds of silence to send at once. Most words are decided on this much, and more would slow them down.</summary>
    public const double First = 0.4;

    /// <summary>Seconds of silence to send soon after. Without it the recognizer sometimes waits for its next second of sound, and a shout takes 1.4 seconds.</summary>
    public const double Rest = 1;

    private const double RestAfter = 0.12;

    // People breathe in the middle of a longer piece of advice
    private const double AdviceEnds = 0.9;
    private const double AdviceEndsAfterRelease = 0.35;

    // In a noisy hall it is never quiet
    private const double LongestAfterWords = 3;

    private double _quiet = double.MaxValue;
    private double _ahead;
    private bool _isRestSent = true;

    /// <param name="isVoiced">There is a voice in this piece of sound.</param>
    /// <param name="seconds">How long the piece is.</param>
    /// <returns>Whether to send the piece, and how many seconds of silence to send after it.</returns>
    public (bool IsSent, double Silence) Next(bool isVoiced, double seconds)
    {
        if (isVoiced)
        {
            (_quiet, _ahead, _isRestSent) = (0, 0, false);
            return (true, 0);
        }

        var wasOver = _quiet >= EndOfWord;
        _quiet += seconds;

        if (!wasOver && _quiet >= EndOfWord)
        {
            _ahead = First;
            return (true, First);
        }

        if (_ahead <= 0)
        {
            return (true, 0);
        }

        _ahead -= seconds;

        if (_isRestSent || _quiet < EndOfWord + RestAfter)
        {
            return (false, 0);
        }

        _isRestSent = true;
        _ahead += Rest;
        return (false, Rest);
    }

    /// <summary>Whether a coach has said all of it. The words come in pieces while somebody is still speaking, so the last piece alone does not tell.</summary>
    /// <param name="sinceWords">Seconds since the last words were understood.</param>
    /// <param name="quiet">Seconds since the last sound of the voice.</param>
    public static bool IsAdviceOver(double sinceWords, double quiet, bool isHeld)
    {
        if (!isHeld)
        {
            return sinceWords >= AdviceEndsAfterRelease;
        }

        return sinceWords >= AdviceEnds && (quiet >= AdviceEnds || sinceWords >= LongestAfterWords);
    }
}

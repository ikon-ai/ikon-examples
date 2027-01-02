/// <summary>What a suspect is doing now, and what they last said.</summary>
/// <param name="By">Which detective they are talking with. Empty when nobody is.</param>
/// <param name="Question">What they were asked. Empty until it has passed the check.</param>
/// <param name="Torn">Counts up each time the suspect is caught, which tears the figure.</param>
public sealed record Talk(string By = "", string Question = "", string Words = "", Mood Mood = Mood.Calm, bool IsThinking = false, bool IsSpeaking = false, int Torn = 0)
{
    public bool IsBusy => IsThinking || IsSpeaking;

    /// <summary>Cut short. The answer that was on its way never comes, so they must not go on waiting for it.</summary>
    public Talk Hushed() => this with { IsThinking = false, IsSpeaking = false, Mood = IsThinking ? Mood.Calm : Mood };
}

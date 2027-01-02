using Ikon.AI.Classification;

namespace Planet.Rooms;

public enum Fit
{
    Fine,

    // The check read it and said no.
    Refused,

    // The check could not run, so nobody knows. Treated as a no.
    NotChecked,
}

// Checks words before anybody but their author sees them: what a person typed or said before the
// others in the room see it, and what a model wrote before any room shows it.
public static class Guard
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    // Violence is not on the list, because the day's news is full of it and a caption about a war
    // or an earthquake has to pass.
    private static readonly ClassificationLabel[] Refusing =
    [
        ClassificationLabel.SafetyHateSpeech,
        ClassificationLabel.SafetyHarassment,
        ClassificationLabel.SafetySexualContent,
        ClassificationLabel.SafetyChildAbuse,
        ClassificationLabel.SafetySelfHarm,
    ];

    public static bool IsFit(ClassificationResult result)
    {
        return !result.Details.Any(d => d.IsFlagged && Refusing.Contains(d.Label));
    }

    // The service keeps nothing of it and does not train on it.
    public static async Task<Fit> CheckAsync(string words)
    {
        if (string.IsNullOrWhiteSpace(words))
        {
            return Fit.Fine;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(Longest);

                return IsFit(result) ? Fit.Fine : Fit.Refused;
            }
            catch (AIPlatformDenialException ex)
            {
                // The platform refused the call (a spend limit, a paused app), and a second try gets the same answer.
                Log.Instance.Warning($"The check of words for others was refused by the platform: {ex.GetType().Name}");
                return Fit.NotChecked;
            }
            catch (Exception ex)
            {
                Log.Instance.Warning($"Attempt {attempt} to check words for others failed: {ex.GetType().Name}");

                if (attempt == 2)
                {
                    return Fit.NotChecked;
                }
            }
        }
    }
}

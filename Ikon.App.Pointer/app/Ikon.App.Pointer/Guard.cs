/// <summary>Checks what other people will see. What it refuses or can't check is not shown to them.</summary>
public static class Guard
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    /// <summary>The service keeps nothing of it and does not train on it.</summary>
    /// <returns>False when something in it is not fit to be shown.</returns>
    /// <exception cref="UserException">The check itself failed twice.</exception>
    public static async Task<bool> IsFitAsync(string words, IEnumerable<byte[]> pictures)
    {
        var checks = pictures.Select(jpeg => new ClassificationInput { Data = jpeg, MimeType = MimeTypes.ImageJpeg }).Prepend(new ClassificationInput { Text = words });
        return (await Task.WhenAll(checks.Select(CheckAsync))).All(isFit => isFit);
    }

    private static async Task<bool> CheckAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                return !(await classifier.ClassifyAsync([input]).WaitAsync(Longest)).IsFlagged;
            }
            catch (AIPlatformDenialException e)
            {
                Log.Instance.Warning($"No AI to check something for others: {e.Message}");
                throw new UserException("The AI that checks this is paused right now. Try again later.");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for others failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    throw new UserException("The safety check didn't work. Try again.");
                }
            }
        }
    }
}

/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>One call in which a model reads an offer for the requirements. A long offer is read in several.</summary>
    Reading,

    /// <summary>Requirements drafted by a model from a request for quotation or from what a person said.</summary>
    Draft,

    /// <summary>Questions to suppliers written by a model.</summary>
    Questions,

    /// <summary>One press of the microphone, heard by a speech recognizer.</summary>
    Talk,

    /// <summary>A link, which a safety model reads first.</summary>
    Link,

    /// <summary>An offer added. It costs no AI, but reading a large PDF is work.</summary>
    Offer,
}

/// <summary>How much one person gets in a day of each thing that costs money.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Reading => 60,
        Costly.Draft => 20,
        Costly.Questions => 20,
        Costly.Talk => 30,
        Costly.Link => 10,
        _ => 30,
    };

    /// <summary>What a person is told when the count could not be saved, so the paid service is not used. The text does not say that the day's limit is reached.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Link => "A link can't be made right now. Try again in a moment.",
        Costly.Talk => "The microphone can't be used right now. You can type instead.",
        Costly.Offer => "An offer can't be added right now. Try again in a moment.",
        Costly.Draft => "Requirements can't be drafted right now. You can type them.",
        Costly.Questions => "Questions can't be written right now. Try again in a moment.",
        _ => "Offers can't be read right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Reading => $"The AI has read for you {Most(what)} times today, the most for one person. A long offer takes one reading for each part. Compare again tomorrow.",
        Costly.Draft => "You have used all your drafts for today. You can type the requirements.",
        Costly.Questions => "You have used all your question lists for today.",
        Costly.Talk => "You have used the microphone as often as a day allows. You can type instead.",
        Costly.Link => "You have used all your links for today.",
        _ => "You have added as many offers as a day allows.",
    };
}

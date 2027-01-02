/// <summary>A hint about the language of a few words. Small models take short Finnish for Estonian, and the other way round.</summary>
public static class Tongue
{
    // Small words that nearly every English sentence has, and that mean nothing in most other languages
    private static readonly HashSet<string> English = new(StringComparer.OrdinalIgnoreCase) { "the", "to", "you", "your", "is", "it", "and", "are", "what", "my", "with", "for", "of", "this", "that", "have", "can", "please", "why", "how", "who", "say", "them", "him", "her", "love", "be", "do", "not", "don't", "i", "all" };

    /// <summary>What the model is told: English when the words show it, or else the language of the device.</summary>
    public static string Hint(string words, string locale) =>
        words.Split([' ', ',', '.', '!', '?', ':', ';', '"'], StringSplitOptions.RemoveEmptyEntries).Any(English.Contains)
            ? "They speak English."
            : $"The device of the voice is set to {locale}, so when the words could be in two languages, they are in that one or in English.";
}

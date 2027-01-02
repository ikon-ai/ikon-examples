using System.Text.Json;

/// <summary>The words of the page and the sample conversation, in every language of the app.</summary>
public class WordsTest
{
    private static readonly Dictionary<string, Dictionary<string, string>> Words = Read<Dictionary<string, Dictionary<string, string>>>("words.json");
    private static readonly Dictionary<string, string[]> Sample = Read<Dictionary<string, string[]>>("sample.json");

    private static T Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", file)))!;

    // A language without a word shows the English one in the middle of its own, and the half across the table can't read it
    [Fact]
    public void Words_EveryLanguageHasEveryWord()
    {
        var english = Words[Languages.Fallback].Keys.Order(StringComparer.Ordinal).ToList();

        foreach (var language in Languages.All)
        {
            Assert.True(Words.ContainsKey(language.Code), language.Code);
            Assert.Equal(english, Words[language.Code].Keys.Order(StringComparer.Ordinal));
            Assert.All(Words[language.Code].Values, word => Assert.False(string.IsNullOrWhiteSpace(word)));
        }
    }

    // The rules and the app name these keys, and a key that is missing would be shown as itself
    [Theory]
    [InlineData("notYours", "ended", "otherTalks", "long")]
    [InlineData("full", "otherAsks", "notLetIn", "elsewhere", "asked")]
    [InlineData("numbers", "untranslated", "unclear", "refused", "unchecked", "failed", "unheard", "cut", "blocked", "unspoken")]
    [InlineData("micDayUsed", "dayUsed", "voiceDayUsed", "roomsUsed")]
    public void Words_HaveWhatTheRulesSay(params string[] keys) =>
        Assert.All(keys, key => Assert.Contains(key, Words[Languages.Fallback].Keys));

    [Fact]
    public void Sample_IsSixLinesInEveryLanguage_WithItsNumbers()
    {
        foreach (var language in Languages.All)
        {
            var lines = Sample[language.Code];

            Assert.Equal(6, lines.Length);
            Assert.All(lines, line => Assert.False(string.IsNullOrWhiteSpace(line)));

            // The time and the room are the same in every language, as a translation of the app must keep them
            Assert.Equal(["10", "30"], Fidelity.Numbers(lines[1]));
            Assert.Contains("4", Fidelity.Numbers(lines[4]));
        }
    }
}

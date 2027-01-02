/// <summary>Every voice at the table can speak every language of the table, through one of the two services.</summary>
public class CastTest
{
    private static IEnumerable<string> EveryVoice => [.. Cast.Low, .. Cast.High, .. Rules.Guests.Select(g => g.Voice)];

    [Fact]
    public void For_MalayAndFilipino_GoToTheSecondServiceInAVoiceOfItsOwn()
    {
        foreach (var language in new[] { "ms", "fil" })
        {
            var spoken = EveryVoice.Select(v => Cast.For(v, language)).ToList();

            Assert.All(spoken, s => Assert.True(s.IsSecond));
            Assert.All(spoken, s => Assert.Equal(language, s.Locale));
            Assert.All(spoken, s => Assert.Matches("^en-US-[A-Z][a-z]+MultilingualNeural$", s.Name));
            Assert.Equal(spoken.Count, spoken.Select(s => s.Name).Distinct().Count());
        }
    }

    [Theory]
    [InlineData("ta", "ta-IN")]
    [InlineData("zh", "cmn-CN")]
    [InlineData("fi", "fi")]
    public void For_TheFirstService_SpeaksInTheSeatsVoice_WithTheLocaleItTakes(string language, string locale) =>
        Assert.Equal(new Spoken(false, "Kore", locale), Cast.For("Kore", language));

    [Fact]
    public void For_EveryOtherLanguage_GoesToTheFirstService()
    {
        foreach (var language in Languages.All.Select(l => l.Code).Except(["ms", "fil"]))
        {
            Assert.False(Cast.For("Kore", language).IsSecond);
        }
    }

    [Fact]
    public void LowAndHigh_AreEnoughForAFullTable_AndShareNoVoiceWithEachOtherOrTheGuests()
    {
        Assert.True(Cast.Low.Count >= Rules.MostPeople);
        Assert.True(Cast.High.Count >= Rules.MostPeople);
        Assert.Equal(EveryVoice.Count(), EveryVoice.Distinct().Count());
    }
}

public class TongueTests
{
    [Theory]
    [InlineData("A place in Tampere that sharpens kitchen knives while I wait, open on Saturdays", true)]
    [InlineData("Quiet hotel in Lisbon with a pool, under 150 euros a night", true)]
    [InlineData("Who repairs old record players in Helsinki?", true)]
    [InlineData("Mistä saan Tampereelta gluteenittoman synttärikakun alle 60 eurolla?", false)]
    [InlineData("Un taller en Madrid que repare máquinas de escribir antiguas", false)]
    [InlineData("Ein ruhiges Café in Wien mit WLAN und Steckdosen zum Arbeiten", false)]
    [InlineData("Un cours de poterie pour débutants à Lyon le week-end", false)]
    [InlineData("En stuga vid en sjö i Dalarna för sex personer, under 4000 kronor", false)]
    public void An_english_errand_is_known_wherever_it_goes(string sentence, bool isEnglish) => Assert.Equal(isEnglish, Tongue.IsEnglish(sentence));
}

public class QuoteTests
{
    private const string Page = "Villa Aurora\nWeekend 1\u00a0380 € incl. sauna – dogs are not allowed.\nPuh. 044 530 6728";

    [Theory]
    [InlineData("weekend 1 380 €", "Weekend 1\u00a0380 €")]
    [InlineData("Villa Aurora Weekend", "Villa Aurora\nWeekend")]
    [InlineData("380 €", "380 €")]
    [InlineData("80 €", null)]
    [InlineData("Villa Aur", null)]
    [InlineData("dogs are allowed", null)]
    [InlineData("incl. sauna ... not allowed", null)]
    [InlineData("", null)]
    public void Only_words_that_stand_together_are_a_quote(string quote, string? found) => Assert.Equal(found, Quote.Find(Page, quote));

    [Theory]
    [InlineData("Alkaen 90 € / vrk", "90 € / night", true)]
    [InlineData("Alkaen 190 € / vrk", "90 € / night", false)]
    [InlineData("1.380,50 €", "1380.50", true)]
    [InlineData("Puh. 044 530 6728", "0445306728", true)]
    [InlineData("for six people", "7 people", false)]
    public void A_value_may_not_have_a_figure_of_its_own(string quote, string value, bool isRead) => Assert.Equal(isRead, Quote.Carries(quote, value));

    [Theory]
    [InlineData("Mökki sijaitsee Sastamalassa", "Sastamala", true)]
    [InlineData("rannalle Lopelle", "Loppi", true)]
    [InlineData("Mökki sijaitsee Ruovedellä", "Sastamala", false)]
    public void A_place_is_known_also_with_an_ending(string quote, string place, bool isNamed) => Assert.Equal(isNamed, Quote.Names(quote, place));
}

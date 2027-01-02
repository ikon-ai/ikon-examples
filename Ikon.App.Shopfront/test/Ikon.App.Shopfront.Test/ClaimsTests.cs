public sealed class ClaimsTests
{
    private static readonly string[] Facts = ["mug", "a white mug", "Aamu 3 dl", "the glaze is organic", "€24"];

    [Theory]
    [InlineData("Only 19.90 this week", "19.90")]
    [InlineData("Loved by 10,000 homes", "10,000")]
    [InlineData("Half price: 50%", "50")]
    [InlineData("Handmade in small batches", "handmade")]
    [InlineData("An award-winning mug", "award")]
    [InlineData("Käsintehty muki aamuun", "käsinteh")]
    [InlineData("Ein handgemachter Becher", "handgemacht")]
    [InlineData("$ for your morning", "$")]
    public void A_claim_nobody_made_is_found(string text, string claim) => Assert.Equal(claim, Claims.Find(text, Facts));

    [Theory]
    [InlineData("Coffee first, then the world")]
    [InlineData("Holds 3 dl of morning")]
    [InlineData("Yours for €24")]
    [InlineData("An organic glaze")]
    [InlineData("A secure grip")]
    public void What_is_known_or_only_a_mood_is_fine(string text) => Assert.Null(Claims.Find(text, Facts));

    [Theory]
    [InlineData("€24", "it costs 24 euros", true)]
    [InlineData("€24.90", "it costs 24 euros", false)]
    [InlineData("a fair price", "it has a fair price", false)]
    public void A_price_has_to_be_in_the_persons_words(string price, string words, bool isTold) => Assert.Equal(isTold, Claims.IsTold(price, words));
}

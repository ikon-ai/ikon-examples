namespace Ikon.App.GoodPlan.Test;

public sealed class PickingTests
{
    private static readonly Situations Two = Situations.Read("""{ "cow": { "en": "A cow", "fi": "Lehmä" }, "soup": { "en": "Soup" } }""");

    [Fact]
    public void No_situation_comes_twice_while_there_are_others()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            Assert.Equal("soup", Two.Pick(["cow"], "en", new Random(seed)).Id);
        }
    }

    [Fact]
    public void When_all_are_played_the_last_one_does_not_come_at_once()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            Assert.Equal("soup", Two.Pick(["soup", "cow"], "en", new Random(seed)).Id);
        }
    }

    [Fact]
    public void A_line_that_is_not_translated_is_in_English()
    {
        Assert.Equal("Soup", Two.Pick(["cow"], "fi", new Random(1)).Text);
        Assert.Equal("Lehmä", Two.Translate(new Situation("cow", "A cow"), "fi").Text);
        Assert.Equal("Mine", Two.Translate(new Situation("own", "Mine", By: "ann"), "fi").Text);
    }

    [Theory]
    [InlineData("fi-FI", "fi")]
    [InlineData("pt_BR", "pt")]
    [InlineData("xx", "en")]
    [InlineData("", "en")]
    public void The_narrator_speaks_the_hosts_language_when_it_can(string locale, string code) => Assert.Equal(code, Languages.OfLocale(locale).Code);

    [Fact]
    public void People_get_different_characters_while_there_are_enough()
    {
        var taken = new List<string>();

        foreach (var _ in Cast.All)
        {
            taken.Add(Cast.Pick(taken, new Random(3)).Hero.Path);
        }

        Assert.Equal(Cast.All.Count, taken.Distinct().Count());
        Assert.NotNull(Cast.Pick(taken, new Random(3)));
    }
}

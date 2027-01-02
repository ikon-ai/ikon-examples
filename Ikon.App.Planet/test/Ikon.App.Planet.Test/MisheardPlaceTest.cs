using Planet.Voice;

namespace Planet.Test;

public class MisheardPlaceTest
{
    // The shapes a recogniser actually produces: a wrong leading consonant, a dropped letter, a
    // vowel swapped for the one next to it.
    [Theory]
    [InlineData("carkiv", "Kharkiv")]
    [InlineData("kharkov", "Kharkiv")]
    [InlineData("odessa", "Odesa")]
    [InlineData("teheran", "Tehran")]
    [InlineData("reykjavic", "Reykjavik")]
    [InlineData("lisben", "Lisbon")]
    public void ANameHeardWronglyStillLands(string heard, string expected)
    {
        Assert.Equal(expected, Gazetteer.FindSpoken(heard)?.Name);
    }

    // The tolerance has to stay tight. A wrong camera move is worse than none, so a word that is
    // merely short or merely unfamiliar must not be dragged onto the nearest entry.
    [Theory]
    [InlineData("the")]
    [InlineData("zoom")]
    [InlineData("what is happening")]
    [InlineData("Ouagadougou")]
    [InlineData("Ulaanbaatar")]
    public void SomethingThatIsNotAPlaceHereIsNotForced(string said)
    {
        var found = Gazetteer.FindSpoken(said);

        Assert.True(found == null || said.Contains(found.Value.Name, StringComparison.OrdinalIgnoreCase));
    }

    // An exact name must never be beaten by a fuzzy neighbour.
    [Fact]
    public void AnExactNameStillWinsOutright()
    {
        Assert.Equal("Kyiv", Gazetteer.Find("Kyiv")?.Name);
        Assert.Equal("Kharkiv", Gazetteer.Find("Kharkiv")?.Name);
        Assert.Equal("Ukraine", Gazetteer.Find("Ukraine")?.Name);
    }
}
